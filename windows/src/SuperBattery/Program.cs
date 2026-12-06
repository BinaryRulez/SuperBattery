using System;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using SuperBattery.Core;
using SuperBattery.Power;
using SuperBattery.Setup;
using SuperBattery.Tray;
using SuperBattery.Util;

namespace SuperBattery
{
    /// <summary>
    /// Entry point.
    ///   (no argument)   from anywhere but the install folder: install / update, then start
    ///                   from the install folder: run in the notification area
    ///   --install       install or update, then start the installed copy (--no-launch to skip, --quiet: no dialogs)
    ///   --register      (internal) run by the installer on the installed copy: startup entry, Start menu, Installed apps
    ///   --uninstall     remove SuperBattery (--quiet: no dialogs)
    ///   --portable      run in the notification area without installing (development)
    ///   --selftest      internal checks, exit code 0 when everything is fine (CI)
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            var a = args.Select(x => x.Trim().ToLowerInvariant()).ToArray();
            bool Has(string flag) => a.Contains(flag);
            var quiet = Has("--quiet");

            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            L.Apply(Settings.Language);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                if (Has("--selftest")) return SelfTest();
                if (Has("--uninstall")) return Installer.Uninstall(quiet);
                if (Has("--register")) return Installer.Register(quiet);
                if (Has("--portable")) return RunTray(false, false, true);
                if (Has("--install") || !AppInfo.IsRunningInstalled) return Installer.Install(quiet, !Has("--no-launch"));
                return RunTray(Has("--first-run"), Has("--updated"), Has("--autostart"));
            }
            catch (Exception ex)
            {
                Log.Error("Fatal", ex);
                if (!quiet) MessageBox.Show(ex.ToString(), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static int RunTray(bool firstRun, bool updated, bool autostart)
        {
            using (var mutex = new Mutex(true, Instance.MutexName, out var createdNew))
            {
                if (!createdNew) return 0;   // already running

                // Starting SuperBattery by hand (Start menu) after a "Quit" turns autostart back on, if wanted.
                if (!autostart && AppInfo.IsRunningInstalled && Settings.StartAtLogin) Installer.SetAutostart(true);

                Application.ThreadException += (s, e) => Log.Error("UI", e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Unhandled: " + e.ExceptionObject);
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                using (var app = new TrayApp(firstRun, updated))
                    Application.Run(app);
                mutex.ReleaseMutex();
            }
            return 0;
        }

        /// <summary>Checks run by CI on a Windows runner (which has no battery).</summary>
        private static int SelfTest()
        {
            var errors = 0;
            void Check(bool ok, string what)
            {
                Console.WriteLine((ok ? "ok    " : "FAIL  ") + what);
                if (ok) return;
                errors++;
                Log.Write("SELFTEST FAILED: " + what);
            }

            Check(L.TablesMatch(), "EN/FR string tables have the same keys");
            Check(AppInfo.Version.Major >= 1, "assembly version is set from VERSION");

            // Estimates: same rules as the Mac version.
            Check(Estimates.MinutesLeft(30000, 10000) == 180, "30 Wh at 10 W = 3 h");
            Check(Estimates.MinutesLeft(30000, 100) == null, "no estimate while the draw is tiny");
            Check(Estimates.MinutesToFull(20000, 50000, 30000) == 60, "30 Wh missing at 30 W = 1 h to full");
            Check(Estimates.HealthPercent(41000, 50000) == 82, "health 41/50 Wh = 82 %");
            Check(Math.Abs(Estimates.Smooth(10, 20, 1e6) - 20) < 1e-6, "smoothing converges");
            Check(Estimates.Smooth(10, 20, 0) == 10, "smoothing with no elapsed time keeps the value");
            Check(Estimates.GainMinutes(12, 120, 100, 100) == 360, "closing an app using all the CPU at 12 W");
            Check(Estimates.GainMinutes(0.2, 120, 50, 100) == null, "no gain below 0.5 W");
            Estimates.Age(new DateTime(2023, 10, 23), new DateTime(2026, 1, 22), out var y, out var m);
            Check(y == 2 && m == 2, "age 2023-10-23 → 2026-01-22 = 2 years 2 months");
            Check(Estimates.ManufactureDate(2023, 10, 23, new DateTime(2026, 1, 1)) == new DateTime(2023, 10, 23), "valid manufacture date");
            Check(Estimates.ManufactureDate(23, 10, 23, new DateTime(2026, 1, 1)) == new DateTime(2023, 10, 23), "two-digit year");
            Check(Estimates.ManufactureDate(0, 0, 0, DateTime.Today) == null, "empty manufacture date rejected");
            Check(Estimates.ManufactureDate(2023, 2, 30, DateTime.Today) == null, "February 30 rejected");
            Check(Estimates.ManufactureDate(2030, 1, 1, new DateTime(2026, 1, 1)) == null, "future date rejected");

            // Formatting
            L.Apply("en");
            Check(L.HoursMinutes(185) == "3h05", "3h05");
            Check(L.Duration(12) == "12 min", "12 min");
            Check(L.Age(2, 3) == "2 years and 3 months", "English age");
            Check(L.Integer(52000) == "52,000", "English thousands");
            Check(L.Watts(7.25) == "7.3 W" || L.Watts(7.25) == "7.2 W", "English watts");
            Check(L.LongDate(new DateTime(2023, 10, 23)) == "October 23, 2023", "English date");
            L.Apply("fr");
            Check(L.Age(1, 0) == "1 an", "French age");
            Check(L.Integer(52000) == "52 000", "French thousands, got " + L.Integer(52000));
            Check(L.Watts(7.5) == "7,5 W", "French watts");
            Check(L.Percent(80) == "80 %", "French percent");
            Check(L.LongDate(new DateTime(2023, 10, 23)) == "23 octobre 2023", "French date");
            L.Apply(Settings.Language);

            // Update checksums (SHA256SUMS.txt is shared with the Mac archive)
            var sums = "aaa111  SuperBattery.zip\nBBB222  SuperBattery.exe\n";
            Check(Updater.ExpectedHash(sums, "SuperBattery.exe") == "bbb222", "checksum of the exe found in SHA256SUMS.txt");
            Check(Updater.ExpectedHash(sums, "Other.exe") == null, "unknown file has no checksum");

            // Icons
            foreach (var text in new[] { "3h", "45m", "100", "…", "–" })
                using (var icon = TrayIcon.Render(text, 42, false, true, new Size(16, 16)))
                    Check(icon.Width == 16, "tray icon \"" + text + "\" renders at 16 px");
            using (var icon = TrayIcon.Render("10h", 5, true, false, new Size(32, 32))) Check(icon.Width == 32, "tray icon renders at 32 px");
            using (var icon = TrayIcon.AppIcon(new Size(32, 32))) Check(icon.Width == 32, "application icon is embedded");
            var preview = Environment.GetEnvironmentVariable("SUPERBATTERY_ICON_PREVIEW");
            if (!string.IsNullOrEmpty(preview))
            {
                // Enlarged pictures of the tray icon, uploaded by CI to check how it looks.
                System.IO.Directory.CreateDirectory(preview);
                foreach (var px in new[] { 16, 20, 24, 32 })
                    foreach (var text in new[] { "79", "100", "3h", "45m", "…" })
                        using (var icon = TrayIcon.Render(text, 79, text == "100", text == "45m", new Size(px, px)))
                        using (var bmp = icon.ToBitmap())
                        using (var big = new Bitmap(px * 8, px * 8))
                        {
                            using (var g = Graphics.FromImage(big))
                            {
                                g.Clear(Color.FromArgb(32, 32, 32));
                                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                                g.DrawImage(bmp, 0, 0, px * 8, px * 8);
                            }
                            big.Save(System.IO.Path.Combine(preview, px + "-" + (text == "…" ? "dots" : text) + ".png"));
                            if (px == 16 || px == 24)
                            {
                                Console.WriteLine("      icon \"" + text + "\" at " + px + " px:");
                                for (var yy = 0; yy < px; yy++)
                                {
                                    var line = new System.Text.StringBuilder("      |");
                                    for (var xx = 0; xx < px; xx++)
                                    {
                                        var c = bmp.GetPixel(xx, yy);
                                        var lum = c.A * (c.R + c.G + c.B) / 3 / 255;
                                        line.Append(c.A < 40 ? ' ' : lum > 170 ? '#' : lum > 90 ? '+' : c.A > 128 ? 'o' : '.');
                                    }
                                    Console.WriteLine(line.Append('|'));
                                }
                            }
                        }
            }
            Check(TrayIcon.ShortTime(185) == "3h" && TrayIcon.ShortTime(45) == "45m" && TrayIcon.ShortTime(null) == "…", "short time texts");

            // Hardware access must never throw, battery or not.
            try
            {
                var b = Battery.Read();
                Console.WriteLine("      battery: " + (b == null ? "none" : b.Percent + " %, " + (b.RemainingMwh?.ToString() ?? "?") + " mWh, rate " + (b.RateMw?.ToString() ?? "?") + " mW"));
                Check(true, "battery read");
            }
            catch (Exception ex) { Check(false, "battery read: " + ex.Message); }

            try
            {
                var hunter = new EnergyHunter();
                hunter.Sample();
                var burn = DateTime.UtcNow.AddMilliseconds(600);
                while (DateTime.UtcNow < burn) { }   // some CPU for the measure (our own process is excluded)
                hunter.Sample();
                Console.WriteLine("      top apps: " + string.Join(", ", hunter.Top(3).Select(x => x.Name + " " + x.Cpu.ToString("0"))));
                Check(hunter.TotalCpu >= 0, "process CPU sampling");
            }
            catch (Exception ex) { Check(false, "process CPU sampling: " + ex.Message); }

            Console.WriteLine(errors == 0 ? "All self-tests passed." : errors + " self-test(s) failed.");
            return errors == 0 ? 0 : 4;
        }
    }
}
