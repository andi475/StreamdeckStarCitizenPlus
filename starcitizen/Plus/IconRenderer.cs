using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using BarRaider.SdTools;

namespace starcitizen.Plus
{
    /// <summary>
    /// Renders the bundled white SCK3 icons in any colour.
    /// The icon library is white-on-transparent, so tinting = multiply RGB by the colour.
    /// </summary>
    public static class IconRenderer
    {
        public const string DefaultColor = "#ffffff";

        /// <summary>Icons renamed in 2.0.10 (KVT's names didn't match the pictures), so older buttons keep their image.</summary>
        private static readonly System.Collections.Generic.Dictionary<string, string> Renamed = BuildRenamed();

        private static System.Collections.Generic.Dictionary<string, string> BuildRenamed()
        {
            const string cap = "Flight-Power-Capacitor-Assignment-";
            var d = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var pairs = new[,]
            {
                { "01-weapon_combined_increase_max", "weapons_increase" }, { "02-engine_decrease", "engines_increase" },
                { "03-shield_combined_increase_max", "shields_increase" }, { "04-shield_decrease", "weapons_decrease" },
                { "05-reset", "engines_decrease" }, { "06-weapon_decrease", "shields_decrease" },
                { "07-info", "weapons" }, { "08-engine_combined_increase_max", "engines" }, { "09-empty", "shields" },
            };
            for (var i = 0; i < pairs.GetLength(0); i++)
            {
                d[cap + pairs[i, 0] + ".png"] = cap + pairs[i, 1] + ".png";
                d[cap + pairs[i, 0] + "_1.png"] = cap + pairs[i, 1] + "_1.png";
            }
            return d;
        }

        private static readonly ConcurrentDictionary<string, string> Cache = new ConcurrentDictionary<string, string>();

        public static string IconDir => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Icons");

        /// <summary>Returns a data:image/png;base64 string, or null if the icon doesn't exist.</summary>
        public static string Render(string icon, string color)
        {
            if (string.IsNullOrWhiteSpace(icon)) return null;

            icon = Path.GetFileName(icon); // never leave the icon folder
            if (Renamed.TryGetValue(icon, out var newName)) icon = newName;
            var file = Path.Combine(IconDir, icon);
            if (!File.Exists(file)) return null;

            var rgb = ParseColor(color);
            var key = icon + "|" + rgb.ToArgb();

            return Cache.GetOrAdd(key, _ =>
            {
                try
                {
                    using (var src = (Bitmap)Image.FromFile(file))
                    using (var dst = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
                    {
                        using (var g = Graphics.FromImage(dst))
                        using (var attrs = new ImageAttributes())
                        {
                            g.Clear(Color.Black); // Stream Deck keys are black; keep it opaque
                            var m = new ColorMatrix(new[]
                            {
                                new[] { rgb.R / 255f, 0, 0, 0, 0 },
                                new[] { 0, rgb.G / 255f, 0, 0, 0 },
                                new[] { 0, 0, rgb.B / 255f, 0, 0 },
                                new float[] { 0, 0, 0, 1, 0 },
                                new float[] { 0, 0, 0, 0, 1 },
                            });
                            attrs.SetColorMatrix(m);
                            g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height),
                                0, 0, src.Width, src.Height, GraphicsUnit.Pixel, attrs);
                        }

                        using (var ms = new MemoryStream())
                        {
                            dst.Save(ms, ImageFormat.Png);
                            return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.Instance.LogMessage(TracingLevel.ERROR, $"IconRenderer {icon}: {ex}");
                    return null;
                }
            });
        }

        public static Color ParseColor(string color)
        {
            if (!string.IsNullOrWhiteSpace(color))
            {
                var c = color.Trim().TrimStart('#');
                if (c.Length == 6 && int.TryParse(c, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
                {
                    return Color.FromArgb((v >> 16) & 0xff, (v >> 8) & 0xff, v & 0xff);
                }
            }
            return ParseColor(DefaultColor);
        }
    }
}
