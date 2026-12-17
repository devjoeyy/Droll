namespace Lantern.Tui;

public interface IClipboard
{
    void SetText(string text);
    string? GetText();
}
