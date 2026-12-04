using System;
using System.Collections.Generic;
using System.Drawing;

namespace SymphonyLight.App
{
    /// <summary>How the microphone/music reactive effect chooses colours.</summary>
    public enum ReactiveColourSource
    {
        Rainbow = 0,
        CurrentColour = 1,
        Theme = 2
    }

    /// <summary>One selectable palette (built-in or saved by the user).</summary>
    public sealed class ThemeChoice
    {
        public ThemeChoice(string name, List<Color> colors, bool isCustom)
        {
            Name = name;
            Colors = colors;
            IsCustom = isCustom;
        }

        public string Name { get; }
        public List<Color> Colors { get; }
        public bool IsCustom { get; }

        public string Display => IsCustom ? "★ " + Name : Name;

        public override string ToString() => Display;
    }

    public static class ThemeLibrary
    {
        /// <summary>Palettes shipped with the app.</summary>
        public static readonly (string Name, string[] Hex)[] BuiltIn =
        {
            ("Sunset",      new[] { "#FF3B30", "#FF9500", "#FFD60A" }),
            ("Ocean",       new[] { "#0A84FF", "#64D2FF", "#30D158" }),
            ("Forest",      new[] { "#14532D", "#22C55E", "#A3E635" }),
            ("Fire & Ice",  new[] { "#FF2D55", "#FFFFFF", "#0A84FF" }),
            ("Candy",       new[] { "#FF2D95", "#AF52DE", "#64D2FF" }),
            ("Mono",        new[] { "#FFFFFF", "#555566" })
        };

        /// <summary>Custom palettes first, then the built-ins.</summary>
        public static List<ThemeChoice> All()
        {
            var list = new List<ThemeChoice>();

            foreach (var theme in StateService.Current.CustomThemes)
            {
                var colors = ParseColors(theme.Colors);
                if (colors.Count >= 2)
                    list.Add(new ThemeChoice(theme.Name, colors, isCustom: true));
            }

            foreach (var (name, hexes) in BuiltIn)
                list.Add(new ThemeChoice(name, ParseColors(hexes), isCustom: false));

            return list;
        }

        public static ThemeChoice? Find(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;

            foreach (var theme in All())
            {
                if (string.Equals(theme.Name, name, StringComparison.OrdinalIgnoreCase))
                    return theme;
            }

            return null;
        }

        public static List<Color> ParseColors(IEnumerable<string>? hexes)
        {
            var colors = new List<Color>();
            if (hexes == null) return colors;

            foreach (string? hex in hexes)
            {
                if (ColorUtil.TryParseHex(hex, out int r, out int g, out int b))
                    colors.Add(Color.FromArgb(r, g, b));
            }

            return colors;
        }

        /// <summary>Returns <paramref name="baseName"/>, or a numbered variant if taken.</summary>
        public static string UniqueName(string baseName)
        {
            string name = string.IsNullOrWhiteSpace(baseName) ? "My theme" : baseName.Trim();

            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var theme in All())
                taken.Add(theme.Name);

            if (!taken.Contains(name)) return name;

            for (int i = 2; ; i++)
            {
                string candidate = $"{name} {i}";
                if (!taken.Contains(candidate)) return candidate;
            }
        }
    }

    /// <summary>Pure palette → protocol HSV mapping, kept separate so it can be unit tested.</summary>
    public static class ThemePalette
    {
        /// <summary>
        /// Interpolates through the palette as loudness rises. Saturation also
        /// rises with the level so quiet passages fade toward white and loud
        /// passages reach the full colour (the BLE HSV frame has no value byte).
        /// </summary>
        public static (int hue, int sat) ColourAt(IReadOnlyList<Color> palette, float level)
        {
            level = Math.Clamp(level, 0f, 1f);

            if (palette.Count == 0)
                return (0, 0);

            if (palette.Count == 1)
            {
                var (hue, _) = ColorUtil.RgbToHsvScaled(palette[0].R, palette[0].G, palette[0].B);
                return (hue, 400 + (int)Math.Round(600 * level));
            }

            float position = level * (palette.Count - 1);
            int left = (int)MathF.Floor(position);
            if (left >= palette.Count - 1)
            {
                left = palette.Count - 2;
                position = palette.Count - 1;
            }

            int right = left + 1;
            float t = position - left;

            int r = Lerp(palette[left].R, palette[right].R, t);
            int g = Lerp(palette[left].G, palette[right].G, t);
            int b = Lerp(palette[left].B, palette[right].B, t);

            var (hueOut, _) = ColorUtil.RgbToHsvScaled(r, g, b);
            return (hueOut, 400 + (int)Math.Round(600 * level));
        }

        private static int Lerp(int a, int b, float t) =>
            (int)Math.Round(a + (b - a) * t);
    }
}
