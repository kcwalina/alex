using System.Text;

namespace ViaMochi.Alex.Syntax;

/// <summary>The UTF-8 source buffer shared by every node in a syntax tree.</summary>
public sealed class Utf8SourceText
{
    public Utf8SourceText(ReadOnlyMemory<byte> bytes)
    {
        Bytes = bytes;
    }

    public ReadOnlyMemory<byte> Bytes { get; }

    public ReadOnlySpan<byte> Span => Bytes.Span;

    public ReadOnlySpan<byte> this[TextSpan span] => Span.Slice(span.Start, span.Length);

    /// <summary>Decodes a source range. Parsing itself never calls this method.</summary>
    public string GetString(TextSpan span) => Encoding.UTF8.GetString(this[span]);
}
