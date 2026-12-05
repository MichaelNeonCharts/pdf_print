using System.Runtime.InteropServices;
using Microsoft.Win32;
using PdfPrint.Core;
using PdfPrint.Core.Logging;

namespace PdfPrint.App.Services;

/// <summary>
/// Per-user (HKCU) Explorer integration. See docs/shell-integration.md.
/// </summary>
internal static class ShellRegistration
{
    private const string MenuKey = @"Software\Classes\SystemFileAssociations\.pdf\shell\PdfPrint";
    private const string ProgId = "PdfPrint.Document";
    private const string ProgIdKey = @"Software\Classes\" + ProgId;
    private const string OpenWithKey = @"Software\Classes\.pdf\OpenWithProgids";
    private const string ApplicationsKey = @"Software\Classes\Applications\PdfPrint.exe";
    private const string Icon = "shell32.dll,16"; // printer

    private const int ECF_SEPARATORBEFORE = 0x20;

    public static void Register(string exePath)
    {
        string exe = $"\"{exePath}\"";

        using (var menu = Registry.CurrentUser.CreateSubKey(MenuKey))
        {
            menu.SetValue("MUIVerb", "PDF Print");
            menu.SetValue("Icon", Icon);
            menu.SetValue("SubCommands", "");
        }
        AddCommand("1single", PrintMode.SingleA4.DisplayName(), $"{exe} --mode single \"%1\"");
        AddCommand("2duplex", PrintMode.DuplexA4.DisplayName(), $"{exe} --mode duplex \"%1\"");
        AddCommand("3booklet", PrintMode.BookletA3.DisplayName(), $"{exe} --mode booklet \"%1\"");
        AddCommand("4open", "Open PDF Print…", $"{exe} \"%1\"", separatorBefore: true);

        // "Open with" entry, so Edge downloads (and anything else) can hand PDFs to us.
        using (var prog = Registry.CurrentUser.CreateSubKey(ProgIdKey))
        {
            prog.SetValue("", "PDF document (PDF Print)");
            prog.SetValue("FriendlyTypeName", "PDF document");
            using var icon = prog.CreateSubKey("DefaultIcon");
            icon.SetValue("", Icon);
            using var cmd = prog.CreateSubKey(@"shell\open\command");
            cmd.SetValue("", $"{exe} \"%1\"");
        }
        using (var openWith = Registry.CurrentUser.CreateSubKey(OpenWithKey))
        {
            openWith.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
        }
        using (var app = Registry.CurrentUser.CreateSubKey(ApplicationsKey))
        {
            app.SetValue("FriendlyAppName", "PDF Print");
            using var cmd = app.CreateSubKey(@"shell\open\command");
            cmd.SetValue("", $"{exe} \"%1\"");
            using var types = app.CreateSubKey("SupportedTypes");
            types.SetValue(".pdf", "");
        }

        NotifyShell();
        Log.Info($"Registered Explorer integration for {exePath}");
    }

    public static void Unregister()
    {
        Registry.CurrentUser.DeleteSubKeyTree(MenuKey, throwOnMissingSubKey: false);
        Registry.CurrentUser.DeleteSubKeyTree(ProgIdKey, throwOnMissingSubKey: false);
        Registry.CurrentUser.DeleteSubKeyTree(ApplicationsKey, throwOnMissingSubKey: false);
        using (var openWith = Registry.CurrentUser.OpenSubKey(OpenWithKey, writable: true))
        {
            openWith?.DeleteValue(ProgId, throwOnMissingValue: false);
        }
        NotifyShell();
        Log.Info("Removed Explorer integration");
    }

    public static string? RegisteredExe()
    {
        using var key = Registry.CurrentUser.OpenSubKey(MenuKey + @"\shell\4open\command");
        return key?.GetValue("") is string cmd ? cmd.Split('"', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() : null;
    }

    private static void AddCommand(string key, string text, string command, bool separatorBefore = false)
    {
        using var verb = Registry.CurrentUser.CreateSubKey($@"{MenuKey}\shell\{key}");
        verb.SetValue("MUIVerb", text);
        if (separatorBefore)
            verb.SetValue("CommandFlags", ECF_SEPARATORBEFORE, RegistryValueKind.DWord);
        using var cmd = verb.CreateSubKey("command");
        cmd.SetValue("", command);
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    private static void NotifyShell() => SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
}
