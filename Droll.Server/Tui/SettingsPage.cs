using Droll.Server.Configuration;

namespace Droll.Server.Tui;

public class SettingsPage : Page
{
    public SettingsPage(TuiContext context) : base(context, "Settings")
    {
        ServerSettings Get() => context.Settings.Current;
        void Set(Func<ServerSettings, ServerSettings> change) => context.Settings.Update(change);
        void Restart(Func<ServerSettings, ServerSettings> change)
        {
            Set(change);
            context.Run(context.Api.RestartAsync);
        }

        FormField[] connection =
        [
            FormField.Number("Port", "The HTTPS port clients connect to. The server restarts right away.",
                () => Get().Port, v => Restart(s => s with { Port = (int)v }), 1, 65535, 1) with { Step = null },
            FormField.Toggle("Reachable from", "The whole network lets other computers connect. Windows may ask to let Droll through its firewall.",
                () => Get().AllowRemoteConnections, v => Restart(s => s with { AllowRemoteConnections = v }), "the whole network", "this computer only"),
        ];
        FormField[] gitHub =
        [
            FormField.Text("Client ID", "From github.com/settings/developers: a new OAuth app with the callback URL http://127.0.0.1/",
                () => Get().GitHubClientId, v => Set(s => s with { GitHubClientId = v })),
            FormField.Text("Client secret", "Generate one on the page of the OAuth app, GitHub shows it only once. It stays on this computer.",
                () => Get().GitHubClientSecret, v => Set(s => s with { GitHubClientSecret = v }), secret: true),
            FormField.Text("Allowed emails", "GitHub accounts with one of these verified emails can sign in. Separate them with commas. Taking one off the list signs it out.",
                () => string.Join(", ", Get().AllowedEmails), v => Set(s => s with { AllowedEmails = ParseEmails(v) }), empty: "nobody"),
            FormField.Number("Stay signed in", "After this time a device has to sign in again.",
                () => Get().SessionDays, v => Set(s => s with { SessionDays = (int)v }), 1, 365, 1, v => $"{v:0} days"),
        ];
        FormField[] models =
        [
            FormField.Text("Models folder", "Where models are stored. Files that are already somewhere else have to be moved by hand.", () => context.Settings.ModelsDirectory, v =>
            {
                if (v.Length > 0 && !Path.IsPathFullyQualified(v)) throw new FieldException("The folder must be a full path");
                Set(s => s with { ModelsDirectory = v });
                context.Run(() => Task.Run(context.Library.Refresh));
            }),
            FormField.Number("Models in memory", "How many models can be loaded at once. When another one is needed, the least recently used makes room.",
                () => Get().MaxLoadedModels, v => Set(s => s with { MaxLoadedModels = (int)v }), 1, 8, 1),
            FormField.Number("Unload after", "Gives the memory back when a model was not used for this long. 0 keeps it loaded.",
                () => Get().IdleUnloadMinutes, v => Set(s => s with { IdleUnloadMinutes = (int)v }), 0, 1440, 5, v => v == 0 ? "never" : $"{v:0} minutes"),
            FormField.Toggle("Use the GPU", "Takes effect the next time Droll starts.", () => Get().UseGpu, v => Set(s => s with { UseGpu = v })),
            FormField.Text("Hugging Face token", "Only needed for models that ask you to accept their terms first.",
                () => Get().HuggingFaceToken, v => Set(s => s with { HuggingFaceToken = v }), secret: true),
        ];
        FormField[] looks = [FormField.Toggle("Snow", "It only snows in December.", () => Get().Snow, v => Set(s => s with { Snow = v }))];

        Root = new ScrollPanel("settings")
        {
            MouseOnly = true,
            ShowScrollBar = false,
            VisibleChildren =
            {
                Box("Connection", new Form("connection", Theme.Rows, () => connection, context.NotifyError)),
                Box("GitHub sign in", new Form("github", Theme.Rows, () => gitHub, context.NotifyError)),
                Box("Models", new Form("model-settings", Theme.Rows, () => models, context.NotifyError)),
                Box("Looks", new Form("looks", Theme.Rows, () => looks, context.NotifyError)),
            },
        };
    }

    public override TuiComponent Root { get; }
    public override string Hints => "↑↓ choose · Enter edit · ◂ ▸ change · Esc cancel · Tab next box";

    private static string[] ParseEmails(string text)
    {
        var emails = text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var wrong = emails.FirstOrDefault(e => !System.Net.Mail.MailAddress.TryCreate(e, out _));
        if (wrong != null) throw new FieldException($"'{wrong}' is not an email address");
        return emails;
    }
}
