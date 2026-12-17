using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Droll.Server.Inference;

public class SchemaException(string message) : Exception(message);

public class JsonSchemaGrammar
{
    private const int MaxRules = 2000;
    private const int MaxDepth = 64;
    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private const string CommonRules = """
        string ::= "\"" char* "\""
        char ::= [^"\\\x7F\x00-\x1F] | "\\" (["\\/bfnrt] | "u" [0-9a-fA-F] [0-9a-fA-F] [0-9a-fA-F] [0-9a-fA-F])
        integer ::= "-"? ("0" | [1-9] [0-9]{0,17})
        number ::= integer ("." [0-9]{1,17})? ([eE] [-+]? [0-9]{1,3})?
        boolean ::= "true" | "false"
        null ::= "null"
        value ::= string | number | boolean | null | map | list
        map ::= "{" (string ": " value (", " string ": " value)*)? "}"
        list ::= "[" (value (", " value)*)? "]"

        """;

    private readonly StringBuilder _rules = new(CommonRules);
    private readonly Dictionary<string, string> _references = [];
    private int _ruleCount;

    public static string ForToolCall(IEnumerable<ToolDefinition> tools)
    {
        var grammar = new JsonSchemaGrammar();
        var calls = new List<string>();
        foreach (var tool in tools)
        {
            grammar._references.Clear();
            var arguments = grammar.Visit(tool.Parameters ?? new JsonObject(), tool.Parameters, 0, objectExpected: true);
            calls.Add($"{Literal($"{{\"name\": {Quote(tool.Name)}, \"arguments\": ")} {arguments} \"}}\"");
        }
        if (calls.Count == 0) throw new SchemaException("There are no tools to call.");
        return grammar.Finish(string.Join(" | ", calls));
    }

    public static string ForSchema(JsonNode? schema)
    {
        var grammar = new JsonSchemaGrammar();
        return grammar.Finish(grammar.Visit(schema, schema, 0));
    }

    public static string ForAnyObject() => new JsonSchemaGrammar().Finish("map");

    public static string Quote(string text) => JsonSerializer.Serialize(text, Relaxed);

    private string Finish(string root) => $"root ::= {root}\n{_rules}";

    private string AddRule(string body)
    {
        var name = NextName();
        _rules.Append(name).Append(" ::= ").Append(body).Append('\n');
        return name;
    }

    private string NextName()
    {
        if (++_ruleCount > MaxRules) throw new SchemaException("The schema is too large.");
        return $"r{_ruleCount}";
    }

    private string Visit(JsonNode? schema, JsonNode? root, int depth, bool objectExpected = false)
    {
        if (depth > MaxDepth) throw new SchemaException("The schema is nested too deeply.");
        if (schema is not JsonObject o) return objectExpected ? "map" : "value";

        var reference = o["$ref"];
        if (reference != null) return VisitReference(Text(reference, "$ref"), root, depth);
        if (o.TryGetPropertyValue("const", out var constant)) return Literal(Canonical(constant));
        if (o["enum"] is JsonArray values && values.Count > 0) return Group(values.Select(v => Literal(Canonical(v))));
        if ((o["anyOf"] ?? o["oneOf"]) is JsonArray options && options.Count > 0) return Group(options.Select(s => Visit(s, root, depth + 1, objectExpected)));
        if (o["allOf"] is JsonArray all && all.Count > 0) return Visit(Merge(o, all, root), root, depth + 1, objectExpected);

        switch (o["type"])
        {
            case JsonArray types when types.Count > 0:
                return Group(types.Select(t =>
                {
                    var single = (JsonObject)o.DeepClone();
                    single["type"] = t!.DeepClone();
                    return Visit(single, root, depth + 1, objectExpected);
                }));
            case JsonValue type: return VisitType(Text(type, "type"), o, root, depth);
        }
        if (objectExpected || o["properties"] is JsonObject) return VisitObject(o, root, depth);
        return o["items"] != null ? VisitArray(o, root, depth) : "value";
    }

    private string VisitType(string type, JsonObject schema, JsonNode? root, int depth) => type switch
    {
        "object" => VisitObject(schema, root, depth),
        "array" => VisitArray(schema, root, depth),
        "string" or "integer" or "number" or "boolean" or "null" => type,
        _ => throw new SchemaException($"'{type}' is not a JSON schema type.")
    };

    private string VisitObject(JsonObject schema, JsonNode? root, int depth)
    {
        if (schema["properties"] is not JsonObject properties || properties.Count == 0)
        {
            if (schema["additionalProperties"] is not JsonObject values) return "map";
            var value = Visit(values, root, depth + 1);
            return AddRule($"\"{{\" (string \": \" {value} (\", \" string \": \" {value})*)? \"}}\"");
        }

        var required = (schema["required"] as JsonArray)?.Select(r => Text(r, "required")).ToHashSet() ?? [];
        string Member(KeyValuePair<string, JsonNode?> p) => $"{Literal(Quote(p.Key) + ": ")} {Visit(p.Value, root, depth + 1)}";
        var needed = properties.Where(p => required.Contains(p.Key)).Select(Member).ToList();
        var optional = properties.Where(p => !required.Contains(p.Key)).Select(Member).Select(AddRule).ToList();

        var body = string.Join(" \", \" ", needed);
        if (needed.Count > 0) body += string.Concat(optional.Select(p => $" (\", \" {p})?"));
        else
        {
            string? tail = null;
            var starts = new List<string>();
            for (var i = optional.Count - 1; i >= 0; i--)
            {
                starts.Insert(0, tail == null ? optional[i] : $"{optional[i]} {tail}");
                tail = AddRule($"(\", \" {optional[i]})?" + (tail == null ? "" : $" {tail}"));
            }
            body = $"({string.Join(" | ", starts)})?";
        }
        return AddRule($"\"{{\" {body} \"}}\"");
    }

    private string VisitArray(JsonObject schema, JsonNode? root, int depth)
    {
        var item = Visit(schema["items"], root, depth + 1);
        var atLeastOne = schema["minItems"] is JsonValue minimum && minimum.TryGetValue<double>(out var count) && count >= 1;
        var items = $"{item} (\", \" {item})*";
        return AddRule(atLeastOne ? $"\"[\" {items} \"]\"" : $"\"[\" ({items})? \"]\"");
    }

    private string VisitReference(string reference, JsonNode? root, int depth)
    {
        if (_references.TryGetValue(reference, out var known)) return known;
        var name = NextName();
        _references[reference] = name; // before the visit, so a schema can refer to itself
        var target = Resolve(reference, root);
        var next = (target as JsonObject)?["$ref"];
        if (next != null && _references.ContainsKey(Text(next, "$ref"))) throw new SchemaException($"'{reference}' refers to itself.");
        var body = Visit(target, root, depth + 1);
        _rules.Append(name).Append(" ::= ").Append(body).Append('\n');
        return name;
    }

    private static JsonNode? Resolve(string reference, JsonNode? root)
    {
        if (!reference.StartsWith('#')) throw new SchemaException($"Only local references are supported, not '{reference}'.");
        var node = root;
        foreach (var part in reference.Split('/').Skip(1))
        {
            var key = Uri.UnescapeDataString(part).Replace("~1", "/").Replace("~0", "~");
            node = (node as JsonObject)?[key] ?? throw new SchemaException($"'{reference}' does not exist in the schema.");
        }
        return node;
    }

    private static JsonObject Merge(JsonObject schema, JsonArray all, JsonNode? root)
    {
        var merged = (JsonObject)schema.DeepClone();
        merged.Remove("allOf");
        foreach (var part in all)
        {
            var reference = (part as JsonObject)?["$ref"];
            var source = reference != null ? Resolve(Text(reference, "$ref"), root) : part;
            if (source is not JsonObject o) continue;
            foreach (var (key, value) in o)
            {
                if (key == "properties" && merged[key] is JsonObject existing && value is JsonObject added)
                    foreach (var (name, property) in added) existing[name] = property?.DeepClone();
                else if (key == "required" && merged[key] is JsonArray names && value is JsonArray more)
                    foreach (var name in more) names.Add(name?.DeepClone());
                else merged[key] = value?.DeepClone();
            }
        }
        return merged;
    }

    private string Group(IEnumerable<string> options) => AddRule(string.Join(" | ", options));

    private static string Text(JsonNode? node, string key) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : throw new SchemaException($"'{key}' must be text.");

    private static string Canonical(JsonNode? node) => node switch
    {
        null => "null",
        JsonObject o => "{" + string.Join(", ", o.Select(p => $"{Quote(p.Key)}: {Canonical(p.Value)}")) + "}",
        JsonArray a => "[" + string.Join(", ", a.Select(Canonical)) + "]",
        JsonValue v when v.TryGetValue<string>(out var text) => Quote(text),
        _ => node.ToJsonString(Relaxed)
    };

    private static string Literal(string text) => $"\"{text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t")}\"";
}
