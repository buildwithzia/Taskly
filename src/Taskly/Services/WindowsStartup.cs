using Microsoft.Win32;

namespace Taskly.Services;

// The per-user entry itself is the preference. Backups never grant startup permission.
internal sealed class WindowsStartup(string name = "Taskly")
{
    internal const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal static string Command => $"\"{Environment.ProcessPath}\" --startup";
    internal bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(name) is string value && value.EndsWith("\" --startup", StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (key.GetValue(name) != null && !Enabled)
                throw new InvalidOperationException("Startup entry is already in use.");
            if (!value) key.DeleteValue(name, false);
            else
            {
                if (Command.Length > 260 || !string.Equals(System.IO.Path.GetFileName(Environment.ProcessPath),
                    "Taskly.exe", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Use Taskly.exe in a shorter path.");
                key.SetValue(name, Command, RegistryValueKind.String);
            }
        }
    }
}
