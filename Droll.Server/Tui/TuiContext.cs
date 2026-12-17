using Droll.Server.Api;
using Droll.Server.Configuration;
using Droll.Server.Inference;
using Droll.Server.Models;
using Droll.Server.Security;
using Lantern.Tui;

namespace Droll.Server.Tui;

public record TuiContext(
    TuiApp App, SettingsStore Settings, ModelLibrary Library, ModelManager Models, HuggingFaceClient Hub, DownloadManager Downloads,
    SessionStore Sessions, ApiHost Api, ServerCertificate Certificate, ServerLog Log)
{
    public GpuStatus? Gpu { get; set; }

    public Notice Notice { get; } = new("notice", Theme.Notice) { Duration = TimeSpan.FromSeconds(6) };

    public void Notify(string text) => Notice.Show(text);
    public void NotifyError(string text) => Notice.Show(text, error: true);

    public void Run(Func<Task> work) => Task.Run(async () =>
    {
        try
        {
            await work();
        }
        catch (Exception e)
        {
            NotifyError(e.Message);
        }
    });

    public Dialog Ask(string title, string question, string yes, Action action)
    {
        var dialog = new Dialog(title, Theme.Dialog) { Child = new Label { Text = question }, ButtonStyle = Theme.Button };
        dialog.AddButton("Cancel");
        dialog.AddButton(yes, action);
        App.VisualTree.Show(dialog);
        return dialog;
    }
}

public abstract class Page(TuiContext context, string title)
{
    protected TuiContext Context { get; } = context;
    public string Title { get; } = title;

    protected static BorderPanel Box(string title, TuiComponent child) => new("", child.CanFocus ? Theme.ActiveBorder : Theme.Border) { Title = title, Child = child };

    public abstract TuiComponent Root { get; }
    public virtual string Hints => "";
    public virtual void OnShown() { }
    public virtual bool OnKey(ConsoleKeyInfo key) => false;
}
