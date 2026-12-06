using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SuperBattery.Tray
{
    /// <summary>
    /// Draws the notification-area icon: a short text (time left or percentage) above a thin battery-level bar.
    /// The text is white on a dark taskbar and black on a light one.
    /// </summary>
    internal static class TrayIcon
    {
        /// <summary>Text for the icon: "3h", "45m", "82"…; the tooltip and the menu give the exact values.</summary>
        public static string ShortTime(int? minutes)
        {
            if (minutes == null) return "…";
            var m = minutes.Value;
            if (m < 60) return m + "m";
            return (m / 60) + "h";
        }

        /// <param name="level">battery level 0-100, or null for no battery.</param>
        /// <param name="plugged">plugged in (the bar turns blue).</param>
        /// <param name="alert">an app drains the battery (orange dot).</param>
        public static Icon Render(string text, int? level, bool plugged, bool alert, Size? size = null)
        {
            var sz = size ?? SystemInformation.SmallIconSize;
            int w = Math.Max(sz.Width, 16), h = Math.Max(sz.Height, 16);
            var fg = TaskbarIsLight() ? Color.FromArgb(20, 20, 20) : Color.White;

            using (var bmp = new Bitmap(w, h))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                    var barH = Math.Max(2, h / 8);
                    var textArea = new RectangleF(0, 0, w, h - barH - 1);

                    // Text, as large as fits.
                    using (var brush = new SolidBrush(fg))
                    using (var fmt = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    {
                        var px = textArea.Height * 1.05f;
                        Font font = null;
                        try
                        {
                            for (; px > 5; px -= 0.5f)
                            {
                                font?.Dispose();
                                font = new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel);
                                var measured = g.MeasureString(text, font, 1000, fmt);
                                if (measured.Width <= w + 0.5f && measured.Height <= textArea.Height + 2) break;
                            }
                            g.DrawString(text, font, brush, new RectangleF(-1, 0, w + 2, textArea.Height + 1), fmt);
                        }
                        finally { font?.Dispose(); }
                    }

                    // Battery-level bar along the bottom.
                    if (level.HasValue)
                    {
                        var y = h - barH;
                        using (var back = new SolidBrush(Color.FromArgb(90, fg)))
                            g.FillRectangle(back, 0, y, w, barH);
                        var lv = Math.Max(0, Math.Min(100, level.Value));
                        var color = plugged ? Color.FromArgb(0, 150, 255)
                            : lv <= 10 ? Color.FromArgb(235, 50, 40)
                            : lv <= 20 ? Color.FromArgb(255, 150, 0)
                            : Color.FromArgb(40, 200, 80);
                        using (var fill = new SolidBrush(color))
                            g.FillRectangle(fill, 0, y, Math.Max(1, w * lv / 100f), barH);
                    }

                    if (alert)
                    {
                        var d = Math.Max(4, w / 4);
                        using (var orange = new SolidBrush(Color.FromArgb(255, 140, 0)))
                            g.FillEllipse(orange, w - d, 0, d, d);
                    }
                }

                var hIcon = bmp.GetHicon();
                try
                {
                    using (var tmp = Icon.FromHandle(hIcon))
                        return (Icon)tmp.Clone();   // owns its own copy: the handle can be destroyed now
                }
                finally { DestroyIcon(hIcon); }
            }
        }

        /// <summary>Windows 10/11 light taskbar ("SystemUsesLightTheme" = 1).</summary>
        private static bool TaskbarIsLight()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return k?.GetValue("SystemUsesLightTheme") is int v && v == 1;
            }
            catch { return false; }
        }

        /// <summary>The application icon embedded in the exe.</summary>
        public static Icon AppIcon(Size size)
        {
            using (var s = typeof(TrayIcon).Assembly.GetManifestResourceStream("SuperBattery.app.ico"))
                return new Icon(s, size);
        }

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);
    }
}
