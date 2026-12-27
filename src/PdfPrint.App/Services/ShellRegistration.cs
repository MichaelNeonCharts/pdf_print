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
    private const int ECF_SEPARATORBEFORE = 0x20;

    /// <param name="classicMenu">
    /// Add the classic (registry) right-click submenu. Pass false when the sparse package provides
    /// the Windows 11 menu, otherwise the entry would appear twice under "Show more options".
    /// </param>
    public static void Register(string exePath, bool classicMenu = true)
    {
        string exe = $"\"{exePath}\"";
        string icon = $"\"{exePath}\",0";

        Registry.CurrentUser.DeleteSubKeyTree(MenuKey, throwOnMissingSubKey: false);
        if (classicMenu)
        {
            using (var menu = Registry.CurrentUser.CreateSubKey(MenuKey))
            {
                menu.SetValue("MUIVerb", App.AppName);
                menu.SetValue("Icon", icon);
                menu.SetValue("SubCommands", "");
            }
            AddCommand("1view", "View", $"{exe} --view \"%1\"");
            AddCommand("2single", PrintMode.SingleA4.DisplayName(), $"{exe} --mode single \"%1\"");
            AddCommand("3duplex", PrintMode.DuplexA4.DisplayName(), $"{exe} --mode duplex \"%1\"");
            AddCommand("4booklet", PrintMode.BookletA3.DisplayName(), $"{exe} --mode booklet \"%1\"");
            AddCommand("5booklet-a4", PrintMode.BookletA4.DisplayName(), $"{exe} --mode booklet-a4 \"%1\"");
            AddCommand("6open", $"Open {App.AppName}…", $"{exe} \"%1\"", separatorBefore: true);
        }

        // "Open with" entry, so Edge downloads (and anything else) can hand PDFs to us.
        using (var prog = Registry.CurrentUser.CreateSubKey(ProgIdKey))
        {
            prog.SetValue("", $"PDF document ({App.AppName})");
            prog.SetValue("FriendlyTypeName", "PDF document");
            using var defaultIcon = prog.CreateSubKey("DefaultIcon");
            defaultIcon.SetValue("", icon);
            using var cmd = prog.CreateSubKey(@"shell\open\command");
            cmd.SetValue("", $"{exe} \"%1\"");
        }
        using (var openWith = Registry.CurrentUser.CreateSubKey(OpenWithKey))
        {
            openWith.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
        }
        using (var app = Registry.CurrentUser.CreateSubKey(ApplicationsKey))
        {
            app.SetValue("FriendlyAppName", App.AppName);
            using var cmd = app.CreateSubKey(@"shell\open\command");
            cmd.SetValue("", $"{exe} \"%1\"");
            using var types = app.CreateSubKey("SupportedTypes");
            types.SetValue(".pdf", "");
        }

        NotifyShell();
        Log.Info($"Registered Explorer integration for {exePath} (classic menu: {classicMenu})");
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
