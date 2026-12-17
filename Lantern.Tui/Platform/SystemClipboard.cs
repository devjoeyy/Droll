using System.ComponentModel;
using System.Diagnostics;

namespace Lantern.Tui.Platform;

internal class SystemClipboard : IClipboard
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);
    private static bool Remote => Has("SSH_CONNECTION");
    private static bool Has(string variable) => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(variable));

    public void SetText(string text)
    {
        if (!Remote && (OperatingSystem.IsWindows() ? WindowsClipboard.TrySet(text) : CopyCommands.Any(c => TryRun(c, text, out _)))) return;
        Console.Out.Write(Ansi.CopyToClipboard(text));
        Console.Out.Flush();
    }

    public string? GetText()
    {
        if (Remote) return null;
        if (OperatingSystem.IsWindows()) return WindowsClipboard.Get();
        foreach (var command in PasteCommands) if (TryRun(command, null, out var text)) return text;
        return null;
    }

    private static IEnumerable<string> CopyCommands =>
        OperatingSystem.IsMacOS() ? ["pbcopy"] : [.. Has("WAYLAND_DISPLAY") ? ["wl-copy"] : Array.Empty<string>(), .. Has("DISPLAY") ? ["xclip -selection clipboard", "xsel -b -i"] : Array.Empty<string>()];
    private static IEnumerable<string> PasteCommands =>
        OperatingSystem.IsMacOS() ? ["pbpaste"] : [.. Has("WAYLAND_DISPLAY") ? ["wl-paste --no-newline"] : Array.Empty<string>(), .. Has("DISPLAY") ? ["xclip -selection clipboard -o", "xsel -b -o"] : Array.Empty<string>()];

    private static bool TryRun(string command, string? input, out string output)
    {
        output = "";
        var parts = command.Split(' ', 2);
        try
        {
            using var process = Process.Start(new ProcessStartInfo(parts[0], parts.Length > 1 ? parts[1] : "") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
            if (input != null) process.StandardInput.Write(input);
            process.StandardInput.Close();
            var reading = input == null ? process.StandardOutput.ReadToEndAsync() : Task.FromResult("");
            if (!reading.Wait(Patience) || !process.WaitForExit(Patience))
            {
                process.Kill();
                return false;
            }
            output = reading.Result;
            return process.ExitCode == 0;
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or AggregateException)
        {
            return false;
        }
    }
}
