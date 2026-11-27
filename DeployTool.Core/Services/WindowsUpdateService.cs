using System.Runtime.InteropServices;
using DeployTool.Core.Models;

namespace DeployTool.Core.Services;

/// <summary>
/// Runs Windows Update through the Windows Update Agent COM API — including what Settings shows
/// under "Geavanceerde opties": updates for other Microsoft products (Microsoft Update) and the
/// optional updates (drivers, preview updates). Feature updates (a new Windows version) are
/// skipped: those take an hour and belong in a deliberate upgrade, not in a pre-install.
/// Cancelling stops between updates; an update that is already installing finishes first.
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
                if ((bool)update.InstallationBehavior.CanRequestUserInput)
                {
                    ctx.Log($"Overgeslagen (vraagt om invoer): {title}");
                    attempted.Add(id);
                    continue;
                }
                candidates.Add(update);
            }

            if (candidates.Count == 0)
            {
                ctx.Log(round == 1 ? "Geen updates gevonden — Windows is up-to-date." : "Geen nieuwe updates meer gevonden.");
                break;
            }

            ctx.Log($"{candidates.Count} update(s) gevonden.");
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

                    if (!(bool)update.IsDownloaded)
                    {
                        ctx.Log($"({index}/{candidates.Count}) Downloaden: {title}");
                        dynamic downloader = session.CreateUpdateDownloader();
                        downloader.Updates = collection;
                        dynamic download = downloader.Download();
                        int downloadCode = download.ResultCode;
                        if (!Succeeded(downloadCode))
                        {
                            failed.Add(title);
                            ctx.Log($"Download mislukt (resultaat {downloadCode}, 0x{(int)download.HResult:X8}): {title}");
                            continue;
                        }
                    }

                    ctx.Log($"({index}/{candidates.Count}) Installeren: {title}");
                    dynamic installer = session.CreateUpdateInstaller();
                    installer.AllowSourcePrompts = false;
                    installer.Updates = collection;
                    dynamic install = installer.Install();
                    int installCode = install.ResultCode;
                    bool needsReboot = install.RebootRequired;
                    if (Succeeded(installCode))
                    {
                        installedCount++;
                        if (needsReboot) ctx.RequestReboot();
                        ctx.Log($"Geïnstalleerd{(needsReboot ? " (herstart nodig)" : "")}: {title}");
                    }
                    else
                    {
                        failed.Add(title);
                        ctx.Log($"Installatie mislukt (resultaat {installCode}, 0x{(int)install.HResult:X8}): {title}");
                    }
                }
                catch (COMException ex)
                {
                    failed.Add(title);
                    ctx.Log($"Fout 0x{ex.HResult:X8} bij \"{title}\": {ex.Message}");
                }
            }

            if (ctx.RebootRequested)
            {
                ctx.Log("Herstart nodig — sommige updates verschijnen pas daarna. Draai Windows Update na de herstart eventueel nog eens.");
                break;
            }
        }

        ctx.Log($"Windows Update klaar: {installedCount} geïnstalleerd, {failed.Count} mislukt.");
        if (failed.Count > 0)
            throw new InvalidOperationException($"{failed.Count} update(s) mislukt: {string.Join("; ", failed)}");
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
