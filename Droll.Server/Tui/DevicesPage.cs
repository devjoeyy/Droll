using Droll.Server.Security;

namespace Droll.Server.Tui;

public class DevicesPage : Page
{
    public DevicesPage(TuiContext context) : base(context, "Devices")
    {
        var table = new Table<Session>("sessions", Theme.Rows, () => context.Sessions.Snapshot(), s => s.Id,
            new("Device", 0, s => s.Device),
            new("Account", 30, s => s.Email, _ => "info"),
            new("Last seen", 14, s => Ago(s.LastSeenAt), _ => "hint"),
            new("Expires", 12, s => s.ExpiresAt.ToLocalTime().ToString("yyyy-MM-dd"), _ => "hint"))
        {
            Empty = "Nobody is signed in. A client signs in with GitHub the first time it connects.",
            OnKey = (key, s) =>
            {
                if (key.Key != ConsoleKey.Delete) return false;
                context.Ask("Sign out", $"{s.Device} has to sign in with GitHub again before it can use Droll.", "Sign out", () =>
                {
                    context.Sessions.Revoke(s.Id);
                    context.Notify($"{s.Device} is signed out");
                });
                return true;
            },
        };
        var connect = Box("Connect a client", new TextView(Connect, Theme.Words) { Indent = 1 });
        connect.AutoHeight = true;
        Root = new StackPanel { VisibleChildren = { Box("Signed in devices", table), connect } };
    }

    public override TuiComponent Root { get; }
    public override string Hints => "Del sign out a device";

    private static string Ago(DateTimeOffset time)
    {
        var elapsed = DateTimeOffset.UtcNow - time;
        return elapsed < TimeSpan.FromMinutes(2) ? "now" : $"{Format.Duration(elapsed)} ago";
    }

    private IEnumerable<TextLine> Connect(int width)
    {
        const int Column = 15;
        TextSpan Label(string text) => TextSpan.Decor(text.PadRight(Column), "label");
        var addresses = Context.Api.Addresses.Take(4).ToList();
        if (addresses.Count == 0) yield return new TextLine([Label("Address"), new TextSpan("The server is not running", "error")]);
        for (var i = 0; i < addresses.Count; i++) yield return new TextLine([Label(i == 0 ? "Address" : ""), new TextSpan(addresses[i], "info")]);
        yield return TextLine.Empty;
        foreach (var line in TextLayout.Wrap([new TextSpan(Context.Certificate.DisplayFingerprint, "mark")], Column + 40, [Label("Fingerprint")], [Label("")])) yield return line;
        yield return TextLine.Empty;
        const string Advice = "A client should show this fingerprint when it connects for the first time. If it is the same as here, nobody is in between.";
        foreach (var line in TextLayout.Wrap([new TextSpan(Advice, "hint")], width - 1)) yield return line;
    }
}
