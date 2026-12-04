using System;
using System.Drawing;
using System.Globalization;

namespace SymphonyLight.App
{
    public static class ColorUtil
    {
        public static (int hue, int sat) RgbToHsvScaled(int r, int g, int b)
        {
            float rf = r / 255f, gf = g / 255f, bf = b / 255f;
            float max = Math.Max(rf, Math.Max(gf, bf));
            float min = Math.Min(rf, Math.Min(gf, bf));
            float delta = max - min;

            float h = 0, s = 0;
            if (delta > 0)
            {
                if (max == rf) h = 60f * (((gf - bf) / delta) % 6);
                else if (max == gf) h = 60f * (((bf - rf) / delta) + 2);
                else h = 60f * (((rf - gf) / delta) + 4);
                if (h < 0) h += 360f;
                s = max == 0 ? 0 : delta / max;
            }
            return ((int)Math.Round(h), (int)Math.Round(s * 1000f));
        }

        public static (int r, int g, int b) HsvToRgb(int hue, int sat, int val = 1000)
        {
            float h = hue / 60f;
            float s = sat / 1000f;
            float v = val / 1000f;

            int hi = (int)Math.Floor(h) % 6;
            float f = h - (float)Math.Floor(h);
            float p = v * (1 - s);
            float q = v * (1 - f * s);
            float t = v * (1 - (1 - f) * s);

            float r, g, b;
            switch (hi)
            {
                case 0: r = v; g = t; b = p; break;
                case 1: r = q; g = v; b = p; break;
                case 2: r = p; g = v; b = t; break;
                case 3: r = p; g = q; b = v; break;
                case 4: r = t; g = p; b = v; break;
                default: r = v; g = p; b = q; break;
            }

            return ((int)(r * 255), (int)(g * 255), (int)(b * 255));
        }

        /// <summary>Parses <c>#RRGGBB</c>, <c>RRGGBB</c> or <c>#RGB</c>.</summary>
        public static bool TryParseHex(string? text, out int r, out int g, out int b)
        {
            r = g = b = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string hex = text.Trim();
            if (hex.StartsWith("#", StringComparison.Ordinal)) hex = hex[1..];
            if (hex.Length == 3)
                hex = $"{hex[0]}{hex[0]}{hex[1]}{hex[1]}{hex[2]}{hex[2]}";
            if (hex.Length != 6) return false;
            if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int value))
                return false;

            r = (value >> 16) & 0xFF;
            g = (value >> 8) & 0xFF;
            b = value & 0xFF;
            return true;
        }

        public static string ToHex(int r, int g, int b) =>
            $"#{r:X2}{g:X2}{b:X2}";

        /// <summary>
        /// Resolves the exact colour saved in the state file. The hex string is
        /// authoritative (it is what the UI shows), then the saved RGB channels,
        /// then HSV for state files written before v2.
        /// </summary>
        public static (int r, int g, int b) ResolveSavedRgb(
            string? hex, int r, int g, int b, int hue, int sat)
        {
            if (TryParseHex(hex, out int hr, out int hg, out int hb))
                return (hr, hg, hb);

            if (r != 0 || g != 0 || b != 0)
                return (Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));

            return HsvToRgb(Math.Clamp(hue, 0, 359), Math.Clamp(sat, 0, 1000));
        }

        public static Color FromHex(string hex) =>
            TryParseHex(hex, out int r, out int g, out int b)
                ? Color.FromArgb(r, g, b)
                : Color.White;
    }
}