using System;
using System.Globalization;

namespace TzarHD
{
    public static class AppInfo
    {
        public const string Version = "1.0.3";
        public const string GameTitle = "Tzar: The Burden of the Crown";
        public const string RepoOwner = "BockwurstWilly";
        public const string RepoName = "Tzar-HD-Patch";
        public const string SetupExeName = "TzarHD_Setup.exe";
        public const string LauncherExeName = "TzarHD_Launcher.exe";
        public const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TzarHDPatch";
    }

    public static class L
    {
        public static bool IsGerman = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("de", StringComparison.OrdinalIgnoreCase);

        public static void ApplyLanguage(string setting)
        {
            if (string.Equals(setting, "de", StringComparison.OrdinalIgnoreCase)) IsGerman = true;
            else if (string.Equals(setting, "en", StringComparison.OrdinalIgnoreCase)) IsGerman = false;
            else IsGerman = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("de", StringComparison.OrdinalIgnoreCase);
        }

        public static string T(string de, string en) { return IsGerman ? de : en; }
    }
}
