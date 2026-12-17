using Droll.Server.Inference;
using System.Text.Json.Nodes;

namespace Droll.Tests;

public class GrammarTests
{
    private static string Root(string schema) => JsonSchemaGrammar.ForSchema(JsonNode.Parse(schema));

    [Fact]
    public void Required_properties_come_first_and_optional_ones_can_be_left_out()
    {
        var grammar = Root("""{"type": "object", "properties": {"b": {"type": "integer"}, "a": {"type": "string"}}, "required": ["a"]}""");
        Assert.Contains("""r1 ::= "\"b\": " integer""", grammar);
        Assert.Contains("""r2 ::= "{" "\"a\": " string (", " r1)? "}" """.TrimEnd(), grammar);
    }

    [Fact]
    public void Text_in_names_and_values_is_escaped()
    {
        var grammar = Root("""{"enum": ["say \"hi\"\n", "c:\\x", 3, null, "<é>"]}""");
        Assert.Contains("""
            "\"say \\\"hi\\\"\\n\""
            """, grammar);
        Assert.Contains("""
            "\"c:\\\\x\""
            """, grammar);
        Assert.Contains("\"3\" | \"null\"", grammar);
        Assert.Contains("<é>", grammar);
    }

    [Fact]
    public void Schemas_can_refer_to_themselves()
    {
        var grammar = Root("""{"$ref": "#/$defs/node", "$defs": {"node": {"type": "object", "properties": {"next": {"$ref": "#/$defs/node"}}}}}""");
        Assert.StartsWith("root ::= r1\n", grammar);
        Assert.Contains("\"\\\"next\\\": \" r1", grammar);
    }

    [Theory]
    [InlineData("""{"type": "banana"}""")]
    [InlineData("""{"$ref": "https://example.com/schema"}""")]
    [InlineData("""{"$ref": "#/$defs/missing"}""")]
    [InlineData("""{"type": "object", "properties": {"a": {}}, "required": [1]}""")]
    public void Unusable_schemas_are_refused(string schema) => Assert.Throws<SchemaException>(() => Root(schema));

    [Fact]
    public void Deep_nesting_is_refused()
    {
        JsonNode schema = new JsonObject { ["type"] = "string" };
        for (var i = 0; i < 70; i++) schema = new JsonObject { ["type"] = "array", ["items"] = schema };
        Assert.Throws<SchemaException>(() => JsonSchemaGrammar.ForSchema(schema));
    }
}
