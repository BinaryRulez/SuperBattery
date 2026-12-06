using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using SuperBattery.Util;

namespace SuperBattery.Setup
{
    /// <summary>
    /// Per-user installation (no admin rights): %LOCALAPPDATA%\Programs\SuperBattery\SuperBattery.exe, startup entry
    /// (HKCU Run), an "Installed apps" entry and a Start menu shortcut.
    /// </summary>
    internal static class Installer
    {
        // ------------------------------------------------------------------ install / update
        /// <summary>
        /// Copies the running exe (a download, or an update fetched by the tray menu) to the install folder, then lets the
        /// installed copy register itself and start.
        /// </summary>
        public static int Install(bool quiet, bool launch)
        {
            try
            {
                var previous = InstalledVersion();
                Log.Write("Install " + AppInfo.VersionText + " from " + AppInfo.ExePath + " (installed: " + (previous?.ToString(3) ?? "none") + ")");
                Directory.CreateDirectory(AppInfo.InstallDir);
                Instance.StopRunning(TimeSpan.FromSeconds(10));
                if (!AppInfo.IsRunningInstalled) CopyWithRetry(AppInfo.ExePath, AppInfo.InstalledExe);

                // The startup entry, Start menu shortcut and "Installed apps" entry are written by the installed copy
                // itself, never by a file sitting in Downloads or %TEMP% (antivirus heuristics find that suspicious).
                var code = RunInstalled("--register" + (quiet ? " --quiet" : ""), true);
                if (code != 0) return code;

                if (launch) RunInstalled(previous == null ? "--first-run" : "--updated", false);
                return 0;
            }
            catch (Exception ex)
            {
                Log.Error("Install", ex);
                if (!quiet) MessageBox.Show(L.T("install_failed", ex.Message), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        /// <summary>"--register", run by the installed copy right after it was copied.</summary>
        public static int Register(bool quiet)
        {
            if (!AppInfo.IsRunningInstalled) return Install(quiet, false);
            try
            {
                CleanTemporaryFiles();
                TryDelete(() => File.Delete(AppInfo.InstalledExe + ".old"));
                Settings.StartAtLogin = true;
                SetAutostart(true);
                RegisterUninstallEntry();
                CreateShortcut();
                Log.Write("Registered " + AppInfo.VersionText);
                return 0;
            }
            catch (Exception ex)
            {
                Log.Error("Register", ex);
                if (!quiet) MessageBox.Show(L.T("install_failed", ex.Message), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static int RunInstalled(string arguments, bool wait)
        {
            using (var p = Process.Start(new ProcessStartInfo(AppInfo.InstalledExe, arguments) { UseShellExecute = false, WorkingDirectory = AppInfo.InstallDir }))
            {
                if (!wait) return 0;
                if (!p.WaitForExit(60000)) return 3;
                return p.ExitCode;
            }
        }

        private static void CopyWithRetry(string src, string dest)
        {
            for (var i = 0; i < 20; i++)
            {
                try { File.Copy(src, dest, true); return; }
                catch (IOException) { Thread.Sleep(250); }
                catch (UnauthorizedAccessException) { Thread.Sleep(250); }
            }
            // Still locked: a running exe can be renamed but not overwritten.
            TryDelete(() => File.Delete(dest + ".old"));
            File.Move(dest, dest + ".old");
            File.Copy(src, dest, true);
        }

        public static Version InstalledVersion()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(AppInfo.UninstallKey))
                    return k?.GetValue("DisplayVersion") is string v && Version.TryParse(v, out var ver) ? ver : null;
            }
            catch { return null; }
        }

        // ------------------------------------------------------------------ autostart
        public static bool IsAutostartEnabled
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(AppInfo.RunKey))
                        return k?.GetValue(AppInfo.Name) != null;
                }
                catch { return false; }
            }
        }

        public static void SetAutostart(bool enabled)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(AppInfo.RunKey))
                {
                    if (enabled) k.SetValue(AppInfo.Name, "\"" + AppInfo.InstalledExe + "\" --autostart");
                    else if (k.GetValue(AppInfo.Name) != null) k.DeleteValue(AppInfo.Name, false);
                }
            }
            catch (Exception ex) { Log.Error("Autostart", ex); }
        }

        // ------------------------------------------------------------------ "Installed apps" entry and Start menu shortcut
        private static void RegisterUninstallEntry()
        {
            var exe = AppInfo.InstalledExe;
            using (var k = Registry.CurrentUser.CreateSubKey(AppInfo.UninstallKey))
            {
                k.SetValue("DisplayName", AppInfo.Name);
                k.SetValue("DisplayVersion", AppInfo.VersionText);
                k.SetValue("Publisher", AppInfo.Publisher);
                k.SetValue("Comments", L.T("shortcut_description"));
                k.SetValue("DisplayIcon", exe + ",0");
                k.SetValue("InstallLocation", AppInfo.InstallDir);
                k.SetValue("UninstallString", "\"" + exe + "\" --uninstall");
                k.SetValue("QuietUninstallString", "\"" + exe + "\" --uninstall --quiet");
                k.SetValue("URLInfoAbout", AppInfo.RepoUrl);
                k.SetValue("HelpLink", AppInfo.RepoUrl + "#readme");
                k.SetValue("URLUpdateInfo", AppInfo.RepoUrl + "/releases");
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                try { k.SetValue("EstimatedSize", (int)Math.Max(1, new FileInfo(exe).Length / 1024), RegistryValueKind.DWord); } catch { }
            }
        }

        /// <summary>Start menu shortcut, through WScript.Shell (late bound).</summary>
        private static void CreateShortcut()
        {
            object shell = null, link = null;
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell");
                shell = Activator.CreateInstance(t);
                link = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { AppInfo.StartMenuShortcut });
                var lt = link.GetType();
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { AppInfo.InstalledExe });
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { AppInfo.InstallDir });
                lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { AppInfo.InstalledExe + ",0" });
                lt.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { L.T("shortcut_description") });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            catch (Exception ex) { Log.Error("Shortcut", ex); }
            finally
            {
                if (link != null && Marshal.IsComObject(link)) Marshal.ReleaseComObject(link);
                if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
            }
        }

        // ------------------------------------------------------------------ uninstall
        public static int Uninstall(bool quiet)
        {
            if (!quiet && MessageBox.Show(L.T("uninstall_confirm"), L.T("uninstall_title"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK)
                return 2;
            try
            {
                Log.Write("Uninstalling");
                Instance.StopRunning(TimeSpan.FromSeconds(10));
                SetAutostart(false);
                TryDelete(() => Registry.CurrentUser.DeleteSubKeyTree(AppInfo.UninstallKey, false));
                TryDelete(() => File.Delete(AppInfo.StartMenuShortcut));
                Settings.DeleteAll();
                if (!quiet) MessageBox.Show(L.T("uninstall_done"), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                DeleteInstallDir();   // last: when run from the install folder, this process exits right after
                return 0;
            }
            catch (Exception ex)
            {
                Log.Error("Uninstall", ex);
                if (!quiet) MessageBox.Show(ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static void DeleteInstallDir()
        {
            var dir = AppInfo.InstallDir;
            if (!Directory.Exists(dir)) return;
            if (AppInfo.IsRunningInstalled)
            {
                // A running exe cannot delete itself, but it can be moved: it goes to %TEMP% (removed by the next
                // install or by Windows), then the now-empty folder is removed.
                var parked = Path.Combine(Path.GetTempPath(), AppInfo.Name + "-uninstalled-" + Guid.NewGuid().ToString("N") + ".exe");
                TryDelete(() => File.Move(AppInfo.ExePath, parked));
            }
            TryDelete(() => Directory.Delete(dir, true));
        }

        /// <summary>Removes downloaded updates and uninstalled copies left in %TEMP% by previous runs.</summary>
        private static void CleanTemporaryFiles()
        {
            var temp = Path.GetTempPath();
            try
            {
                foreach (var d in Directory.GetDirectories(temp, AppInfo.Name + "-update*")) TryDelete(() => Directory.Delete(d, true));
                foreach (var f in Directory.GetFiles(temp, AppInfo.Name + "-uninstalled-*.exe")) TryDelete(() => File.Delete(f));
            }
            catch (Exception ex) { Log.Error("Temp cleanup", ex); }
        }

        private static void TryDelete(Action action)
        {
            try { action(); }
            catch (Exception ex) { Log.Write("Cleanup step failed: " + ex.Message); }
        }
    }
}
