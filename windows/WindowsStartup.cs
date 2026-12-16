using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

internal static class WindowsStartup
{
    internal const string Argument = "--autostart";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Andpzk.Faza.Windows";

    internal static string Command(string executable) { return "\"" + executable + "\" " + Argument; }

    internal static bool IsEnabled(string executable)
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && string.Equals(key.GetValue(ValueName) as string, Command(executable),
                    StringComparison.OrdinalIgnoreCase);
        }
        catch (SecurityException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (IOException) { return false; }
    }

    internal static bool SetEnabled(string executable, bool enabled)
    {
        try
        {
            if (enabled)
            {
                var command = Command(executable);
                if (command.Length > 260) return false;
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key == null) return false;
                    key.SetValue(ValueName, command, RegistryValueKind.String);
                }
            }
            else
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    if (key != null) key.DeleteValue(ValueName, false);
            }
            return true;
        }
        catch (SecurityException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (IOException) { return false; }
    }
}
