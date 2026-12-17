using System.Text;

namespace Droll.Client.Tools;

public record FileText(string Text, string NewLine, Encoding Encoding)
{
    private const int MaxBytes = 4 * 1024 * 1024;
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    public static async Task<FileText> ReadAsync(string path, string shown, CancellationToken token)
    {
        if (Directory.Exists(path)) throw new ToolException($"'{shown}' is a folder.");
        if (!File.Exists(path)) throw new ToolException($"The file '{shown}' does not exist.");
        if (new FileInfo(path).Length > MaxBytes) throw new ToolException($"'{shown}' is larger than {Format.Bytes(MaxBytes)}.");
        return Decode(await File.ReadAllBytesAsync(path, token)) ?? throw new ToolException($"'{shown}' is not a text file.");
    }

    public static FileText? Decode(byte[] bytes)
    {
        Encoding encoding = bytes is [0xEF, 0xBB, 0xBF, ..] ? new UTF8Encoding(true, true) : bytes is [0xFF, 0xFE, ..] ? new UnicodeEncoding(false, true, true) : bytes is [0xFE, 0xFF, ..] ? new UnicodeEncoding(true, true, true) : Utf8;
        if (encoding is UTF8Encoding && bytes.AsSpan(0, Math.Min(bytes.Length, 8000)).Contains((byte)0)) return null;
        string text;
        try
        {
            text = encoding.GetString(bytes.AsSpan(encoding.Preamble.Length));
        }
        catch (DecoderFallbackException)
        {
            if (encoding != Utf8) return null;
            encoding = Encoding.Latin1;
            text = encoding.GetString(bytes);
        }
        var windows = text.Split("\r\n").Length - 1;
        var all = text.Count(c => c == '\n');
        return windows > 0 && windows == all ? new FileText(text.Replace("\r\n", "\n"), "\r\n", encoding) : new FileText(text, "\n", encoding);
    }

    public byte[] Encode(string text)
    {
        text = NewLine == "\n" ? text : text.Replace("\r\n", "\n").Replace("\n", NewLine);
        var encoding = Encoding;
        if (encoding == Encoding.Latin1 && text.Any(c => c > 255)) encoding = Utf8;
        return [.. encoding.Preamble, .. encoding.GetBytes(text)];
    }

    public static FileText New => new("", "\n", Utf8);
}
