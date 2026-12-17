using Droll.Client.Configuration;
using Droll.Client.Tools;
using Droll.Client.Tui;
using Lantern.Tui;
using System.Runtime.InteropServices;

const string Usage = """
    droll [folder] [options]

    Starts the coding agent in a folder, the current one if left out.

      -c, --continue   go on with the last conversation of the folder
      -h, --help       show this
    """;

var folder = Environment.CurrentDirectory;
var resume = false;
foreach (var argument in args)
{
    if (argument is "-h" or "--help")
    {
        Console.WriteLine(Usage);
        return 0;
    }
    if (argument is "-c" or "--continue") resume = true;
    else if (argument.StartsWith('-'))
    {
        Console.Error.WriteLine($"Unknown option {argument}\n\n{Usage}");
        return 1;
    }
    else folder = argument;
}
if (!Directory.Exists(folder))
{
    Console.Error.WriteLine($"The folder {folder} does not exist.");
    return 1;
}
if (Console.IsInputRedirected || Console.IsOutputRedirected)
{
    Console.Error.WriteLine("Droll needs an interactive terminal.");
    return 1;
}

var app = new TuiApp();
var shell = new ClientShell(app, new ClientStore(ClientStore.DefaultDataDirectory), new Workspace(folder));
if (resume) shell.Chat.ResumeLast();
app.VisualTree.Root = new MinimumSizePanel("root", Theme.Root, ClientShell.MinimumWidth, ClientShell.MinimumHeight, shell);
var terminalIsClosed = false;
void Quit(PosixSignalContext signal)
{
    terminalIsClosed = signal.Signal == PosixSignal.SIGHUP;
    signal.Cancel = true;
    app.Quit();
}
using var hangUp = PosixSignalRegistration.Create(PosixSignal.SIGHUP, Quit);
using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Quit);
try
{
    await app.Run($"Droll · {shell.Workspace.Name}");
}
catch (IOException) when (terminalIsClosed)
{
}
finally
{
    await shell.Chat.StopAsync();
}
if (shell.Chat.HasConversation && !terminalIsClosed) Console.WriteLine("Continue this conversation with: droll --continue");
return 0;
