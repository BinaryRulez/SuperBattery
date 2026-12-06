using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using SuperBattery.Core;
using SuperBattery.Power;
using SuperBattery.Setup;
using SuperBattery.Util;

namespace SuperBattery.Tray
{
    /// <summary>
    /// The notification-area application. A click (left or right) opens the menu: a live part at the top (battery,
    /// health, power-hungry apps), refreshed in place while open at the same pace as the icon, then the settings.
    /// </summary>
    internal sealed class TrayApp : ApplicationContext
    {
        private static readonly int[] RefreshChoices = { 1, 2, 5, 10, 30, 60 };

        private readonly SynchronizationContext _ui;
        private readonly NotifyIcon _icon;
        private readonly ContextMenuStrip _menu = new ContextMenuStrip { ShowImageMargin = true };
        private readonly EnergyHunter _hunter = new EnergyHunter();
        private readonly System.Windows.Forms.Timer _refreshTimer = new System.Windows.Forms.Timer();
        private readonly System.Windows.Forms.Timer _hunterTimer = new System.Windows.Forms.Timer { Interval = 5000 };
        private readonly System.Windows.Forms.Timer _updateTimer = new System.Windows.Forms.Timer { Interval = 3600 * 1000 };
        private readonly EventWaitHandle _exitEvent;
        private readonly RegisteredWaitHandle _exitWait;
        private readonly Dictionary<string, DateTime> _lastAlert = new Dictionary<string, DateTime>();

        // Battery state
        private Battery _last;
        private double? _smoothedDraw;   // mW
        private DateTime _lastDrawSample;
        private bool? _lastOnAC;
        private Icon _currentIcon;
        private string _iconKey;

        // Open menu: its first rows are updated in place at each refresh.
        private bool _menuOpen;
        private readonly List<ToolStripItem> _liveItems = new List<ToolStripItem>();
        private List<AppUsage> _shownApps = new List<AppUsage>();

        private Updater.ReleaseInfo _available;
        private bool _checking, _exiting;

        public TrayApp(bool firstRun, bool updated)
        {
            _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

            _icon = new NotifyIcon { ContextMenuStrip = _menu, Visible = false };
            _icon.MouseUp += (s, e) => { if (e.Button == MouseButtons.Left) ShowMenu(); };
            _icon.BalloonTipClicked += (s, e) => { if (_available != null) OfferUpdate(_available); };
            _menu.Opening += (s, e) => { _menuOpen = false; BuildMenu(); _menuOpen = true; };
            _menu.Closed += (s, e) => _menuOpen = false;

            // React immediately when the charger is plugged in or out, menu open or not.
            SystemEvents.PowerModeChanged += OnPowerModeChanged;

            _hunter.Sample();
            _hunterTimer.Tick += (s, e) => HuntTick();
            _hunterTimer.Start();
            _refreshTimer.Tick += (s, e) => Refresh();
            RestartRefreshTimer();
            Refresh();
            _icon.Visible = true;

            // Signal from the installer: exit before an update, without touching autostart.
            _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Instance.ExitEventName);
            _exitWait = ThreadPool.RegisterWaitForSingleObject(_exitEvent, (s, t) => _ui.Post(_ => Shutdown(false), null), null, Timeout.Infinite, true);

            if (firstRun) _icon.ShowBalloonTip(8000, L.T("installed_title"), L.T("installed_text"), ToolTipIcon.Info);
            else if (updated) _icon.ShowBalloonTip(6000, L.T("updated_title"), L.T("updated_text", AppInfo.VersionText), ToolTipIcon.Info);

            // Daily update check: the timer only looks every hour whether a check is due (survives sleep).
            _updateTimer.Tick += (s, e) => AutoUpdateCheck();
            _updateTimer.Start();
            var first = new System.Windows.Forms.Timer { Interval = 15000 };
            first.Tick += (s, e) => { first.Dispose(); AutoUpdateCheck(); };
            first.Start();
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.StatusChange) _ui.Post(_ => Refresh(), null);
        }

        private void RestartRefreshTimer()
        {
            _refreshTimer.Stop();
            _refreshTimer.Interval = Settings.RefreshSeconds * 1000;
            _refreshTimer.Start();
        }

        // ------------------------------------------------------------------ battery life
        /// <summary>Current draw in watts (smoothed when available).</summary>
        private double? Watts(Battery b)
        {
            if (_smoothedDraw.HasValue) return _smoothedDraw.Value / 1000;
            if (b.RateMw.HasValue && b.RateMw.Value < 0) return -b.RateMw.Value / 1000;
            return null;
        }

        /// <summary>Live estimate: remaining energy / smoothed draw.</summary>
        private int? LiveMinutes(Battery b) =>
            _smoothedDraw.HasValue && b.RemainingMwh.HasValue ? Estimates.MinutesLeft(b.RemainingMwh.Value, _smoothedDraw.Value) : null;

        private int? MinutesToFull(Battery b) =>
            b.Charging && b.RateMw.HasValue && b.RemainingMwh.HasValue && b.FullMwh.HasValue
                ? Estimates.MinutesToFull(b.RemainingMwh.Value, b.FullMwh.Value, b.RateMw.Value) : null;

        /// <summary>Minutes shown in the icon and tooltip, following the chosen estimate.</summary>
        private int? ShownMinutes(Battery b)
        {
            var live = LiveMinutes(b);
            return Settings.UseWindowsEstimate ? (b.WindowsMinutesLeft ?? live) : (live ?? b.WindowsMinutesLeft);
        }

        /// <summary>Battery life gained (minutes) by closing this app: estimate.</summary>
        private int? GainMinutes(AppUsage a, Battery b)
        {
            if (b.OnAC) return null;
            var p = Watts(b);
            var rem = LiveMinutes(b) ?? b.WindowsMinutesLeft;
            if (p == null || rem == null) return null;
            return Estimates.GainMinutes(p.Value, rem.Value, a.Cpu, _hunter.TotalCpu);
        }

        private void Refresh()
        {
            Battery b;
            try { b = Battery.Read(); }
            catch (Exception ex) { Log.Error("Battery", ex); b = null; }

            if (b == null)
            {
                _last = null;
                SetIcon("–", null, false, false, AppInfo.Name + " — " + L.T("no_battery"));
                if (_menuOpen) SyncLiveSection();
                return;
            }

            if (_lastOnAC != b.OnAC) { _smoothedDraw = null; _lastOnAC = b.OnAC; }
            if (!b.OnAC && b.RateMw.HasValue && b.RateMw.Value < 0)
            {
                var now = DateTime.UtcNow;
                _smoothedDraw = _smoothedDraw.HasValue
                    ? Estimates.Smooth(_smoothedDraw.Value, -b.RateMw.Value, (now - _lastDrawSample).TotalSeconds)
                    : -b.RateMw.Value;
                _lastDrawSample = now;
            }
            _last = b;

            string text, tip;
            if (b.OnAC)
            {
                var full = MinutesToFull(b);
                text = Settings.IconShowsPercent || !b.Charging || full == null ? b.Percent.ToString() : TrayIcon.ShortTime(full);
                tip = b.Charging && full != null ? L.T("tip_until_full", L.HoursMinutes(full.Value)) : L.T(b.Charging ? "state_charging" : "state_plugged");
            }
            else
            {
                var mins = ShownMinutes(b);
                text = Settings.IconShowsPercent ? b.Percent.ToString() : TrayIcon.ShortTime(mins);
                tip = mins.HasValue ? L.T("tip_left", L.HoursMinutes(mins.Value)) : L.T("calculating");
            }
            var alert = Settings.HuntAlerts && !b.OnAC && _hunter.Top(1).FirstOrDefault()?.Cpu >= Estimates.HogThreshold;
            tip = (alert ? "⚠ " : "") + AppInfo.Name + " — " + tip + " · " + L.Percent(b.Percent);
            SetIcon(text, b.Percent, b.OnAC, alert, tip);
            if (_menuOpen) SyncLiveSection();
        }

        private void SetIcon(string text, int? level, bool plugged, bool alert, string tooltip)
        {
            var key = text + "|" + level + "|" + plugged + "|" + alert;
            if (key != _iconKey)
            {
                var old = _currentIcon;
                _currentIcon = TrayIcon.Render(text, level, plugged, alert);
                _icon.Icon = _currentIcon;
                old?.Dispose();
                _iconKey = key;
            }
            // NotifyIcon.Text is limited to 63 characters on .NET Framework.
            _icon.Text = tooltip.Length > 63 ? tooltip.Substring(0, 62) + "…" : tooltip;
        }

        // ------------------------------------------------------------------ power-hungry apps
        private void HuntTick()
        {
            try { _hunter.Sample(); }
            catch (Exception ex) { Log.Error("Hunter", ex); return; }
            var b = _last;
            if (!Settings.HuntAlerts || b == null || b.OnAC) return;
            foreach (var a in _hunter.Top(3).Where(a => a.Cpu >= Estimates.HogThreshold))
            {
                if (_lastAlert.TryGetValue(a.Key, out var t) && (DateTime.UtcNow - t).TotalMinutes < 30) continue;
                _lastAlert[a.Key] = DateTime.UtcNow;
                var body = L.T("hog_body", L.Percent((int)Math.Round(a.Cpu)));
                var g = GainMinutes(a, b);
                if (g.HasValue) body += L.T("hog_gain", L.Duration(g.Value));
                _icon.ShowBalloonTip(10000, L.T("hog_title", a.Name), body, ToolTipIcon.Warning);
                break;   // one balloon at a time
            }
        }

        // ------------------------------------------------------------------ menu: live part
        private sealed class Row
        {
            public string Text;
            public string ExePath;      // non-null → clickable row (closes that app)
            public bool Separator;
            public bool Bold;
        }

        private List<Row> LiveRows()
        {
            var rows = new List<Row>();
            void Add(string text, bool bold = false) => rows.Add(new Row { Text = text, Bold = bold });
            var b = _last;
            if (b == null)
            {
                Add(L.T("no_battery_menu"));
                rows.Add(new Row { Separator = true });
                return rows;
            }

            var state = b.OnAC ? L.T(b.Charging ? "state_charging" : "state_plugged") : L.T("state_battery");
            Add(L.T("battery", L.Percent(b.Percent), state), true);
            if (!b.OnAC)
            {
                var live = LiveMinutes(b);
                Add(L.T("live_estimate", live.HasValue ? L.HoursMinutes(live.Value) : L.T("calculating")));
                Add(L.T("windows_estimate", b.WindowsMinutesLeft.HasValue ? L.HoursMinutes(b.WindowsMinutesLeft.Value) : L.T("calculating")));
            }
            else if (b.Charging)
            {
                var full = MinutesToFull(b);
                Add(L.T("full_in", full.HasValue ? L.HoursMinutes(full.Value) : L.T("calculating")));
            }
            if (b.InstantWatts.HasValue && b.RateMw.HasValue)
                Add(L.T(b.RateMw.Value < 0 ? "current_draw" : "charging_power", L.Watts(b.InstantWatts.Value)));
            rows.Add(new Row { Separator = true });

            // Battery health
            var before = rows.Count;
            if (b.FullMwh.HasValue && b.DesignMwh.HasValue)
            {
                var pct = Estimates.HealthPercent(b.FullMwh.Value, b.DesignMwh.Value);
                if (pct.HasValue) Add(L.T("capacity", L.Percent(pct.Value), L.Integer(b.FullMwh.Value), L.Integer(b.DesignMwh.Value)));
            }
            if (b.Cycles.HasValue) Add(L.T("cycles", b.Cycles.Value));
            if (b.Manufactured.HasValue)
            {
                Estimates.Age(b.Manufactured.Value, DateTime.Today, out var y, out var m);
                Add(L.T("age_made", L.Age(y, m), L.LongDate(b.Manufactured.Value)));
            }
            if (rows.Count > before) rows.Add(new Row { Separator = true });

            // Power-hungry apps. While the menu is open, the displayed order is kept and new apps are added at the end,
            // so a row never switches to another app right when it is clicked.
            Add(L.T("hungry_header"), true);
            var tops = _hunter.Top(5);
            if (_menuOpen)
            {
                foreach (var a in tops)
                    if (_shownApps.Count < 8 && !_shownApps.Any(x => x.Key == a.Key)) _shownApps.Add(a);
            }
            else _shownApps = tops;
            if (_shownApps.Count == 0) Add(L.T("nothing_hungry"));
            foreach (var shown in _shownApps)
            {
                var a = new AppUsage { Key = shown.Key, Name = shown.Name, ExePath = shown.ExePath, Cpu = _hunter.Usage(shown.Key)?.Cpu ?? 0 };
                var cpu = a.Cpu < 1 ? "< " + L.Percent(1) : L.Percent((int)Math.Round(a.Cpu));
                var text = L.T("app_cpu", a.Name, cpu);
                var g = GainMinutes(a, b);
                if (g.HasValue) text += L.T("gain_if_closed", L.Duration(g.Value));
                if (a.Cpu >= Estimates.HogThreshold) text = "⚠ " + text;
                rows.Add(new Row { Text = text, ExePath = a.ExePath });
            }
            rows.Add(new Row { Separator = true });
            return rows;
        }

        private static bool Matches(ToolStripItem item, Row row) =>
            row.Separator ? item is ToolStripSeparator : (row.ExePath != null ? item is ToolStripMenuItem : item is ToolStripLabel);

        private ToolStripItem CreateItem(Row row)
        {
            if (row.Separator) return new ToolStripSeparator();
            if (row.ExePath == null) return new ToolStripLabel { Margin = new Padding(0, 2, 0, 2) };
            var item = new ToolStripMenuItem();
            item.Click += (s, e) => EnergyHunter.CloseApp(((ToolStripItem)s).Tag as string);
            return item;
        }

        private void Configure(ToolStripItem item, Row row)
        {
            if (row.Separator) return;
            if (item.Text != row.Text) item.Text = row.Text;
            var bold = row.Bold ? FontStyle.Bold : FontStyle.Regular;
            if (item.Font.Style != bold) item.Font = new Font(_menu.Font, bold);
            if ((item.Tag as string) != row.ExePath)
            {
                item.Tag = row.ExePath;
                var old = item.Image;
                item.Image = SmallIcon(row.ExePath);
                old?.Dispose();
            }
        }

        private static Image SmallIcon(string path)
        {
            if (path == null) return null;
            try
            {
                using (var ic = Icon.ExtractAssociatedIcon(path))
                    return ic == null ? null : new Bitmap(ic.ToBitmap(), SystemInformation.SmallIconSize);
            }
            catch { return null; }
        }

        /// <summary>Updates the first rows of the menu in place: only what changed is recreated, so the open menu does not flicker.</summary>
        private void SyncLiveSection()
        {
            var rows = LiveRows();
            _menu.SuspendLayout();
            try
            {
                for (var i = 0; i < rows.Count; i++)
                {
                    if (i < _liveItems.Count && Matches(_liveItems[i], rows[i]))
                    {
                        Configure(_liveItems[i], rows[i]);
                        continue;
                    }
                    var item = CreateItem(rows[i]);
                    Configure(item, rows[i]);
                    if (i < _liveItems.Count)
                    {
                        _menu.Items.Remove(_liveItems[i]);
                        _liveItems[i].Dispose();
                        _liveItems[i] = item;
                    }
                    else _liveItems.Add(item);
                    _menu.Items.Insert(i, item);
                }
                while (_liveItems.Count > rows.Count)
                {
                    var last = _liveItems[_liveItems.Count - 1];
                    _liveItems.RemoveAt(_liveItems.Count - 1);
                    _menu.Items.Remove(last);
                    last.Dispose();
                }
            }
            finally { _menu.ResumeLayout(); }
        }

        // ------------------------------------------------------------------ menu: settings
        private void BuildMenu()
        {
            Refresh();
            foreach (var item in _menu.Items.Cast<ToolStripItem>().ToList()) item.Dispose();
            _menu.Items.Clear();
            _liveItems.Clear();
            SyncLiveSection();

            AddCheck(L.T("use_live"), !Settings.UseWindowsEstimate, () => { Settings.UseWindowsEstimate = false; Refresh(); });
            AddCheck(L.T("use_windows"), Settings.UseWindowsEstimate, () => { Settings.UseWindowsEstimate = true; Refresh(); });
            AddCheck(L.T("icon_percent"), Settings.IconShowsPercent, () => { Settings.IconShowsPercent = !Settings.IconShowsPercent; Refresh(); });
            AddCheck(L.T("hog_alerts"), Settings.HuntAlerts, () => { Settings.HuntAlerts = !Settings.HuntAlerts; Refresh(); });

            var interval = Settings.RefreshSeconds;
            var refresh = new ToolStripMenuItem(L.T("refresh_every", interval));
            foreach (var sec in RefreshChoices)
            {
                var label = sec == 1 ? L.T("every_second") : sec == 60 ? L.T("every_minute") : L.T("every_seconds", sec);
                var s = sec;
                refresh.DropDownItems.Add(Check(label, interval == sec, () => { Settings.RefreshSeconds = s; RestartRefreshTimer(); Refresh(); }));
            }
            _menu.Items.Add(refresh);

            if (AppInfo.IsRunningInstalled)
                AddCheck(L.T("start_at_login"), Installer.IsAutostartEnabled, () =>
                {
                    var on = !Installer.IsAutostartEnabled;
                    Settings.StartAtLogin = on;
                    Installer.SetAutostart(on);
                });

            var setting = Settings.Language;
            var language = new ToolStripMenuItem(L.T("language"));
            language.DropDownItems.Add(Check(L.T("lang_auto"), setting != "en" && setting != "fr", () => SetLanguage("auto")));
            language.DropDownItems.Add(new ToolStripSeparator());
            language.DropDownItems.Add(Check(L.T("lang_en"), setting == "en", () => SetLanguage("en")));
            language.DropDownItems.Add(Check(L.T("lang_fr"), setting == "fr", () => SetLanguage("fr")));
            _menu.Items.Add(language);

            _menu.Items.Add(new ToolStripSeparator());
            if (_available != null && Updater.IsNewer(_available))
            {
                var r = _available;
                var install = new ToolStripMenuItem(L.T("install_update", r.Version.ToString(3)), null, (s, e) => OfferUpdate(r));
                install.Font = new Font(_menu.Font, FontStyle.Bold);
                _menu.Items.Add(install);
            }
            var updates = new ToolStripMenuItem(L.T("updates"));
            updates.DropDownItems.Add(new ToolStripMenuItem(L.T("check_now"), null, (s, e) => CheckForUpdatesNow()) { Enabled = !_checking });
            updates.DropDownItems.Add(Check(L.T("check_auto"), Settings.AutoUpdateCheck, () => Settings.AutoUpdateCheck = !Settings.AutoUpdateCheck));
            _menu.Items.Add(updates);
            _menu.Items.Add(new ToolStripMenuItem(L.T("website"), null, (s, e) => OpenUrl(AppInfo.RepoUrl)));
            if (AppInfo.IsRunningInstalled)
                _menu.Items.Add(new ToolStripMenuItem(L.T("uninstall"), null, (s, e) => StartUninstall()));

            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(new ToolStripLabel(L.T("version", AppInfo.VersionText)) { ForeColor = SystemColors.GrayText });
            _menu.Items.Add(new ToolStripMenuItem(L.T("quit"), null, (s, e) => Shutdown(true)));
        }

        private ToolStripMenuItem Check(string text, bool on, Action action) =>
            new ToolStripMenuItem(text, null, (s, e) => action()) { Checked = on };

        private void AddCheck(string text, bool on, Action action) => _menu.Items.Add(Check(text, on, action));

        private void SetLanguage(string lang)
        {
            Settings.Language = lang;
            L.Apply(lang);
            Refresh();
        }

        /// <summary>Opens the menu on a left click too (NotifyIcon only does it for the right button).</summary>
        private void ShowMenu()
        {
            try
            {
                typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(_icon, null);
            }
            catch (Exception ex) { Log.Error("Show menu", ex); }
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Error("Open " + url, ex); }
        }

        /// <summary>The installed copy uninstalls in its own process (with its confirmation dialog) and stops this one.</summary>
        private static void StartUninstall()
        {
            try { Process.Start(new ProcessStartInfo(AppInfo.InstalledExe, "--uninstall") { UseShellExecute = false, WorkingDirectory = System.IO.Path.GetTempPath() }); }
            catch (Exception ex) { Log.Error("Uninstall", ex); }
        }

        // ------------------------------------------------------------------ updates
        private void AutoUpdateCheck()
        {
            if (!Settings.AutoUpdateCheck || _checking) return;
            var lastCheck = Settings.LastUpdateCheck;
            if (lastCheck.HasValue && (DateTime.UtcNow - lastCheck.Value.ToUniversalTime()).TotalHours < 23) return;
            FetchLatest((r, error) =>
            {
                if (error != null) return;
                Settings.LastUpdateCheck = DateTime.UtcNow;
                if (r != null && Updater.IsNewer(r) && Settings.NotifiedVersion != r.Version.ToString(3))
                {
                    Settings.NotifiedVersion = r.Version.ToString(3);
                    _icon.ShowBalloonTip(10000, L.T("update_available_title", r.Version.ToString(3)), L.T("update_notification"), ToolTipIcon.Info);
                }
            });
        }

        private void CheckForUpdatesNow()
        {
            FetchLatest((r, error) =>
            {
                if (error != null)
                {
                    MessageBox.Show(L.T("update_check_failed", error.Message), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                Settings.LastUpdateCheck = DateTime.UtcNow;
                if (!Updater.IsNewer(r))
                    MessageBox.Show(L.T("update_none", AppInfo.VersionText), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                else
                    OfferUpdate(r);
            });
        }

        /// <summary>Asks GitHub for the latest release in the background; calls back on the UI thread.</summary>
        private void FetchLatest(Action<Updater.ReleaseInfo, Exception> done)
        {
            if (_checking) return;
            _checking = true;
            Task.Run(() =>
            {
                Updater.ReleaseInfo r = null;
                Exception error = null;
                try { r = Updater.GetLatest(); }
                catch (Exception ex) { Log.Error("Update check", ex); error = ex; }
                _ui.Post(_ =>
                {
                    _checking = false;
                    if (r != null) _available = Updater.IsNewer(r) ? r : null;
                    done(r, error);
                }, null);
            });
        }

        private void OfferUpdate(Updater.ReleaseInfo r)
        {
            var text = L.T("update_available_text", r.Version.ToString(3), AppInfo.VersionText);
            if (MessageBox.Show(text, L.T("update_available_title", r.Version.ToString(3)), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Task.Run(() =>
            {
                try { Updater.DownloadAndInstall(r); }   // the new version's installer then asks us to exit
                catch (Exception ex)
                {
                    Log.Error("Update", ex);
                    _ui.Post(_ => MessageBox.Show(L.T("update_failed", ex.Message), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error), null);
                }
            });
        }

        // ------------------------------------------------------------------ exit
        /// <param name="userQuit">true: "Quit" from the menu, which also removes the startup entry. false: stopped by the installer.</param>
        private void Shutdown(bool userQuit)
        {
            if (_exiting) return;
            _exiting = true;
            if (userQuit && AppInfo.IsRunningInstalled) Installer.SetAutostart(false);
            _refreshTimer.Stop();
            _hunterTimer.Stop();
            _updateTimer.Stop();
            _icon.Visible = false;
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                _exitWait?.Unregister(null);
                _exitEvent?.Dispose();
                _refreshTimer.Dispose();
                _hunterTimer.Dispose();
                _updateTimer.Dispose();
                _icon.Dispose();
                _currentIcon?.Dispose();
                _menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
