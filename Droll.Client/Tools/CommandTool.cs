using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Droll.Client.Tools;

public record CommandShell(string Name, string Path, string[] Arguments)
{
    public static CommandShell Find()
    {
        if (!OperatingSystem.IsWindows()) return File.Exists("/bin/bash") ? new("bash", "/bin/bash", ["-c"]) : new("sh", "/bin/sh", ["-c"]);
        foreach (var git in Programs.OnPath("git"))
        {
            for (var folder = System.IO.Path.GetDirectoryName(git); folder != null; folder = System.IO.Path.GetDirectoryName(folder))
            {
                var bash = System.IO.Path.Combine(folder, "bin", "bash.exe");
                if (File.Exists(bash) && Directory.Exists(System.IO.Path.Combine(folder, "usr"))) return new("bash (Git for Windows)", bash, ["-c"]);
            }
        }
        string[] arguments = ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command"];
        var pwsh = Programs.OnPath("pwsh").FirstOrDefault();
        if (pwsh != null) return new("PowerShell 7", pwsh, arguments);
        return new("Windows PowerShell 5.1, which has no &&", System.IO.Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"), arguments);
    }
}

public partial class CommandTool(Workspace workspace, ToolLimits limits, CommandShell shell) : Tool
{
    private const int DefaultSeconds = 120;
    private static readonly TimeSpan DrainTime = TimeSpan.FromSeconds(2);

    public override string Name => "run_command";
    public override string Description => $"Runs a command in the project folder with {shell.Name} and returns its output. It gets no input, and everything it started ends together with it.";
    public override ToolKind Kind => ToolKind.Execute;
    public override JsonObject Parameters { get; } = Schema("command",
        ("command", "string", "Command to run"),
        ("timeout_seconds", "integer", $"When to stop it, {DefaultSeconds} if left out"));

    public override (string, string) Describe(ToolArguments a) => ("Run", a.Text("command") ?? "");

    public override Task<ToolPlan> PlanAsync(ToolArguments a, CancellationToken token)
    {
        var command = a.Required("command");
        if (string.IsNullOrWhiteSpace(command) || command.Contains('\0')) throw new ToolException("The command is empty.");
        var timeout = TimeSpan.FromSeconds(a.Number("timeout_seconds", DefaultSeconds, 1, 1800));
        return Task.FromResult(new ToolPlan((output, cancel) => RunAsync(command, timeout, output, cancel)));
    }

    [GeneratedRegex(@"\x1B(\[[0-?]*[ -/]*[@-~]|\][^\x07\x1B]*(\x07|\x1B\\)|[@-Z\\-_])")]
    private static partial Regex Escapes { get; }

    private async Task<ToolResult> RunAsync(string command, TimeSpan timeout, Action<string> onOutput, CancellationToken token)
    {
        var start = new ProcessStartInfo(shell.Path)
        {
            WorkingDirectory = workspace.Root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        foreach (var argument in shell.Arguments) start.ArgumentList.Add(argument);
        start.ArgumentList.Add(shell.Name.Contains("PowerShell") ? "[Console]::OutputEncoding = [Text.Encoding]::UTF8; " + command : command);
        foreach (var (name, value) in new[] { ("PAGER", "cat"), ("GIT_PAGER", "cat"), ("GIT_TERMINAL_PROMPT", "0"), ("NO_COLOR", "1"), ("TERM", "dumb"), ("DOTNET_CLI_UI_LANGUAGE", "en"), ("DOTNET_NOLOGO", "1"), ("MSBUILDDISABLENODEREUSE", "1"), ("PYTHONIOENCODING", "utf-8") })
            start.Environment[name] = value;

        var output = new OutputBuffer(limits.MaxChars);
        using var job = ProcessJob.Create();
        using var process = new Process { StartInfo = start };
        try
        {
            job.Start(process);
        }
        catch (Win32Exception e)
        {
            throw new ToolException($"{shell.Name} could not be started: {e.Message}");
        }
        process.StandardInput.Close();
        var reading = Task.WhenAll(PumpAsync(process.StandardOutput), PumpAsync(process.StandardError));

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(timeout);
        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            timedOut = !token.IsCancellationRequested;
        }
        finally
        {
            job.Kill(process);
        }
        await Task.WhenAny(reading, Task.Delay(DrainTime, CancellationToken.None));
        token.ThrowIfCancellationRequested();

        var text = output.ToString().Trim('\n');
        if (timedOut) return new ToolResult($"{text}\n(stopped after {timeout.TotalSeconds:0} seconds)".Trim('\n'), $"stopped after {Format.Duration(timeout)}", true);
        if (process.ExitCode != 0) return new ToolResult($"{text}\n(exit code {process.ExitCode})".Trim('\n'), $"exit code {process.ExitCode}", true);
        return new ToolResult(text.Length > 0 ? text : "(no output, exit code 0)", "done");

        async Task PumpAsync(StreamReader reader)
        {
            var buffer = new char[4096];
            try
            {
                while (true)
                {
                    var read = await reader.ReadAsync(buffer, CancellationToken.None);
                    if (read == 0) break;
                    var part = Escapes.Replace(new string(buffer, 0, read), "").Replace("\r\n", "\n");
                    output.Add(part);
                    onOutput(part);
                }
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
            {
            }
        }
    }

    internal class OutputBuffer(int limit)
    {
        private readonly StringBuilder _head = new();
        private readonly StringBuilder _tail = new();
        private long _dropped;

        public void Add(string text)
        {
            lock (_head)
            {
                var room = Math.Min(text.Length, limit / 3 - _head.Length);
                if (room > 0) _head.Append(text, 0, room);
                _tail.Append(text, Math.Max(0, room), text.Length - Math.Max(0, room));
                var extra = _tail.Length - limit * 2 / 3;
                if (extra <= 0) return;
                _tail.Remove(0, extra);
                _dropped += extra;
            }
        }

        public override string ToString()
        {
            lock (_head) return _dropped == 0 ? $"{_head}{_tail}" : $"{_head}\n... ({_dropped} characters left out) ...\n{_tail}";
        }
    }
}
