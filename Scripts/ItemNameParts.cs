using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace Goose2Client
{
    public readonly record struct NameSegment(string Text, Color? Color);

    public static class ItemNameParts
    {
        public static Color? ParseColor(string? rrggbb)
        {
            if (rrggbb is not { Length: 6 })
                return null;

            for (int i = 0; i < 6; i++)
                if (!Uri.IsHexDigit(rrggbb[i]))
                    return null;

            int r = int.Parse(rrggbb.AsSpan(0, 2), NumberStyles.HexNumber);
            int g = int.Parse(rrggbb.AsSpan(2, 2), NumberStyles.HexNumber);
            int b = int.Parse(rrggbb.AsSpan(4, 2), NumberStyles.HexNumber);
            return new Color(r / 255f, g / 255f, b / 255f);
        }

        // The server sends an empty glow only when both name colours are empty, so an empty
        // glow and a missing one (older server) both land on the same fallback.
        public static Color? Glow(Color? sent, Color? title, Color? surname)
        {
            return sent ?? title ?? surname;
        }

        public static string FullName(string? title, string? name, string? surname, int enchantLevel)
        {
            var parts = new List<string>(4);
            AddPart(parts, title);
            AddPart(parts, name);
            AddPart(parts, surname);
            if (enchantLevel > 0)
                parts.Add("+" + enchantLevel);
            return string.Join(" ", parts);
        }

        public static IReadOnlyList<NameSegment> Segments(ItemStats stats)
        {
            var segments = new List<NameSegment>(4);
            AddSegment(segments, stats.Title, stats.TitleColor);
            AddSegment(segments, stats.Name, null);
            AddSegment(segments, stats.Surname, stats.SurnameColor);
            if (stats.EnchantLevel > 0)
                segments.Add(new NameSegment("+" + stats.EnchantLevel, null));
            return segments;
        }

        private static void AddPart(List<string> parts, string? text)
        {
            if (!string.IsNullOrEmpty(text))
                parts.Add(text);
        }

        private static void AddSegment(List<NameSegment> segments, string? text, Color? color)
        {
            if (!string.IsNullOrEmpty(text))
                segments.Add(new NameSegment(text, color));
        }
    }
}
