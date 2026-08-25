using System.Diagnostics.CodeAnalysis;
using System.Text;
using ViaMochi.Alex.Syntax;

namespace ViaMochi.Alex.Model;

/// <summary>
/// One value in the Alex data model, after semantics have been applied.
/// </summary>
/// <remarks>
/// <para><b>What this is for.</b> The parser answers in <see cref="TextSpan"/>s — every string, number
/// and name is a pair of byte offsets that each consumer must slice and decode for itself. That is the
/// right shape for a parser and the wrong shape for everybody downstream: the first consumer written
/// against it re-derived reference resolution, diagnostics and materialization by hand, and the second
/// would have done it again, differently.</para>
///
/// <para><b>UTF-8 stays reachable.</b> Binding decodes once, at load time, which is not a hot path —
/// but the raw bytes remain available through <see cref="AlexTextual.Utf8"/> for callers assembling prompts or
/// writing to a socket, so adopting this model never forces a string allocation on a path that had
/// avoided one.</para>
/// </remarks>
public abstract class AlexValue
{
    private protected AlexValue(TextSpan span) => Span = span;

    /// <summary>Where this value came from. Every diagnostic about it points here.</summary>
    public TextSpan Span { get; }
}

/// <summary>An explicit <c>null</c>.</summary>
public sealed class AlexNull : AlexValue
{
    public AlexNull(TextSpan span) : base(span) { }
}

/// <summary>A value the parser could not read. Present so binding never has to invent one.</summary>
public sealed class AlexInvalid : AlexValue
{
    public AlexInvalid(TextSpan span) : base(span) { }
}

public sealed class AlexBoolean : AlexValue
{
    public AlexBoolean(bool value, TextSpan span) : base(span) => Value = value;

    public bool Value { get; }
}

public sealed class AlexInteger : AlexValue
{
    public AlexInteger(long value, TextSpan span) : base(span) => Value = value;

    public long Value { get; }
}

public sealed class AlexFloat : AlexValue
{
    public AlexFloat(double value, TextSpan span) : base(span) => Value = value;

    public double Value { get; }
}

/// <summary>One <c>{path.to.value}</c> inside a string or a prose body.</summary>
/// <param name="Path">The dotted name, already split.</param>
/// <param name="Span">The whole placeholder including its braces, so it can be replaced in place.</param>
public sealed record AlexInterpolation(IReadOnlyList<string> Path, TextSpan Span)
{
    public string Name => string.Join('.', Path);
}

/// <summary>Text, in either of the two forms the language spells it.</summary>
/// <remarks>
/// <see cref="AlexString"/> is the quoted form and <see cref="AlexText"/> the hash-scoped prose body.
/// They are separate types because they are not interchangeable to an author: a body may span blank
/// lines and needs no escaping, and the difference is exactly where the language's sharpest edge lives
/// (see the absorbed-property check in the binder).
/// </remarks>
public abstract class AlexTextual : AlexValue
{
    private protected AlexTextual(
        ReadOnlyMemory<byte> utf8,
        string value,
        IReadOnlyList<AlexInterpolation> interpolations,
        TextSpan contentSpan,
        TextSpan span) : base(span)
    {
        Utf8 = utf8;
        Value = value;
        Interpolations = interpolations;
        ContentSpan = contentSpan;
    }

    /// <summary>Just the text, without the quotes a string is written in.</summary>
    /// <remarks>
    /// <see cref="AlexValue.Span"/> covers the whole literal so a diagnostic points at what the author typed;
    /// interpolation offsets are measured from here, where <see cref="Value"/> actually starts.
    /// </remarks>
    public TextSpan ContentSpan { get; }

    /// <summary>The raw bytes, for callers that must not allocate.</summary>
    public ReadOnlyMemory<byte> Utf8 { get; }

    /// <summary>The decoded text, with placeholders left in place.</summary>
    public string Value { get; }

    public IReadOnlyList<AlexInterpolation> Interpolations { get; }

    /// <summary>
    /// The text with every <c>{name}</c> replaced by what <paramref name="resolve"/> answers.
    /// </summary>
    /// <remarks>
    /// A placeholder alone on its line that resolves to nothing takes the line with it, so an unused
    /// fragment leaves no blank gap in an assembled prompt. A placeholder the resolver does not know
    /// is left exactly as written rather than blanked — the author most likely meant literal braces,
    /// and silently deleting their text would be the worse guess.
    /// </remarks>
    public string Render(Func<string, string?> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        if (Interpolations.Count == 0) return Value;

        var builder = new StringBuilder(Value.Length);
        var start = ContentSpan.Start;
        var consumed = 0;

        for (var i = 0; i < Interpolations.Count; i++)
        {
            var slot = Interpolations[i];
            var offset = slot.Span.Start - start;
            if (offset < consumed || offset > Value.Length) continue;

            builder.Append(Value, consumed, offset - consumed);

            var replacement = resolve(slot.Name);
            if (replacement is null)
            {
                // Unknown name: leave the source text untouched.
                builder.Append(Value, offset, Math.Min(slot.Span.Length, Value.Length - offset));
            }
            else if (replacement.Length == 0 && StandsAlone(Value, offset, slot.Span.Length))
            {
                TrimLine(builder, Value, offset, slot.Span.Length, ref consumed);
                continue;
            }
            else
            {
                builder.Append(replacement);
            }

            consumed = offset + slot.Span.Length;
        }

        if (consumed < Value.Length) builder.Append(Value, consumed, Value.Length - consumed);
        return builder.ToString();
    }

    /// <summary>Whether the placeholder is the only thing on its line.</summary>
    static bool StandsAlone(string text, int offset, int length)
    {
        for (var i = offset - 1; i >= 0; i--)
        {
            if (text[i] == '\n') break;
            if (!char.IsWhiteSpace(text[i])) return false;
        }

        for (var i = offset + length; i < text.Length; i++)
        {
            if (text[i] == '\n') break;
            if (!char.IsWhiteSpace(text[i])) return false;
        }

        return true;
    }

    /// <summary>Drop the placeholder's whole line, including the newline that ends it.</summary>
    static void TrimLine(StringBuilder builder, string text, int offset, int length, ref int consumed)
    {
        var lineStart = offset;
        while (lineStart > 0 && text[lineStart - 1] != '\n') lineStart--;

        // Remove whatever indentation already went into the builder for this line.
        var indent = offset - lineStart;
        if (indent > 0 && builder.Length >= indent) builder.Length -= indent;

        var lineEnd = offset + length;
        while (lineEnd < text.Length && text[lineEnd] != '\n') lineEnd++;
        if (lineEnd < text.Length) lineEnd++;   // take the newline too

        consumed = lineEnd;
    }
}

/// <summary>A quoted string.</summary>
public sealed class AlexString : AlexTextual
{
    public AlexString(
        ReadOnlyMemory<byte> utf8,
        string value,
        IReadOnlyList<AlexInterpolation> interpolations,
        TextSpan contentSpan,
        TextSpan span) : base(utf8, value, interpolations, contentSpan, span) { }
}

/// <summary>A hash-scoped prose body.</summary>
public sealed class AlexText : AlexTextual
{
    public AlexText(
        ReadOnlyMemory<byte> utf8,
        string value,
        IReadOnlyList<AlexInterpolation> interpolations,
        TextSpan span) : base(utf8, value, interpolations, span, span) { }
}

/// <summary>A reference, with its target already found.</summary>
/// <remarks>
/// <see cref="Target"/> is null only when resolution failed, and that failure is reported as an error
/// — so a consumer that ignores diagnostics still cannot mistake an unresolved reference for a
/// deliberate absence.
/// </remarks>
public sealed class AlexReference : AlexValue
{
    public AlexReference(IReadOnlyList<string> path, AlexValue? target, TextSpan span) : base(span)
    {
        Path = path;
        Target = target;
    }

    public IReadOnlyList<string> Path { get; }

    public AlexValue? Target { get; internal set; }

    public string Name => string.Join('.', Path);
}

/// <summary>An array, in any of the three shapes the language writes one.</summary>
public sealed class AlexArray : AlexValue, IReadOnlyList<AlexValue>
{
    readonly IReadOnlyList<AlexValue> _items;

    public AlexArray(IReadOnlyList<AlexValue> items, TextSpan span) : base(span) => _items = items;

    public AlexValue this[int index] => _items[index];

    public int Count => _items.Count;

    public IEnumerator<AlexValue> GetEnumerator() => _items.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>One property of an object.</summary>
public sealed class AlexProperty
{
    public AlexProperty(string name, AlexType? declaredType, AlexValue value, TextSpan nameSpan, TextSpan span)
    {
        Name = name;
        DeclaredType = declaredType;
        Value = value;
        NameSpan = nameSpan;
        Span = span;
    }

    public string Name { get; }

    /// <summary>The annotation as written, or null when the author did not give one.</summary>
    public AlexType? DeclaredType { get; }

    public AlexValue Value { get; }

    /// <summary>Just the name — what a duplicate-property diagnostic points at.</summary>
    public TextSpan NameSpan { get; }

    public TextSpan Span { get; }
}

/// <summary>
/// An object: ordered properties, addressable by name.
/// </summary>
/// <remarks>
/// Order is preserved because Alex documents are read by people and a round-trip that reordered them
/// would be a poor citizen. Lookup is by ordinal name comparison — the language is case-sensitive.
/// </remarks>
public sealed class AlexObject : AlexValue, IReadOnlyList<AlexProperty>
{
    readonly IReadOnlyList<AlexProperty> _properties;
    readonly Dictionary<string, AlexProperty> _byName;

    public AlexObject(IReadOnlyList<AlexProperty> properties, TextSpan span) : base(span)
    {
        _properties = properties;
        _byName = new Dictionary<string, AlexProperty>(properties.Count, StringComparer.Ordinal);

        // First wins. A duplicate is an error the binder has already reported; keeping the first
        // makes the value deterministic rather than last-write-wins by accident.
        for (var i = 0; i < properties.Count; i++) _byName.TryAdd(properties[i].Name, properties[i]);
    }

    public AlexProperty this[int index] => _properties[index];

    public int Count => _properties.Count;

    public bool TryGet(string name, [NotNullWhen(true)] out AlexProperty? property) =>
        _byName.TryGetValue(name, out property);

    /// <summary>The value of a property, or null when it is absent.</summary>
    public AlexValue? Value(string name) => _byName.TryGetValue(name, out var found) ? found.Value : null;

    public bool Contains(string name) => _byName.ContainsKey(name);

    public IEnumerator<AlexProperty> GetEnumerator() => _properties.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>One field of a record schema.</summary>
public sealed record AlexSchemaField(string Name, AlexType Type, AlexValue? Default, TextSpan Span);

/// <summary>
/// A record schema — <c># name type</c>.
/// </summary>
/// <remarks>
/// A schema is a declaration, not a value: it says what shape a value of that name has. It appears in
/// the value hierarchy so that a document's members can be walked uniformly, and so that a reference
/// to a schema resolves to something rather than to nothing.
/// </remarks>
public sealed class AlexSchema : AlexValue
{
    public AlexSchema(string name, IReadOnlyList<AlexSchemaField> fields, TextSpan span) : base(span)
    {
        Name = name;
        Fields = fields;
    }

    public string Name { get; }

    public IReadOnlyList<AlexSchemaField> Fields { get; }

    public AlexSchemaField? Field(string name)
    {
        for (var i = 0; i < Fields.Count; i++)
            if (string.Equals(Fields[i].Name, name, StringComparison.Ordinal)) return Fields[i];
        return null;
    }
}
