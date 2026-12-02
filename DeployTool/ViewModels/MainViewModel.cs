using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeployTool.Core.Models;
using DeployTool.Core.Polyfills;
using DeployTool.Core.Services;
using DeployTool.Views;

namespace DeployTool.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly ShareLayout _layout;
    private readonly FileServerConnector _fileServerConnector = new();
    private readonly InstallerMetadataStore _metadataStore;
    private readonly InstallerCatalogService _installerCatalog;
    private readonly ShortcutCatalogService _shortcutCatalog;
    private readonly SettingsCatalogService _settingsCatalog = new();
    private readonly BloatwareCatalogService _bloatwareCatalog;
    private readonly ShortcutPlacementService _shortcutPlacer = new();
    private readonly ItemDefaultsStore _itemDefaultsStore;
    private readonly DeploymentStatisticsService _statisticsService;

    private SessionLogger? _logger;
    private InstallEngine? _engine;

    public ObservableCollection<SessionItemViewModel> Installers { get; } = [];
    public ObservableCollection<SessionItemViewModel> Shortcuts { get; } = [];
    public ObservableCollection<SessionItemViewModel> Settings { get; } = [];
    public ObservableCollection<SessionItemViewModel> Bloatware { get; } = [];

    /// <summary>Mirrors the session log file, line for line, as it's written.</summary>
    public ObservableCollection<string> LogLines { get; } = [];

    public string MachineName => Environment.MachineName;

    /// <summary>e.g. "Windows 11 Pro, versie 26H2 (build 26300.9711)" — read once at startup.</summary>
    public string WindowsVersion { get; } = WindowsVersionInfo.GetDisplayString();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    private bool isLoading = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelSessionCommand))]
    [NotifyCanExecuteChangedFor(nameof(RestartCommand))]
    [NotifyCanExecuteChangedFor(nameof(ShowSelectionCommand))]
    [NotifyCanExecuteChangedFor(nameof(BackToStartCommand))]
    private bool isRunning;

    private CancellationTokenSource? _sessionCts;

    [ObservableProperty]
    private string statusMessage = "Verbinden met fileserver...";

    /// <summary>True when the initial load (connect + discover) failed — shows the retry overlay.</summary>
    [ObservableProperty]
    private bool loadFailed;

    /// <summary>Number of different pc's prepared per period; null until loaded (or when the share's Logs can't be read).</summary>
    [ObservableProperty]
    private DeploymentStatistics? statistics;

    /// <summary>End-of-session result line, e.g. "12 geslaagd, 1 mislukt. Mislukt: 7-Zip." — null before the first session.</summary>
    [ObservableProperty]
    private string? sessionSummaryText;

    [ObservableProperty]
    private bool sessionHadFailures;

    /// <summary>Something installed during this session asked for a restart (or Windows itself reports one pending).</summary>
    [ObservableProperty]
    private bool rebootRequired;

    // ===== Wizard (variant C): Start -> (optional) Selection -> Running -> Summary =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentStep))]
    private AppScreen currentScreen = AppScreen.Start;

    /// <summary>0 on the start screen, then 1-3 for the stepper in the header.</summary>
    public int CurrentStep => CurrentScreen switch
    {
        AppScreen.Selection => 1,
        AppScreen.Running => 2,
        AppScreen.Summary => 3,
        _ => 0
    };

    public ObservableCollection<StepViewModel> Steps { get; } =
    [
        new(1, "Selectie"),
        new(2, "Installeren"),
        new(3, "Samenvatting"),
    ];

    partial void OnCurrentScreenChanged(AppScreen value)
    {
        // A one-click start skips the selection screen; it still counts as done (the defaults were used).
        foreach (var step in Steps)
            step.State = step.Number < CurrentStep ? StepState.Done : step.Number == CurrentStep ? StepState.Active : StepState.Todo;
    }

    /// <summary>The blocks on the "Installeren" screen, in the order the engine runs them.</summary>
    public ObservableCollection<PhaseViewModel> Phases { get; } =
    [
        new("Snelkoppelingen", 1, i => i.Kind == SessionItemKind.Shortcut),
        new("Instellingen en bloatware", 2, i => i.Kind == SessionItemKind.Bloatware
            || (i.Kind == SessionItemKind.Setting && i.Setting?.Phase != SettingPhase.AfterInstallers)),
        new("Software", 3, i => i.Kind == SessionItemKind.Installer),
        new("Na de software: standaard-apps en Windows Update", 4, i => i.Kind == SessionItemKind.Setting && i.Setting?.Phase == SettingPhase.AfterInstallers),
    ];

    /// <summary>Failed items and items that need a restart — the "Nog te doen" list on the summary screen.</summary>
    public ObservableCollection<SessionItemViewModel> AttentionItems { get; } = [];

    private List<SessionItem> _sessionItems = [];

    [ObservableProperty]
    private double progressPercent;

    [ObservableProperty]
    private string progressText = string.Empty;

    [ObservableProperty]
    private string currentItemText = string.Empty;

    // Live activity of the running item (e.g. Windows Update download progress) — under the current-item line.
    private SessionItem? _activityItem;

    [ObservableProperty]
    private bool hasActivity;

    [ObservableProperty]
    private string activityText = string.Empty;

    [ObservableProperty]
    private string activitySubText = string.Empty;

    [ObservableProperty]
    private bool hasActivityPercent;

    [ObservableProperty]
    private double activityPercent;

    private void SetActivity(SettingActivity? activity, SessionItem? item)
    {
        _activityItem = activity is null ? null : item;
        HasActivity = activity is not null;
        ActivityText = activity?.Text ?? string.Empty;
        ActivitySubText = activity?.SubText ?? string.Empty;
        HasActivityPercent = activity?.Percent is not null;
        ActivityPercent = Math.Max(0, Math.Min(100, activity?.Percent ?? 0));
    }

    [ObservableProperty]
    private int succeededCount;

    [ObservableProperty]
    private int failedCount;

    [ObservableProperty]
    private int alreadyInstalledCount;

    [ObservableProperty]
    private int rebootCount;

    /// <summary>"Herstart nodig" tile: the number of items, or "Ja" when only Windows itself reports a pending restart.</summary>
    [ObservableProperty]
    private string rebootTileText = "0";

    /// <summary>Why the "Pc herstarten" row in "Nog te doen" is there.</summary>
    [ObservableProperty]
    private string rebootReasonText = string.Empty;

    /// <summary>Nothing failed and no restart needed: the only case that may say "Niets meer te doen".</summary>
    [ObservableProperty]
    private bool nothingLeft;

    [ObservableProperty]
    private string summaryTitle = string.Empty;

    [ObservableProperty]
    private string? logPath;

    [ObservableProperty]
    private int installerCount;

    [ObservableProperty]
    private int shortcutCount;

    [ObservableProperty]
    private int unconfiguredCount;

    /// <summary>e.g. "18 items · 6 software, 2 snelkoppelingen, 8 instellingen, 2 bloatware".</summary>
    [ObservableProperty]
    private string selectionSummaryText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private int selectedCount;

    public MainViewModel(string shareRoot)
    {
        _layout = new ShareLayout(shareRoot);
        _metadataStore = new InstallerMetadataStore(_layout);
        _installerCatalog = new InstallerCatalogService(_layout, _metadataStore);
        _shortcutCatalog = new ShortcutCatalogService(_layout);
        _bloatwareCatalog = new BloatwareCatalogService(_layout);
        _itemDefaultsStore = new ItemDefaultsStore(_layout);
        _statisticsService = new DeploymentStatisticsService(_layout);
    }

    private IEnumerable<SessionItemViewModel> AllItems => Installers.Concat(Shortcuts).Concat(Settings).Concat(Bloatware);

    public async Task LoadAsync()
    {
        IsLoading = true;
        LoadFailed = false;
        var previousSelections = AllItems.ToDictionary(GetStableKey, i => i.IsSelected);
        try
        {
            StatusMessage = "Verbinden met fileserver...";
            await Task.Run(() => _fileServerConnector.Connect(_layout.Root));

            StatusMessage = "Software, snelkoppelingen en instellingen laden...";
            var installerEntries = await _installerCatalog.DiscoverAsync();
            var shortcutEntries = await _shortcutCatalog.DiscoverAsync();
            var settingActions = _settingsCatalog.GetAll();
            var bloatwareActions = _bloatwareCatalog.GetAll();
            var itemDefaults = await _itemDefaultsStore.LoadAsync();

            Installers.Clear();
            foreach (var entry in installerEntries)
            {
                var key = $"installer:{entry.FileName}";
                var isSelected = previousSelections.TryGetValue(key, out var wasSelected)
                    ? wasSelected
                    : entry.IsConfigured && entry.DefaultSelected;

                var item = new SessionItem
                {
                    Kind = SessionItemKind.Installer,
                    Name = entry.DisplayName,
                    IsSelected = isSelected,
                    Installer = entry
                };
                Installers.Add(new SessionItemViewModel(item, entry.IsConfigured, entry.DefaultSelected));
            }

            Shortcuts.Clear();
            foreach (var entry in shortcutEntries)
            {
                var key = $"shortcut:{entry.FileName}";
                var isDefault = itemDefaults.GetValueOrDefault(key, false);
                var isSelected = previousSelections.TryGetValue(key, out var wasSelected) ? wasSelected : isDefault;

                var item = new SessionItem
                {
                    Kind = SessionItemKind.Shortcut,
                    Name = entry.DisplayName,
                    IsSelected = isSelected,
                    Shortcut = entry
                };
                Shortcuts.Add(new SessionItemViewModel(item, isDefault: isDefault));
            }

            Settings.Clear();
            foreach (var action in settingActions)
            {
                var key = $"setting:{action.Name}";
                var isDefault = itemDefaults.GetValueOrDefault(key, action.DefaultSelected);
                var isSelected = previousSelections.TryGetValue(key, out var wasSelected) ? wasSelected : isDefault;

                var item = new SessionItem
                {
                    Kind = SessionItemKind.Setting,
                    Name = action.Name,
                    IsSelected = isSelected,
                    Setting = action
                };
                Settings.Add(new SessionItemViewModel(item, isDefault: isDefault));
            }

            Bloatware.Clear();
            foreach (var action in bloatwareActions)
            {
                var key = $"bloatware:{action.Name}";
                var isDefault = itemDefaults.GetValueOrDefault(key, action.DefaultSelected);
                var isSelected = previousSelections.TryGetValue(key, out var wasSelected) ? wasSelected : isDefault;

                var item = new SessionItem
                {
                    Kind = SessionItemKind.Bloatware,
                    Name = action.Name,
                    IsSelected = isSelected,
                    Setting = action
                };
                Bloatware.Add(new SessionItemViewModel(item, isDefault: isDefault));
            }

            foreach (var item in AllItems)
            {
                item.PropertyChanged -= OnItemPropertyChanged;
                item.PropertyChanged += OnItemPropertyChanged;
            }
            InstallerCount = Installers.Count;
            ShortcutCount = Shortcuts.Count;
            UnconfiguredCount = Installers.Count(i => !i.IsConfigured);
            UpdateSelectionSummary();

            StatusMessage = "Klaar om te starten.";
            _ = RefreshStatisticsAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Fout bij laden: {ex.Message}";
            LoadFailed = true;
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private Task ReloadAsync() => LoadAsync();

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SessionItemViewModel.IsSelected)) UpdateSelectionSummary();
    }

    private void UpdateSelectionSummary()
    {
        int Count(IEnumerable<SessionItemViewModel> items) => items.Count(i => i.IsSelected && i.IsConfigured);
        var software = Count(Installers);
        var shortcuts = Count(Shortcuts);
        var settings = Count(Settings);
        var bloatware = Count(Bloatware);
        SelectedCount = software + shortcuts + settings + bloatware;
        SelectionSummaryText = $"{SelectedCount} items · {software} software, {shortcuts} snelkoppelingen, "
            + $"{settings} instellingen, {bloatware} bloatware";
    }

    [RelayCommand(CanExecute = nameof(CanNavigate))]
    private void ShowSelection() => CurrentScreen = AppScreen.Selection;

    [RelayCommand(CanExecute = nameof(CanNavigate))]
    private void BackToStart() => CurrentScreen = AppScreen.Start;

    private bool CanNavigate() => !IsRunning;

    [RelayCommand]
    private void OpenLog()
    {
        if (LogPath is null) return;
        try
        {
            Process.Start(new ProcessStartInfo(LogPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Kon het logbestand niet openen: {ex.Message}", "Log bekijken", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Progress bar, current-item line and phase blocks of the "Installeren" screen.</summary>
    private void UpdateRunProgress()
    {
        foreach (var phase in Phases) phase.Update(_sessionItems);

        var total = _sessionItems.Count;
        var done = _sessionItems.Count(i => i.Status is ItemStatus.Succeeded or ItemStatus.Failed or ItemStatus.AlreadyInstalled);
        ProgressPercent = total == 0 ? 0 : Math.Round(100.0 * done / total);
        ProgressText = $"{done} van {total} items klaar";
        var running = _sessionItems.FirstOrDefault(i => i.Status == ItemStatus.Running);
        CurrentItemText = running is null ? (done == total ? "Afronden..." : "Voorbereiden...") : running.Name;
    }

    private static string GetStableKey(SessionItemViewModel vm) => vm.Kind switch
    {
        SessionItemKind.Installer => $"installer:{vm.Model.Installer!.FileName}",
        SessionItemKind.Shortcut => $"shortcut:{vm.Model.Shortcut!.FileName}",
        SessionItemKind.Setting => $"setting:{vm.Name}",
        SessionItemKind.Bloatware => $"bloatware:{vm.Name}",
        _ => vm.Name
    };

    private SessionLogger EnsureLogger()
    {
        if (_logger is null)
        {
            _logger = new SessionLogger(_layout);
            // Some steps log from a background thread (Windows Update, standaard-apps run inside
            // Task.Run); a bound ObservableCollection may only change on the UI thread.
            var dispatcher = Application.Current.Dispatcher;
            _logger.LineWritten += line =>
            {
                if (dispatcher.CheckAccess())
                    LogLines.Add(line);
                else
                    dispatcher.BeginInvoke(new Action(() => LogLines.Add(line)));
            };
        }
        return _logger;
    }

    /// <summary>One click from the start screen (current selection = the defaults unless changed), or "Start" from the selection screen.</summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        IsRunning = true;
        StatusMessage = "Bezig...";
        _sessionCts = new CancellationTokenSource();
        try
        {
            var logger = EnsureLogger();
            LogPath = logger.LogPath;
            _engine ??= new InstallEngine(_shortcutPlacer, logger);

            var selected = AllItems.Where(i => i.IsSelected && i.IsConfigured).Select(vm => vm.Model).ToList();
            _sessionItems = selected;
            SetActivity(null, null);
            UpdateRunProgress();
            CurrentScreen = AppScreen.Running;
            var progress = new Progress<SessionItemProgress>(OnProgress);

            await _engine.RunAsync(selected, progress, _sessionCts.Token);
            StatusMessage = "Sessie voltooid.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Sessie geannuleerd.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Fout tijdens sessie: {ex.Message}";
        }
        finally
        {
            IsRunning = false;
            _sessionCts.Dispose();
            _sessionCts = null;
            UpdateSessionSummary();
            CurrentScreen = AppScreen.Summary;
            // This pc's own log now exists on the share — it counts from here on.
            _ = RefreshStatisticsAsync();
        }
    }

    /// <summary>Tallies every item that was part of a run (selected now, or with a status from an earlier run/retry).</summary>
    private void UpdateSessionSummary()
    {
        var ranItems = AllItems.Select(vm => vm.Model)
            .Where(m => m.Status != ItemStatus.Pending || (m.IsSelected && (m.Kind != SessionItemKind.Installer || m.Installer?.IsConfigured == true)))
            .ToList();
        var summary = SessionSummary.From(ranItems);
        SessionSummaryText = summary.ToDisplayString();
        SessionHadFailures = summary.HasFailures;
        RebootRequired = summary.RebootNames.Count > 0 || PendingRebootDetector.IsRebootPending();

        SucceededCount = summary.Succeeded;
        FailedCount = summary.Failed;
        AlreadyInstalledCount = summary.AlreadyInstalled;
        RebootCount = summary.RebootNames.Count;
        RebootTileText = RebootCount > 0 ? RebootCount.ToString() : RebootRequired ? "Ja" : "0";
        RebootReasonText = summary.RebootNames.Count > 0
            ? "Nodig voor: " + JoinNames(summary.RebootNames) + "."
            : "Windows meldt zelf een herstart in behandeling, bijvoorbeeld na een update of driver.";

        // Failed items each get a row; a needed restart is one "Pc herstarten" row of its own,
        // so "Niets meer te doen" can never show next to a pending restart.
        AttentionItems.Clear();
        foreach (var vm in AllItems.Where(vm => vm.Status == ItemStatus.Failed))
            AttentionItems.Add(vm);
        NothingLeft = AttentionItems.Count == 0 && !RebootRequired;

        SummaryTitle = (summary.Failed, RebootRequired) switch
        {
            (0, false) => "Klaar: alles is gelukt",
            (0, true) => "Bijna klaar: nog een herstart",
            (var f, false) => $"Klaar, maar {f} item{(f == 1 ? "" : "s")} mislukt",
            (var f, true) => $"Bijna klaar: nog {f} item{(f == 1 ? "" : "s")} en een herstart",
        };
        if (RebootRequired)
            _logger?.WriteLine("Herstart nodig" + (summary.RebootNames.Count > 0 ? $" voor: {string.Join(", ", summary.RebootNames)}." : " (gemeld door Windows)."));
    }

    /// <summary>"A", "A en B", "A, B en C".</summary>
    private static string JoinNames(IReadOnlyList<string> names) =>
        names.Count <= 1 ? string.Join("", names) : string.Join(", ", names.Take(names.Count - 1)) + " en " + names[^1];

    private async Task RefreshStatisticsAsync()
    {
        try
        {
            Statistics = await _statisticsService.LoadAsync();
        }
        catch
        {
            // Purely informational — an unreadable Logs folder must never block a session.
        }
    }

    [RelayCommand(CanExecute = nameof(CanRestart))]
    private void Restart()
    {
        var answer = MessageBox.Show(
            "De pc wordt binnen 10 seconden herstart. Sla eerst ander werk op.\n\nNu herstarten?",
            "Pc herstarten", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        _logger?.WriteLine("Herstart gestart vanuit de app.");
        Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 10 /c \"Sabbe's DeployTool: herstart om de installatie af te ronden.\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        });
    }

    private bool CanRestart() => !IsRunning;

    private bool CanStart() => !IsLoading && !IsRunning && SelectedCount > 0;

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void CancelSession()
    {
        StatusMessage = "Bezig met annuleren...";
        _sessionCts?.Cancel();
    }

    // Guarded on IsRunning: a failed item shows its retry button while later items are still
    // being processed, and a second concurrent install would make msiexec fail with 1618.
    [RelayCommand(CanExecute = nameof(CanRetry))]
    private async Task RetryAsync(SessionItemViewModel? item)
    {
        if (item is null) return;

        IsRunning = true;
        _sessionCts = new CancellationTokenSource();
        try
        {
            var logger = EnsureLogger();
            _engine ??= new InstallEngine(_shortcutPlacer, logger);

            var progress = new Progress<SessionItemProgress>(OnProgress);
            await _engine.RetryAsync(item.Model, progress, _sessionCts.Token);
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Nieuwe poging geannuleerd.";
        }
        finally
        {
            IsRunning = false;
            _sessionCts.Dispose();
            _sessionCts = null;
            UpdateSessionSummary();
        }
    }

    private bool CanRetry(SessionItemViewModel? item) => !IsLoading && !IsRunning;

    [RelayCommand]
    private async Task ConfigureAsync(SessionItemViewModel? item)
    {
        if (item?.Model.Installer is not { } installer) return;

        var dialogViewModel = new InstallerMetadataDialogViewModel(installer.FileName)
        {
            DisplayName = installer.IsConfigured ? installer.DisplayName : installer.FileName,
            SilentArgs = installer.SilentArgs,
            Category = installer.Category,
            DefaultSelected = installer.DefaultSelected,
            TimeoutMinutes = installer.TimeoutMinutes > 0 ? installer.TimeoutMinutes.ToString() : string.Empty,
            ExtraSuccessExitCodes = installer.ExtraSuccessExitCodes
        };

        var dialog = new InstallerMetadataDialog(dialogViewModel) { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() != true) return;

        await _metadataStore.UpsertAsync(dialogViewModel.ToDefinition());
        await LoadAsync();
    }

    /// <summary>Flips whether a shortcut/setting is pre-checked on future loads. Takes effect next time, not retroactively.</summary>
    [RelayCommand]
    private async Task ToggleDefaultAsync(SessionItemViewModel? item)
    {
        if (item is null || !item.CanToggleDefault) return;

        item.IsDefault = !item.IsDefault;
        await _itemDefaultsStore.SetAsync(item.DefaultsKey, item.IsDefault);
    }

    private void OnProgress(SessionItemProgress progress)
    {
        if (progress.IsActivityUpdate)
        {
            // A late update can arrive after the item already finished — ignore it then.
            SetActivity(progress.Item.Status == ItemStatus.Running ? progress.Activity : null, progress.Item);
            return;
        }

        if (progress.Item == _activityItem) SetActivity(null, null);
        var vm = AllItems.FirstOrDefault(i => i.Model == progress.Item);
        vm?.ApplyProgress(progress.Status, progress.ErrorMessage, progress.RebootRequired);
        if (CurrentScreen == AppScreen.Running) UpdateRunProgress();
    }
}
