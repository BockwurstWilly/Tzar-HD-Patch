using System.Collections.Generic;
using System.Drawing;

namespace TzarHD
{
    /// <summary>Cached fonts and text colours for the blade UI (launcher and setup).</summary>
    static class Theme
    {
        // text colours on the parchment blades (same values as BladeCanvas)
        public static readonly Color Ink = BladeCanvas.Ink;
        public static readonly Color InkSoft = BladeCanvas.InkSoft;
        public static readonly Color InkFaint = BladeCanvas.InkFaint;
        public static readonly Color Rule = BladeCanvas.Rule;
        public static readonly Color Warn = BladeCanvas.Wine;
        public static readonly Color Dot = Color.FromArgb(220, 0x5e, 0x8a, 0x2e);
        public static readonly Color DotBad = Color.FromArgb(230, 0xb3, 0x22, 0x1b);
        static readonly Dictionary<string, Font> fontCache = new Dictionary<string, Font>();

        static Font Cached(string family, float size, FontStyle style)
        {
            var key = family + "|" + size.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + (int)style;
            lock (fontCache)
            {
                Font f;
                if (!fontCache.TryGetValue(key, out f))
                {
                    f = new Font(family, size, style, GraphicsUnit.Point);
                    fontCache[key] = f;
                }
                return f;
            }
        }

        /// <summary>UI text (Segoe UI).</summary>
        public static Font Display(float size, FontStyle style = FontStyle.Regular)
        {
            return Cached("Segoe UI", size, style);
        }

        /// <summary>Serif for the game logo (Palatino Linotype ships with Windows; falls back to Georgia).</summary>
        public static Font Serif(float size, FontStyle style = FontStyle.Regular)
        {
            var f = Cached("Palatino Linotype", size, style);
            return f.Name == "Palatino Linotype" ? f : Cached("Georgia", size, style);
        }

        public static Font Mono(float size)
        {
            return Cached("Consolas", size, FontStyle.Regular);
        }
    }
}
