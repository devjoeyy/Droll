using Droll.Client.Tools;
using System.Text.Json;

namespace Droll.Client.Agents;

public record Conversation
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Workspace { get; init; } = "";
    public string Title { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
    public string System { get; init; } = "";
    public List<MessageDto> Messages { get; set; } = [];
    public int Tokens { get; set; }

    public static MessageDto User(string text) => new() { Role = "user", Content = JsonSerializer.SerializeToElement(text) };
    public static MessageDto Assistant(string text) => new() { Role = "assistant", Content = JsonSerializer.SerializeToElement(text) };
    public static MessageDto Tool(string callId, string text) => new() { Role = "tool", ToolCallId = callId, Content = JsonSerializer.SerializeToElement(text) };
    public static string TextOf(MessageDto message) => message.Content?.ValueKind == JsonValueKind.String ? message.Content.Value.GetString()! : "";
}

public class ConversationStore
{
    private const int KeepPerStore = 200;
    private readonly string _directory;

    public ConversationStore(string dataDirectory)
    {
        _directory = Path.Combine(dataDirectory, "conversations");
        Directory.CreateDirectory(_directory);
    }

    public void Save(Conversation conversation)
    {
        if (conversation.Messages.Count == 0) return;
        conversation.UpdatedAt = DateTimeOffset.Now;
        AtomicFile.Write(Path.Combine(_directory, conversation.Id + ".json"), JsonSerializer.Serialize(conversation, Json.Options));
    }

    public List<Conversation> List(string workspace)
    {
        var files = new DirectoryInfo(_directory).GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc).ToList();
        foreach (var old in files.Skip(KeepPerStore)) old.Delete();
        var conversations = new List<Conversation>();
        foreach (var file in files.Take(KeepPerStore))
        {
            try
            {
                var conversation = JsonSerializer.Deserialize<Conversation>(File.ReadAllText(file.FullName), Json.Options);
                if (conversation != null && conversation.Workspace.Equals(workspace, Workspace.PathComparison)) conversations.Add(conversation);
            }
            catch (Exception e) when (e is JsonException or IOException)
            {
            }
        }
        return conversations;
    }
}
