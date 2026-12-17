using Droll.Client.Tools;
using System.Text;

namespace Droll.Tests.Client;

public sealed class ToolTests : IDisposable
{
    private readonly string _parent = Path.Combine(Path.GetTempPath(), "droll-tests", Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly Workspace _workspace;
    private readonly FileHistory _history = new();
    private readonly ToolLimits _limits = new();

    public ToolTests()
    {
        _root = Path.Combine(_parent, "project");
        Directory.CreateDirectory(_root);
        _workspace = new Workspace(_root);
    }

    public void Dispose() => Directory.Delete(_parent, true);

    private void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(_root, path))!);
        File.WriteAllText(Path.Combine(_root, path), text);
    }

    private string Read(string path) => File.ReadAllText(Path.Combine(_root, path));

    private static async Task<ToolResult> RunAsync(Tool tool, object arguments, CancellationToken token = default)
    {
        var plan = await tool.PlanAsync(ToolArguments.Parse(System.Text.Json.JsonSerializer.Serialize(arguments)), token);
        return await plan.Run(_ => { }, token);
    }

    [Theory]
    [InlineData("../secret.txt")]
    [InlineData("a/../../secret.txt")]
    [InlineData("/etc/passwd")]
    [InlineData("/c/Windows/win.ini")]
    [InlineData("../project-other/file")]
    public void Paths_cannot_leave_the_project(string path) => Assert.Throws<ToolException>(() => _workspace.Resolve(path));

    [WindowsTheory]
    [InlineData("C:/Windows/win.ini")]
    [InlineData(@"\\server\share\file")]
    public void Windows_paths_cannot_leave_the_project(string path) => Assert.Throws<ToolException>(() => _workspace.Resolve(path));

    [Fact]
    public void Links_cannot_leave_the_project()
    {
        var outside = Directory.CreateDirectory(Path.Combine(_parent, "outside")).FullName;
        if (OperatingSystem.IsWindows()) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd", ["/c", "mklink", "/J", Path.Combine(_root, "link"), outside]) { CreateNoWindow = true, RedirectStandardOutput = true })!.WaitForExit();
        else Directory.CreateSymbolicLink(Path.Combine(_root, "link"), outside);
        Assert.True(Directory.Exists(Path.Combine(_root, "link")));
        Assert.Throws<ToolException>(() => _workspace.Resolve("link/new.txt"));
        Assert.Throws<ToolException>(() => _workspace.Resolve("link"));
        if (OperatingSystem.IsWindows()) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd", ["/c", "rmdir", Path.Combine(_root, "link")]) { CreateNoWindow = true })!.WaitForExit();
    }

    [Theory]
    [InlineData(".git/hooks/pre-commit")]
    [InlineData(".GIT/config")]
    [InlineData("sub/.git/config")]
    [InlineData("git~1/config")]
    public void Git_cannot_be_changed(string path) => Assert.Throws<ToolException>(() => _workspace.Resolve(path, forWriting: true));

    [WindowsTheory]
    [InlineData(".git./config")]
    [InlineData(".git::$INDEX_ALLOCATION/config")]
    public void Git_cannot_be_changed_with_other_names_for_it(string path) => Assert.Throws<ToolException>(() => _workspace.Resolve(path, forWriting: true));

    [Fact]
    public async Task Edits_keep_line_breaks_and_encoding()
    {
        var path = Path.Combine(_root, "a.txt");
        File.WriteAllBytes(path, [.. Encoding.UTF8.Preamble, .. "one\r\ntwö\r\nthree\r\n"u8]);
        var result = await RunAsync(new EditFileTool(_workspace, _history), new { path = "a.txt", old_text = "twö\nthree", new_text = "2\n3\n4" });
        Assert.False(result.Failed);
        Assert.Equal([.. Encoding.UTF8.Preamble, .. "one\r\n2\r\n3\r\n4\r\n"u8], File.ReadAllBytes(path));
    }

    [Fact]
    public async Task Old_code_pages_survive()
    {
        var path = Path.Combine(_root, "old.txt");
        File.WriteAllBytes(path, [0x61, 0xE4, 0x0A, 0x62, 0x0A]);
        await RunAsync(new EditFileTool(_workspace, _history), new { path = "old.txt", old_text = "b", new_text = "c" });
        Assert.Equal([0x61, 0xE4, 0x0A, 0x63, 0x0A], File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData("a\nb\nc\n", "b", "x", "a\nx\nc\n")]
    [InlineData("a  \nb\n", "a\nb", "x\ny", "x\ny\n")]
    [InlineData("a\nb\n", "1|a\n2|b", "1|a\n2|z", "a\nz\n")]
    [InlineData("a\nb\n", "b\n", "", "a\n")]
    public void Edits_find_the_place(string text, string from, string to, string expected) => Assert.Equal(expected, EditFileTool.Replace(text, from, to, false));

    [Fact]
    public void Edits_that_are_not_clear_say_why()
    {
        Assert.Contains("2 times", Assert.Throws<ToolException>(() => EditFileTool.Replace("a\na\n", "a", "b", false)).Message);
        Assert.Equal("b\nb\n", EditFileTool.Replace("a\na\n", "a", "b", true));
        Assert.Contains("    return 1;", Assert.Throws<ToolException>(() => EditFileTool.Replace("{\n    return 1;\n}", "return 1; ", "return 2;", false)).Message);
        Assert.Contains("not found", Assert.Throws<ToolException>(() => EditFileTool.Replace("a\n", "zzz", "b", false)).Message);
    }

    [LinuxFact]
    public async Task Files_whose_names_differ_only_in_case_are_different_files()
    {
        Write("notes.txt", "small");
        Write("Notes.txt", "large");
        _history.BeginRequest();
        await RunAsync(new WriteFileTool(_workspace, _history), new { path = "notes.txt", content = "1" });
        await RunAsync(new WriteFileTool(_workspace, _history), new { path = "Notes.txt", content = "2" });
        Assert.Equal(2, _history.Undo().Restored.Count);
        Assert.Equal(("small", "large"), (Read("notes.txt"), Read("Notes.txt")));
    }

    [LinuxFact]
    public void File_names_can_contain_a_backslash()
    {
        Write(@"one\two.txt", "");
        Assert.Equal(@"one\two.txt", _workspace.Relative(_workspace.Resolve(@"one\two.txt")));
    }

    [Fact]
    public async Task Undo_goes_back_to_before_the_request()
    {
        Write("a.txt", "one\n");
        _history.BeginRequest();
        var edit = new EditFileTool(_workspace, _history);
        await RunAsync(edit, new { path = "a.txt", old_text = "one", new_text = "two" });
        await RunAsync(edit, new { path = "a.txt", old_text = "two", new_text = "three" });
        await RunAsync(new WriteFileTool(_workspace, _history), new { path = "new/b.txt", content = "b" });
        await RunAsync(new WriteFileTool(_workspace, _history), new { path = "c.txt", content = "c" });
        Assert.Equal(3, _history.ChangedFiles);
        Write("c.txt", "somebody else was here");

        var (restored, skipped) = _history.Undo();
        Assert.Equal(2, restored.Count);
        Assert.EndsWith("c.txt", Assert.Single(skipped));
        Assert.Equal("one\n", Read("a.txt"));
        Assert.False(File.Exists(Path.Combine(_root, "new/b.txt")));
        Assert.Equal("somebody else was here", Read("c.txt"));
    }

    [Fact]
    public async Task A_file_that_changed_while_the_user_decided_is_left_alone()
    {
        Write("a.txt", "one\n");
        var plan = await new EditFileTool(_workspace, _history).PlanAsync(ToolArguments.Parse("""{"path":"a.txt","old_text":"one","new_text":"two"}"""), default);
        File.SetLastWriteTimeUtc(Path.Combine(_root, "a.txt"), DateTime.UtcNow.AddMinutes(1));
        await Assert.ThrowsAsync<ToolException>(() => plan.Run(_ => { }, default));
        Assert.Equal("one\n", Read("a.txt"));
    }

    [Fact]
    public async Task Reading_and_searching()
    {
        Write("src/app.cs", string.Join('\n', Enumerable.Range(1, 1000).Select(i => $"line {i}")));
        Write("src/other.txt", "Line 7 foo(\n");
        Write("node_modules/x.cs", "line 7");
        Write("binary.bin", "line 7\0");

        var read = await RunAsync(new ReadFileTool(_workspace, _limits), new { path = "src/app.cs", start_line = 10, line_count = 2 });
        Assert.StartsWith("10|line 10\n11|line 11\n", read.Text);
        Assert.Contains("start_line 12", read.Text);
        Assert.True((await RunAsync(new ReadFileTool(_workspace, _limits), new { path = "src/app.cs", line_count = 100000 })).Text.Length < _limits.MaxChars + 200);

        var search = await RunAsync(new SearchTool(_workspace, _limits), new { pattern = "line 7\\b" });
        Assert.Equal("src/app.cs:7: line 7\nsrc/other.txt:1: Line 7 foo(\n", search.Text);
        Assert.Contains("other.txt", (await RunAsync(new SearchTool(_workspace, _limits), new { pattern = "foo(" })).Text);
        Assert.Equal("src/app.cs\n", (await RunAsync(new ListFilesTool(_workspace, _limits), new { glob = "*.cs" })).Text);
    }

    [Fact]
    public async Task A_project_cannot_bring_its_own_git()
    {
        if (!OperatingSystem.IsWindows()) return;
        var before = Environment.CurrentDirectory;
        File.Copy(Path.Combine(Environment.SystemDirectory, "whoami.exe"), Path.Combine(_root, "git.exe"));
        try
        {
            Environment.CurrentDirectory = _root;
            Assert.Equal(["git.exe"], await _workspace.ListFilesAsync(default));
            Assert.All(Programs.OnPath("git"), g => Assert.False(g.StartsWith(_root, StringComparison.OrdinalIgnoreCase)));
        }
        finally
        {
            Environment.CurrentDirectory = before;
        }
    }

    [Theory]
    [InlineData("*.cs", "a/b.cs", true)]
    [InlineData("src/*.cs", "src/a/b.cs", false)]
    [InlineData("src/**/*.cs", "src/a/b.cs", true)]
    [InlineData("src/**/*.cs", "src/b.cs", true)]
    [InlineData("src/**", "src/a/b.cs", true)]
    [InlineData("*.{ts,tsx}", "x/a.tsx", true)]
    [InlineData("*.ts", "a.tsx", false)]
    public void Globs(string glob, string path, bool expected) => Assert.Equal(expected, Workspace.Glob(glob)(path));

    [Fact]
    public void Diffs_show_what_changed()
    {
        var before = string.Join('\n', Enumerable.Range(1, 20)) + "\n";
        var diff = Diff.Create("a", before, before.Replace("\n10\n", "\nten\nand more\n"));
        Assert.Equal((2, 1), (diff.Added, diff.Removed));
        Assert.Equal(["7", "8", "9", "10", "ten", "and more", "11", "12", "13"], diff.Lines.Select(l => l.Text));
        Assert.Equal(12, diff.Lines.Single(l => l.Text == "11").Number);
    }

    [Fact]
    public async Task Commands()
    {
        var command = new CommandTool(_workspace, _limits, CommandShell.Find());
        Write("seen.txt", "");
        Assert.Contains("seen.txt", (await RunAsync(command, new { command = "ls" })).Text);
        var failed = await RunAsync(command, new { command = "echo grün; exit 3" });
        Assert.True(failed.Failed);
        Assert.Contains("grün", failed.Text);
        Assert.Contains("exit code 3", failed.Text);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var slow = await RunAsync(command, new { command = "echo before; sleep 30", timeout_seconds = 1 });
        Assert.True(slow.Failed);
        Assert.Contains("before", slow.Text);
        Assert.Contains("ready", (await RunAsync(command, new { command = "(sleep 3; touch late.txt) & echo ready" })).Text);
        using var cancel = new CancellationTokenSource(500);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(command, new { command = "(sleep 3; touch late.txt) & sleep 30" }, cancel.Token));
        Assert.True(watch.Elapsed.TotalSeconds < 15, watch.Elapsed.ToString());
        await Task.Delay(3500);
        Assert.False(File.Exists(Path.Combine(_root, "late.txt")));
    }

    [Fact]
    public void Long_output_keeps_both_ends()
    {
        var buffer = new CommandTool.OutputBuffer(300);
        buffer.Add("first ");
        for (var i = 0; i < 1000; i++) buffer.Add($"{i} ");
        buffer.Add("last");
        var text = buffer.ToString();
        Assert.StartsWith("first 0 1", text);
        Assert.EndsWith("999 last", text);
        Assert.InRange(text.Length, 300, 400);
    }
}
