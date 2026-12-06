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
        /// <summary>Text for the icon: "3h", "45" (minutes), "82" (percentage)…; the tooltip and the menu give the exact values.</summary>
        public static string ShortTime(int? minutes)
        {
            if (minutes == null) return "…";
            var m = minutes.Value;
            if (m < 60) return m.ToString();   // minutes: plain digits, legible at 16 px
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

                    // Text drawn as a shape, scaled so the digits fill the whole height above the bar (a font size
                    // alone leaves its line spacing empty, which made the digits small). Wide texts are slightly condensed.
                    using (var brush = new SolidBrush(fg))
                        FillText(g, text, brush, w, h - barH - 1);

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
                        var d = Math.Max(3, w / 5);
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

        private static void FillText(Graphics g, string text, Brush brush, float width, float height)
        {
            using (var family = PickFamily())
            using (var digit = new GraphicsPath())
            using (var path = new GraphicsPath())
            {
                const float em = 100;
                // The height of a digit sets the vertical scale, so "…", "m" and "h" sit on the same baseline.
                digit.AddString("0", family, (int)FontStyle.Bold, em, PointF.Empty, StringFormat.GenericTypographic);
                path.AddString(text, family, (int)FontStyle.Bold, em, PointF.Empty, StringFormat.GenericTypographic);
                var reference = digit.GetBounds();
                var bounds = path.GetBounds();
                if (reference.Height <= 0 || bounds.Width <= 0) return;

                var sy = height / reference.Height;
                var sx = width / bounds.Width;
                var s = Math.Min(sx, sy);
                sx = Math.Min(sx, s * 1.15f);          // never wider than 15 % beyond the natural shape
                sy = Math.Min(sy, s * 1.35f);          // condense wide texts rather than shrink them
                var inkWidth = bounds.Width * sx;
                using (var m = new Matrix())
                {
                    m.Translate((width - inkWidth) / 2, 0);
                    m.Scale(sx, sy);
                    m.Translate(-bounds.Left, -reference.Top);
                    path.Transform(m);
                }
                g.FillPath(brush, path);
            }
        }

        /// <summary>Bahnschrift (Windows 10 1709 and later) is narrow and very legible at small sizes; Segoe UI otherwise.</summary>
        private static FontFamily PickFamily()
        {
            try
            {
                var f = new FontFamily("Bahnschrift");
                if (f.IsStyleAvailable(FontStyle.Bold)) return f;
                f.Dispose();
            }
            catch (ArgumentException) { }
            return new FontFamily("Segoe UI");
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
