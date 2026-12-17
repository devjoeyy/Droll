using System.Text.RegularExpressions;

namespace Droll.Client.Connection;

public static partial class ServerAddress
{
    public const int DefaultPort = 5443;

    [GeneratedRegex(@"^(?:https://)?(?<host>\[[0-9a-f:.]+\]|[^\s/:\[\]@?#\\]+)(?::(?<port>\d{1,5}))?/?$", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern { get; }

    public static bool TryParse(string text, out Uri address, out string error)
    {
        address = null!;
        text = text.Trim();
        error = text.Length == 0 ? "Type the address of the server."
            : text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "Droll only speaks HTTPS."
            : "That is not an address. Try localhost, or a name and port like desktop:5443.";
        var match = Pattern.Match(text);
        if (!match.Success) return false;
        var port = match.Groups["port"].Success ? int.Parse(match.Groups["port"].Value) : DefaultPort;
        if (port is < 1 or > 65535 || !Uri.TryCreate($"https://{match.Groups["host"].Value}:{port}/", UriKind.Absolute, out var uri)) return false;
        address = uri;
        error = "";
        return true;
    }
}
