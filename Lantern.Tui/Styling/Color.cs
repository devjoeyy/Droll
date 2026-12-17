using System.Globalization;

namespace Lantern.Tui.Styling;

public struct Color : IEquatable<Color>
{
    public byte R;
    public byte G;
    public byte B;
    public static Color FromRGB(byte r, byte g, byte b) => new() { R = r, G = g, B = b };
    public static Color From(uint c)
    {
        return new Color
        {
            R = (byte)((c >> 16) & 0xFF),
            G = (byte)((c >> 8) & 0xFF),
            B = (byte)(c & 0xFF)
        };
    }

    public static Color Mix(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return FromRGB(Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
    }

    public override readonly string ToString() => $"#{R:x2}{G:x2}{B:x2}";

    public static bool operator ==(Color left, Color right) => left.Equals(right);
    public static bool operator !=(Color left, Color right) => !left.Equals(right);

    public readonly bool Equals(Color other) => R == other.R && G == other.G && B == other.B;
    public override readonly bool Equals(object? obj) => obj is Color other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(R, G, B);

    private static readonly Dictionary<string, uint> NamedColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = 0x000000,
        ["white"] = 0xFFFFFF,
        ["gray"] = 0x808080,
        ["red"] = 0xFF0000,
        ["green"] = 0x00FF00,
        ["blue"] = 0x0000FF,
        ["yellow"] = 0xFFFF00,
        ["cyan"] = 0x00FFFF,
        ["magenta"] = 0xFF00FF,
    };

    public static Color Parse(string s) => TryParse(s, out var color) ? color : throw new FormatException($"'{s}' is not a color. Use a name or #RRGGBB.");

    public static bool TryParse(string s, out Color result)
    {
        result = From(0);
        if (NamedColors.TryGetValue(s, out var named))
        {
            result = From(named);
            return true;
        }
        if (s.Length == 7 && s[0] == '#' && uint.TryParse(s.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex))
        {
            result = From(hex);
            return true;
        }
        return false;
    }
}
