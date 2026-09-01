using System.Text;
using System.Text.Json;
using ViaMochi.Alex.Classification;
using ViaMochi.Alex.Parsing;

using var input = new MemoryStream();
Console.OpenStandardInput().CopyTo(input);
var source = input.ToArray();
var tree = AlexParser.Parse(source);
var tokens = AlexSemanticClassifier.Classify(tree)
    .Select(classification => new SemanticToken(
        Encoding.UTF8.GetCharCount(source.AsSpan(0, classification.Span.Start)),
        Encoding.UTF8.GetCharCount(source.AsSpan(classification.Span.Start, classification.Span.Length)),
        TokenKind(classification.Kind)))
    .ToArray();

Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
Console.Write(JsonSerializer.Serialize(tokens, new JsonSerializerOptions(JsonSerializerDefaults.Web)));

static string TokenKind(AlexClassificationKind kind) => kind switch
{
    AlexClassificationKind.HeaderMarker => "alexHeaderMarker",
    AlexClassificationKind.HeaderName => "alexHeaderName",
    AlexClassificationKind.Property => "property",
    AlexClassificationKind.Type => "type",
    AlexClassificationKind.String => "string",
    AlexClassificationKind.Number => "number",
    AlexClassificationKind.Keyword => "keyword",
    AlexClassificationKind.Variable => "variable",
    AlexClassificationKind.Operator => "operator",
    AlexClassificationKind.Punctuation => "alexPunctuation",
    AlexClassificationKind.Comment => "comment",
    _ => throw new ArgumentOutOfRangeException(nameof(kind)),
};

internal sealed record SemanticToken(int Start, int Length, string Kind);
