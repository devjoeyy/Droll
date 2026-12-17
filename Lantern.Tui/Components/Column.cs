namespace Lantern.Tui.Components;

public record Column<T>(string Header, int Width, Func<T, string> Text, Func<T, string>? Specifier = null, bool Right = false)
{
    public const int Rest = 0;
    public const int Fit = -1;
}
