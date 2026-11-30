using System.Security;
using System.Text;
using DeployTool.Core.Models;
using Microsoft.Win32;

namespace DeployTool.Core.Services;

/// <summary>
/// Makes Adobe Acrobat (Reader) the default pdf app and Google Chrome the default browser.
/// Since Windows 10 the per-user choice (UserChoice) is hash-protected, and on Windows 11 the
/// UCPD driver blocks writing it for .pdf/http/https altogether. The supported route is the
/// "default associations configuration" policy: an XML file that Windows applies at every
/// sign-in, for every user. It therefore takes effect at the next sign-in (or restart), and
/// re-applies at each sign-in — a user who picks another default gets this one back.
/// </summary>
public static class DefaultAppsService
{
    private const string PolicyKey = @"SOFTWARE\Policies\Microsoft\Windows\System";
    private const string PolicyValue = "DefaultAssociationsConfiguration";

    private static readonly string XmlPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DeployTool", "DefaultAssociations.xml");

    // Newest first: the unified (64-bit) Acrobat, then the classic 32-bit Reader DC.
    private static readonly string[] AdobePdfProgIds = ["Acrobat.Document.DC", "AcroExch.Document.DC"];
    private const string ChromeProgId = "ChromeHTML";
    private static readonly string[] BrowserIdentifiers = [".htm", ".html", ".shtml", ".xht", ".xhtml", "http", "https"];

    public static Task ApplyAsync(SettingContext ctx) => Task.Run(() => Apply(ctx), ctx.Token);

    private static void Apply(SettingContext ctx)
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var classes = hklm.OpenSubKey(@"SOFTWARE\Classes");
        var adobeProgId = FindAdobeProgId(classes);
        var chromeInstalled = ProgIdExists(classes, ChromeProgId);

        var associations = new List<(string Identifier, string ProgId, string App)>();
        if (adobeProgId is not null)
        {
            associations.Add((".pdf", adobeProgId, "Adobe Acrobat"));
            ctx.Log($"Adobe gevonden ({adobeProgId}) — wordt standaard voor .pdf.");
        }
        if (chromeInstalled)
        {
            associations.AddRange(BrowserIdentifiers.Select(id => (id, ChromeProgId, "Google Chrome")));
            ctx.Log("Google Chrome gevonden — wordt standaardbrowser.");
        }

        if (associations.Count > 0)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(XmlPath)!);
            File.WriteAllText(XmlPath, BuildXml(associations), new UTF8Encoding(false));

            using var policy = hklm.CreateSubKey(PolicyKey);
            policy.SetValue(PolicyValue, XmlPath, RegistryValueKind.String);
            ctx.Log($"Standaard-apps vastgelegd in \"{XmlPath}\" — actief vanaf de volgende aanmelding.");
        }

        var missing = new List<string>();
        if (adobeProgId is null) missing.Add("Adobe Acrobat (Reader)");
        if (!chromeInstalled) missing.Add("Google Chrome");
        if (missing.Count > 0)
            throw new InvalidOperationException($"Niet geïnstalleerd: {string.Join(" en ", missing)} — kon dus geen standaard-app worden.");
    }

    private static string? FindAdobeProgId(RegistryKey? classes)
    {
        foreach (var progId in AdobePdfProgIds)
            if (ProgIdExists(classes, progId)) return progId;

        // Any other Acrobat/Reader version that registered itself for .pdf.
        using var openWith = classes?.OpenSubKey(@".pdf\OpenWithProgids");
        return openWith?.GetValueNames().FirstOrDefault(n =>
            (n.StartsWith("Acrobat.Document.", StringComparison.OrdinalIgnoreCase) || n.StartsWith("AcroExch.Document.", StringComparison.OrdinalIgnoreCase))
            && ProgIdExists(classes, n));
    }

    private static bool ProgIdExists(RegistryKey? classes, string progId)
    {
        using var key = classes?.OpenSubKey(progId);
        return key is not null;
    }

    private static string BuildXml(IEnumerable<(string Identifier, string ProgId, string App)> associations)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine("<DefaultAssociations>");
        foreach (var (identifier, progId, app) in associations)
            sb.AppendLine($"  <Association Identifier=\"{SecurityElement.Escape(identifier)}\" ProgId=\"{SecurityElement.Escape(progId)}\" ApplicationName=\"{SecurityElement.Escape(app)}\" />");
        sb.AppendLine("</DefaultAssociations>");
        return sb.ToString();
    }
}
