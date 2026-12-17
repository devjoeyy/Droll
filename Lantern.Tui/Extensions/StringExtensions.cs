namespace Lantern.Tui.Extensions;

public static class StringExtensions
{
    public static (string head, string tail) SplitOnLast(this string value, char separator)
    {
        if (string.IsNullOrEmpty(value)) return (value ?? string.Empty, string.Empty);

        int index = value.LastIndexOf(separator);

        if (index < 0) return (value, string.Empty);

        return (value[..index], value[(index + 1)..]);
    }

    public static (string head, string tail) SplitOnFirst(this string value, char separator)
    {
        if (string.IsNullOrEmpty(value))
            return (value ?? string.Empty, string.Empty);

        int index = value.IndexOf(separator);

        if (index < 0)
            return (value, string.Empty);

        return (value[..index], value[(index + 1)..]);
    }
}
