using System;
using System.IO;
using System.Reflection;

namespace SuperBattery
{
    /// <summary>Application identity, version and well-known paths.</summary>
    internal static class AppInfo
    {
        public const string Name = "SuperBattery";
        public const string Publisher = "BinaryRulez";
        public const string RepoOwner = "BinaryRulez";
        public const string RepoName = "SuperBattery";
        public const string ExeName = "SuperBattery.exe";

        /// <summary>HKCU key holding the user's settings.</summary>
        public const string SettingsKey = @"Software\" + Publisher + @"\" + Name;
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Name;

        public static string RepoUrl => "https://github.com/" + RepoOwner + "/" + RepoName;
        public static string LatestReleaseApi => "https://api.github.com/repos/" + RepoOwner + "/" + RepoName + "/releases/latest";

        public static readonly Version Version = Assembly.GetExecutingAssembly().GetName().Version;
        public static string VersionText => Version.ToString(3);

        public static string ExePath => Path.GetFullPath(Assembly.GetExecutingAssembly().Location);

        private static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        /// <summary>Where the program is installed: per user, no admin rights needed. SUPERBATTERY_INSTALL_DIR overrides it (tests).</summary>
        public static string InstallDir => Env("SUPERBATTERY_INSTALL_DIR") ?? Path.Combine(LocalAppData, "Programs", Name);
        public static string InstalledExe => Path.Combine(InstallDir, ExeName);
        public static string LogFile => Path.Combine(InstallDir, Name + ".log");
        public static string StartMenuShortcut =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk");

        public static bool IsRunningInstalled =>
            string.Equals(ExePath.TrimEnd('\\'), Path.GetFullPath(InstalledExe).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        private static string Env(string name)
        {
            var v = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrWhiteSpace(v) ? null : v;
        }
    }
}
