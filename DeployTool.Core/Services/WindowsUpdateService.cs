using System.Runtime.InteropServices;
using DeployTool.Core.Models;

namespace DeployTool.Core.Services;

/// <summary>
/// Runs Windows Update through the Windows Update Agent COM API — including what Settings shows
/// under "Geavanceerde opties": updates for other Microsoft products (Microsoft Update) and the
/// optional updates (drivers and firmware, preview updates). Feature updates (a new Windows version) are
/// skipped: those take an hour and belong in a deliberate upgrade, not in a pre-install.
/// Download and install report live progress (percentage, MB) to the log and the UI.
/// Cancelling aborts a running download; an update that is already installing finishes first.
/// </summary>
public static class WindowsUpdateService
{
    private const string MicrosoftUpdateServiceId = "7971f918-a847-4430-9279-4a52d1efe18d";
    private const string UpgradesCategoryId = "3689bdc8-b205-4af4-8d4a-a63924c5e9d5";
    private const int ServerSelectionOthers = 3;
    private const int MaxRounds = 3;

    // OperationResultCode: 2 = succeeded, 3 = succeeded with errors.
    private static bool Succeeded(int resultCode) => resultCode is 2 or 3;

    public static Task RunAsync(SettingContext ctx) => Task.Run(() => Run(ctx), ctx.Token);

    private static void Run(SettingContext ctx)
    {
        var ct = ctx.Token;
        dynamic session = CreateCom("Microsoft.Update.Session");
        session.ClientApplicationID = "DeployTool";
        var useMicrosoftUpdate = TryEnableMicrosoftUpdate(ctx);

        var attempted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var failed = new List<string>();
        var installedCount = 0;
        var notNeededCount = 0;

        // Updates come in waves (e.g. a servicing-stack update unlocks the next batch), hence a few rounds.
        for (var round = 1; round <= MaxRounds; round++)
        {
            ct.ThrowIfCancellationRequested();
            ctx.Log(round == 1
                ? "Zoeken naar updates (inclusief optionele updates, stuurprogramma's en andere Microsoft-producten)..."
                : $"Opnieuw zoeken naar updates (ronde {round})...");

            dynamic searcher = session.CreateUpdateSearcher();
            if (useMicrosoftUpdate)
            {
                searcher.ServerSelection = ServerSelectionOthers;
                searcher.ServiceID = MicrosoftUpdateServiceId;
            }

            dynamic result = searcher.Search("IsInstalled=0 and IsHidden=0");
            var candidates = new List<object>();
            int count = result.Updates.Count;
            for (var i = 0; i < count; i++)
            {
                dynamic update = result.Updates.Item(i);
                string id = update.Identity.UpdateID;
                string title = update.Title;
                if (attempted.Contains(id)) continue;

                if (IsFeatureUpgrade(update))
                {
                    ctx.Log($"Overgeslagen (upgrade naar nieuwe Windows-versie): {title}");
                    attempted.Add(id);
                    continue;
                }
                // Windows flags nearly every driver/firmware update "can request user input", yet
                // installs them silently — Settings ignores the flag for drivers too. For software
                // the flag is real (an installer window nobody sees would hang the session).
                if (!IsDriver(update) && (bool)update.InstallationBehavior.CanRequestUserInput)
                {
                    ctx.Log($"Overgeslagen (vraagt om invoer): {title}");
                    attempted.Add(id);
                    continue;
                }
                candidates.Add(update);
            }

            // Windows/Office/.NET updates first, then drivers and firmware: a cumulative update can
            // itself bring newer drivers, and a reboot-needing software update shouldn't wait on 40 drivers.
            candidates = candidates.OrderBy(u => IsDriver(u) ? 1 : 0).ToList();

            if (candidates.Count == 0)
            {
                ctx.Log(round == 1 ? "Geen updates gevonden — Windows is up-to-date." : "Geen nieuwe updates meer gevonden.");
                break;
            }

            var driverCount = candidates.Count(u => IsDriver(u));
            ctx.Log($"{candidates.Count} update(s) gevonden"
                + (driverCount > 0 ? $", waarvan {driverCount} stuurprogramma('s)/firmware." : "."));
            var index = 0;
            foreach (dynamic update in candidates)
            {
                ct.ThrowIfCancellationRequested();
                index++;
                string title = update.Title;
                attempted.Add((string)update.Identity.UpdateID);
                try
                {
                    if (!(bool)update.EulaAccepted) update.AcceptEula();

                    dynamic collection = CreateCom("Microsoft.Update.UpdateColl");
                    collection.Add(update);

                    var position = $"{index}/{candidates.Count}";
                    if (!(bool)update.IsDownloaded)
                    {
                        ctx.Log($"({position}) Downloaden: {title}");
                        dynamic download = Download(session, collection, ctx, position, title);
                        int downloadCode = download.ResultCode;
                        if (!Succeeded(downloadCode))
                        {
                            failed.Add(title);
                            ctx.Log($"Download mislukt (resultaat {downloadCode}, 0x{(int)download.HResult:X8}): {title}");
                            continue;
                        }
                    }

                    ctx.Log($"({position}) Installeren: {title}");
                    dynamic install = Install(session, collection, ctx, position, title);
                    int installCode = install.ResultCode;
                    bool needsReboot = install.RebootRequired;
                    if (Succeeded(installCode))
                    {
                        installedCount++;
                        if (needsReboot) ctx.RequestReboot();
                        ctx.Log($"Geïnstalleerd{(needsReboot ? " (herstart nodig)" : "")}: {title}");
                    }
                    else if (IsDriver(update) && IsNotBetterDriver(install))
                    {
                        notNeededCount++;
                        ctx.Log($"Niet nodig (er staat al een even goede of betere driver): {title}");
                    }
                    else
                    {
                        failed.Add(title);
                        ctx.Log($"Installatie mislukt (resultaat {installCode}, 0x{(int)install.HResult:X8}): {title}");
                    }
                }
                catch (COMException ex) when (IsDriver(update) && ex.HResult == ErrorNoMoreItems)
                {
                    notNeededCount++;
                    ctx.Log($"Niet nodig (er staat al een even goede of betere driver): {title}");
                }
                catch (COMException ex)
                {
                    failed.Add(title);
                    ctx.Log($"Fout 0x{ex.HResult:X8} bij \"{title}\": {ex.Message}");
                }
                finally
                {
                    ctx.ReportActivity(null);
                }
            }

            if (ctx.RebootRequested)
            {
                ctx.Log("Herstart nodig — sommige updates verschijnen pas daarna. Draai Windows Update na de herstart eventueel nog eens.");
                break;
            }
        }

        ctx.Log($"Windows Update klaar: {installedCount} geïnstalleerd, "
            + (notNeededCount > 0 ? $"{notNeededCount} niet nodig, " : "")
            + $"{failed.Count} mislukt.");
        if (failed.Count > 0)
            throw new InvalidOperationException($"{failed.Count} update(s) mislukt: {string.Join("; ", failed)}");
    }

    // ===== Download/install with progress =====
    // The synchronous Download()/Install() calls block for the whole update without saying how
    // far along they are — a big cumulative update then looks like a hang for half an hour.
    // BeginDownload/BeginInstall run the same work as a job we can poll every second.

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    /// <summary>A log line at least this often while an update makes no visible progress (installs often sit at one percentage).</summary>
    private static readonly TimeSpan LogHeartbeat = TimeSpan.FromMinutes(2);

    /// <summary>Downloads with live progress; cancelling aborts the download. Returns the IDownloadResult.</summary>
    private static dynamic Download(dynamic session, dynamic collection, SettingContext ctx, string position, string title)
    {
        dynamic downloader = session.CreateUpdateDownloader();
        downloader.Updates = collection;

        var callbacks = new JobCallbacks();
        dynamic job;
        try
        {
            job = downloader.BeginDownload(callbacks, callbacks, null);
        }
        catch (COMException ex)
        {
            ctx.Log($"Downloadvoortgang niet beschikbaar (0x{ex.HResult:X8}) — downloaden zonder voortgang.");
            ctx.ReportActivity(new SettingActivity($"Update {position} downloaden...", title));
            return downloader.Download();
        }

        try
        {
            var reporter = new ProgressLog(ctx, position, "Downloaden");
            var aborted = false;
            while (!(bool)job.IsCompleted)
            {
                if (!aborted && ctx.Token.IsCancellationRequested)
                {
                    job.RequestAbort();
                    aborted = true;
                }

                dynamic progress = job.GetProgress();
                int percent = progress.PercentComplete;
                int phase = progress.CurrentUpdateDownloadPhase; // 1 = starten, 2 = downloaden, 3 = controleren
                double done = ToDouble((object)progress.TotalBytesDownloaded);
                double total = ToDouble((object)progress.TotalBytesToDownload);

                string? amount = total > 0 ? $"{FormatBytes(done)} van {FormatBytes(total)}" : null;
                string text = phase == 3
                    ? $"Update {position} controleren..."
                    : $"Update {position} downloaden" + (amount is null ? "..." : $" · {amount}");
                ctx.ReportActivity(new SettingActivity(text, title, percent));
                reporter.Update(percent, amount, phase == 3 ? "controleren" : null);

                callbacks.Completed.Wait(PollInterval);
            }

            dynamic result;
            try
            {
                result = downloader.EndDownload(job);
            }
            catch (COMException) when (aborted)
            {
                throw new OperationCanceledException(ctx.Token);
            }
            ctx.Token.ThrowIfCancellationRequested();
            return result;
        }
        finally
        {
            CleanUp(job);
        }
    }

    /// <summary>Installs with live progress. Not abortable: an update that is installing finishes first. Returns the IInstallationResult.</summary>
    private static dynamic Install(dynamic session, dynamic collection, SettingContext ctx, string position, string title)
    {
        dynamic installer = session.CreateUpdateInstaller();
        installer.AllowSourcePrompts = false;
        installer.Updates = collection;

        var callbacks = new JobCallbacks();
        dynamic job;
        try
        {
            job = installer.BeginInstall(callbacks, callbacks, null);
        }
        catch (COMException ex)
        {
            ctx.Log($"Installatievoortgang niet beschikbaar (0x{ex.HResult:X8}) — installeren zonder voortgang.");
            ctx.ReportActivity(new SettingActivity($"Update {position} installeren...", title));
            return installer.Install();
        }

        try
        {
            var reporter = new ProgressLog(ctx, position, "Installeren");
            while (!(bool)job.IsCompleted)
            {
                dynamic progress = job.GetProgress();
                int percent = progress.PercentComplete;
                ctx.ReportActivity(new SettingActivity($"Update {position} installeren", title, percent));
                reporter.Update(percent, null, null);

                callbacks.Completed.Wait(PollInterval);
            }

            return installer.EndInstall(job);
        }
        finally
        {
            CleanUp(job);
        }
    }

    private static void CleanUp(dynamic job)
    {
        try
        {
            job.CleanUp();
        }
        catch (COMException)
        {
            // Only releases the job's callbacks; nothing to do if that fails.
        }
    }

    /// <summary>Throttles progress into the session log: every 10%, on a phase change, and every <see cref="LogHeartbeat"/>.</summary>
    private sealed class ProgressLog(SettingContext ctx, string position, string action)
    {
        private readonly DateTime _start = DateTime.UtcNow;
        private DateTime _lastLog = DateTime.UtcNow;
        private int _lastBucket;
        private string? _lastPhase;

        public void Update(int percent, string? amount, string? phase)
        {
            var bucket = percent / 10;
            var now = DateTime.UtcNow;
            if (bucket == _lastBucket && phase == _lastPhase && now - _lastLog < LogHeartbeat) return;

            _lastBucket = bucket;
            _lastPhase = phase;
            _lastLog = now;
            var elapsed = now - _start;
            ctx.Log($"({position}) {action}: {percent}%"
                + (amount is null ? "" : $" ({amount})")
                + (phase is null ? "" : $" — {phase}")
                + $", {FormatElapsed(elapsed)} bezig");
        }
    }

    private static double ToDouble(object? value)
    {
        try
        {
            return value is null ? 0 : Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
        {
            return 0;
        }
    }

    private static readonly System.Globalization.CultureInfo Dutch = System.Globalization.CultureInfo.GetCultureInfo("nl-BE");

    private static string FormatBytes(double bytes) => bytes switch
    {
        >= 1024d * 1024 * 1024 => (bytes / (1024d * 1024 * 1024)).ToString("0.0", Dutch) + " GB",
        >= 1024d * 1024 => (bytes / (1024d * 1024)).ToString("0", Dutch) + " MB",
        _ => (bytes / 1024d).ToString("0", Dutch) + " KB"
    };

    private static string FormatElapsed(TimeSpan elapsed) =>
        elapsed.TotalMinutes >= 1 ? $"{(int)elapsed.TotalMinutes} min {elapsed.Seconds:00} s" : $"{elapsed.Seconds} s";

    /// <summary>
    /// The callbacks BeginDownload/BeginInstall require. Progress is read by polling the job (one
    /// place, our own thread), so these only signal completion to end the wait early.
    /// </summary>
    [ComVisible(true)]
    public sealed class JobCallbacks : IDownloadProgressChangedCallback, IDownloadCompletedCallback,
        IInstallationProgressChangedCallback, IInstallationCompletedCallback
    {
        public ManualResetEventSlim Completed { get; } = new(false);

        void IDownloadProgressChangedCallback.Invoke(object job, object args) { }
        void IDownloadCompletedCallback.Invoke(object job, object args) => Completed.Set();
        void IInstallationProgressChangedCallback.Invoke(object job, object args) { }
        void IInstallationCompletedCallback.Invoke(object job, object args) => Completed.Set();
    }

    // wuapi.h callback interfaces (IUnknown-based, one Invoke(job, args) method each).
    [ComImport, Guid("8C3F1CDD-6173-4591-AEBD-A56A53CA77C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDownloadProgressChangedCallback
    {
        void Invoke([MarshalAs(UnmanagedType.IDispatch)] object downloadJob, [MarshalAs(UnmanagedType.IDispatch)] object callbackArgs);
    }

    [ComImport, Guid("77254866-9F5B-4C8E-B9E2-C77A8530D64B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDownloadCompletedCallback
    {
        void Invoke([MarshalAs(UnmanagedType.IDispatch)] object downloadJob, [MarshalAs(UnmanagedType.IDispatch)] object callbackArgs);
    }

    [ComImport, Guid("E01402D5-F8DA-43BA-A012-38894BD048F1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IInstallationProgressChangedCallback
    {
        void Invoke([MarshalAs(UnmanagedType.IDispatch)] object installationJob, [MarshalAs(UnmanagedType.IDispatch)] object callbackArgs);
    }

    [ComImport, Guid("45F4F6F3-D602-4F98-9A8A-3EFA152AD2D3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IInstallationCompletedCallback
    {
        void Invoke([MarshalAs(UnmanagedType.IDispatch)] object installationJob, [MarshalAs(UnmanagedType.IDispatch)] object callbackArgs);
    }

    /// <summary>Same as "Updates voor andere Microsoft-producten ontvangen" in Settings.</summary>
    private static bool TryEnableMicrosoftUpdate(SettingContext ctx)
    {
        try
        {
            dynamic serviceManager = CreateCom("Microsoft.Update.ServiceManager");
            serviceManager.ClientApplicationID = "DeployTool";
            // 7 = allow pending + allow online registration + register with Automatic Updates.
            serviceManager.AddService2(MicrosoftUpdateServiceId, 7, "");
            ctx.Log("\"Updates voor andere Microsoft-producten ontvangen\" ingeschakeld.");
            return true;
        }
        catch (COMException ex)
        {
            ctx.Log($"Kon Microsoft Update niet inschakelen (0x{ex.HResult:X8}) — enkel Windows-updates worden gezocht.");
            return false;
        }
    }

    // UpdateType: 1 = software, 2 = driver (firmware/BIOS updates are offered as drivers too).
    private const int UpdateTypeDriver = 2;

    /// <summary>0x80070103 ERROR_NO_MORE_ITEMS: Windows' "the installed driver is already as good or better".</summary>
    private const int ErrorNoMoreItems = unchecked((int)0x80070103);

    private static bool IsDriver(dynamic update) => (int)update.Type == UpdateTypeDriver;

    /// <summary>
    /// Several driver versions are often offered for the same device; once one is installed the
    /// others report 0x80070103. That is not a failure — Settings hides it the same way.
    /// </summary>
    private static bool IsNotBetterDriver(dynamic install)
    {
        if ((int)install.HResult == ErrorNoMoreItems) return true;
        try
        {
            return (int)install.GetUpdateResult(0).HResult == ErrorNoMoreItems;
        }
        catch (COMException)
        {
            return false;
        }
    }

    private static bool IsFeatureUpgrade(dynamic update)
    {
        dynamic categories = update.Categories;
        int count = categories.Count;
        for (var i = 0; i < count; i++)
        {
            string id = categories.Item(i).CategoryID;
            if (string.Equals(id, UpgradesCategoryId, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static object CreateCom(string progId) =>
        Activator.CreateInstance(Type.GetTypeFromProgID(progId, throwOnError: true)!)!;
}
