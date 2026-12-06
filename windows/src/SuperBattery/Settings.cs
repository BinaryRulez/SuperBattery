using System;
using System.Globalization;
using Microsoft.Win32;
using SuperBattery.Util;

namespace SuperBattery
{
    /// <summary>User settings, stored in HKCU\Software\BinaryRulez\SuperBattery.</summary>
    internal static class Settings
    {
        /// <summary>Tray icon and tooltip show the Windows estimate instead of the live one.</summary>
        public static bool UseWindowsEstimate { get => GetBool("UseWindowsEstimate", false); set => SetBool("UseWindowsEstimate", value); }

        /// <summary>The tray icon shows the battery level instead of the time left.</summary>
        public static bool IconShowsPercent { get => GetBool("IconShowsPercent", false); set => SetBool("IconShowsPercent", value); }

        /// <summary>Notify when an app drains the battery.</summary>
        public static bool HuntAlerts { get => GetBool("HuntAlerts", true); set => SetBool("HuntAlerts", value); }

        /// <summary>Refresh interval of the tray icon and the open menu, in seconds.</summary>
        public static int RefreshSeconds
        {
            get { var v = GetInt("RefreshSeconds", 1); return v >= 1 && v <= 60 ? v : 1; }
            set => SetInt("RefreshSeconds", value);
        }

        /// <summary>
        /// Wish to start with Windows. "Quit" removes the startup entry without changing this,
        /// so the next time SuperBattery is started by hand it registers itself again.
        /// </summary>
        public static bool StartAtLogin { get => GetBool("StartAtLogin", true); set => SetBool("StartAtLogin", value); }

        public static bool AutoUpdateCheck { get => GetBool("AutoUpdateCheck", true); set => SetBool("AutoUpdateCheck", value); }

        /// <summary>"auto" (follow Windows), "en" or "fr".</summary>
        public static string Language { get => GetString("Language") ?? "auto"; set => SetString("Language", value ?? "auto"); }

        public static DateTime? LastUpdateCheck
        {
            get
            {
                var s = GetString("LastUpdateCheck");
                return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : (DateTime?)null;
            }
            set => SetString("LastUpdateCheck", value?.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
        }

        /// <summary>Last version for which an "update available" notification was shown.</summary>
        public static string NotifiedVersion { get => GetString("NotifiedVersion"); set => SetString("NotifiedVersion", value); }

        /// <summary>Removes every setting (uninstall).</summary>
        public static void DeleteAll()
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(AppInfo.SettingsKey, false);
                using (var publisher = Registry.CurrentUser.OpenSubKey(@"Software\" + AppInfo.Publisher, true))
                {
                    if (publisher != null && publisher.SubKeyCount == 0 && publisher.ValueCount == 0)
                        Registry.CurrentUser.DeleteSubKey(@"Software\" + AppInfo.Publisher, false);
                }
            }
            catch (Exception ex) { Log.Error("Settings delete", ex); }
        }

        // ------------------------------------------------------------------ registry helpers
        private static object Get(string name)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AppInfo.SettingsKey))
                    return k?.GetValue(name);
            }
            catch { return null; }
        }

        private static void Set(string name, object value, RegistryValueKind kind)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(AppInfo.SettingsKey))
                {
                    if (value == null) k.DeleteValue(name, false);
                    else k.SetValue(name, value, kind);
                }
            }
            catch (Exception ex) { Log.Error("Settings " + name, ex); }
        }

        private static int GetInt(string name, int fallback) => Get(name) is int v ? v : fallback;
        private static void SetInt(string name, int value) => Set(name, value, RegistryValueKind.DWord);
        private static bool GetBool(string name, bool fallback) => Get(name) is int v ? v != 0 : fallback;
        private static void SetBool(string name, bool value) => Set(name, value ? 1 : 0, RegistryValueKind.DWord);
        private static string GetString(string name) => Get(name) as string;
        private static void SetString(string name, string value) => Set(name, value, RegistryValueKind.String);
    }
}
