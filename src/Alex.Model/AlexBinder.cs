using System.Globalization;
using System.Text;
using ViaMochi.Alex.Syntax;

namespace ViaMochi.Alex.Model;

/// <summary>
/// Turns a syntax tree into the data model, applying every semantic rule the parser leaves alone.
/// </summary>
/// <remarks>
/// <para>The parser's own README scopes this out: <i>"The library performs syntactic parsing only.
/// Name resolution, type checking, materialization, reference resolution, patch application, and
/// domain-specific interpretation belong in separate layers."</i> This is that layer, minus the last
/// one — domain interpretation stays with whoever owns the domain.</para>
///
/// <para>Binding never throws on bad input. Every problem becomes a diagnostic with a span and
/// binding continues, so one mistake in a configuration file produces a list of everything wrong with
/// it rather than the first thing.</para>
/// </remarks>
sealed class AlexBinder
{
    readonly Utf8SourceText _source;
    readonly List<AlexDiagnostic> _diagnostics = new();
    readonly Dictionary<string, AlexSchema> _schemas = new(StringComparer.Ordinal);
    readonly List<PendingReference> _references = new();

    AlexBinder(Utf8SourceText source) => _source = source;

    readonly record struct PendingReference(AlexReference Reference, TextSpan Span);

    internal static AlexDocument Bind(SyntaxTree tree)
    {
        var binder = new AlexBinder(tree.Source);

        // The parser's own diagnostics come first: a document that did not parse cleanly is worth
        // saying so about before anything is said about its meaning.
        for (var i = 0; i < tree.Diagnostics.Count; i++)
        {
            var diagnostic = tree.Diagnostics[i];
            binder._diagnostics.Add(AlexDiagnostic.Error(diagnostic.Message, diagnostic.Span));
        }

        var root = binder.BindValue(tree.Root.Root);
        var rootObject = root as AlexObject ?? new AlexObject(Array.Empty<AlexProperty>(), tree.Root.Span);

        binder.ResolveReferences(rootObject);
        return new AlexDocument(tree.Source, root, rootObject, binder._schemas, binder._diagnostics);
    }

    // ── values ───────────────────────────────────────────────────────────────────────────────────

    AlexValue BindValue(ValueSyntax syntax)
    {
        switch (syntax)
        {
            case ObjectValueSyntax obj: return BindObject(obj);
            case ArrayValueSyntax array: return BindArray(array);
            case StringValueSyntax str: return BindString(str);
            case TextValueSyntax text: return BindText(text);
            case ReferenceValueSyntax reference: return BindReference(reference);
            case IdentifierValueSyntax identifier: return BindIdentifier(identifier);
            case ApplicationValueSyntax application: return BindApplication(application);
            case LiteralValueSyntax literal: return BindLiteral(literal);
            case EmptyValueSyntax empty: return new AlexArray(Array.Empty<AlexValue>(), empty.Span);
            default: return new AlexInvalid(syntax.Span);
        }
    }

    AlexObject BindObject(ObjectValueSyntax syntax)
    {
        var properties = new List<AlexProperty>(syntax.Members.Count);
        var seen = new Dictionary<string, TextSpan>(StringComparer.Ordinal);

        for (var i = 0; i < syntax.Members.Count; i++)
        {
            switch (syntax.Members[i])
            {
                case RecordDeclarationSyntax record:
                    BindSchema(record);
                    break;

                case PropertySyntax property:
                    var name = Text(property.Name);

                    // The specification says duplicate properties in one object are errors. The
                    // parser does not detect them, so a document could quietly carry two values for
                    // one setting and the consumer would see whichever it happened to read.
                    if (seen.TryGetValue(name, out var first))
                    {
                        _diagnostics.Add(AlexDiagnostic.Error(
                            $"Duplicate property '{name}'. It was already set at byte {first.Start}.",
                            property.Name));
                        continue;
                    }

                    seen.Add(name, property.Name);

                    var value = BindValue(property.Value);
                    var declared = property.Type is null ? null : BindType(property.Type);
                    CheckAbsorbedProperties(value);
                    CheckType(name, declared, value);

                    properties.Add(new AlexProperty(name, declared, value, property.Name, property.Span));
                    break;
            }
        }

        return new AlexObject(properties, syntax.Span);
    }

    AlexArray BindArray(ArrayValueSyntax syntax)
    {
        var items = new List<AlexValue>(syntax.Elements.Count);

        for (var i = 0; i < syntax.Elements.Count; i++)
        {
            var element = syntax.Elements[i];
            var value = BindValue(element.Value);

            if (element.Type is not null)
            {
                var declared = BindType(element.Type);
                if (!declared.Accepts(value))
                {
                    _diagnostics.Add(AlexDiagnostic.Error(
                        $"Item {i + 1} is declared '{declared}' but is {Describe(value)}.", element.Span));
                }
            }

            items.Add(value);
        }

        return new AlexArray(items, syntax.Span);
    }

    AlexString BindString(StringValueSyntax syntax)
    {
        var bytes = Slice(syntax.Content);
        return new AlexString(bytes, Decode(bytes), BindInterpolations(syntax.Interpolations), syntax.Content, syntax.Span);
    }

    AlexText BindText(TextValueSyntax syntax)
    {
        var bytes = Slice(syntax.Span);
        return new AlexText(
            bytes, DecodeBody(Decode(bytes)), BindInterpolations(syntax.Interpolations), syntax.Span);
    }

    /// <summary>
    /// A prose body as its author meant it read: line endings normalized, whole-line comments gone,
    /// and escaped leading hashes undone.
    /// </summary>
    /// <remarks>
    /// <para>The parser leaves all three in the span, so every consumer would otherwise do this for
    /// itself — the first one did, in a 30-line private helper, and got a different answer for a
    /// quoted string than for a body. These are properties of the language, so they belong here.</para>
    ///
    /// <para>Line endings normalize to <c>\n</c> rather than the platform's, so the same document
    /// binds to the same text on every machine. A consumer that wants CRLF converts on the way out.</para>
    /// </remarks>
    static string DecodeBody(string raw)
    {
        var text = raw.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var lines = text.Split('\n');
        var result = new StringBuilder(text.Length);

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var first = 0;
            while (first < line.Length && (line[first] == ' ' || line[first] == '\t')) first++;

            // A line that is nothing but a comment is not part of the text. A '//' after content is,
            // because prose contains URLs.
            if (line.AsSpan(first).StartsWith("//", StringComparison.Ordinal)) continue;

            // '\#' at the start of a line escapes a hash that would otherwise open a scope.
            if (first + 1 < line.Length && line[first] == '\\' && line[first + 1] == '#')
                line = line.Remove(first, 1);

            result.Append(line);
            if (i < lines.Length - 1) result.Append('\n');
        }

        return result.ToString();
    }

    AlexReference BindReference(ReferenceValueSyntax syntax)
    {
        var path = new string[syntax.Path.Count];
        for (var i = 0; i < syntax.Path.Count; i++) path[i] = Text(syntax.Path[i]);

        var reference = new AlexReference(path, target: null, syntax.Span);
        _references.Add(new PendingReference(reference, syntax.Span));
        return reference;
    }

    AlexIdentifier BindIdentifier(IdentifierValueSyntax syntax)
    {
        var path = new string[syntax.Path.Count];
        for (var i = 0; i < syntax.Path.Count; i++) path[i] = Text(syntax.Path[i]);
        return new AlexIdentifier(path, syntax.Span);
    }

    AlexApplication BindApplication(ApplicationValueSyntax syntax)
    {
        var name = syntax.Argument.Name is { } nameSpan ? Text(nameSpan) : null;
        var argument = new AlexApplicationArgument(
            name,
            BindValue(syntax.Argument.Value),
            syntax.Argument.Name ?? new TextSpan(syntax.Argument.Span.Start, 0),
            syntax.Argument.Span);
        return new AlexApplication(BindValue(syntax.Function), argument, syntax.Span);
    }

    AlexValue BindLiteral(LiteralValueSyntax syntax)
    {
        var text = Text(syntax.Span);

        switch (syntax.Kind)
        {
            case LiteralKind.Null:
                return new AlexNull(syntax.Span);

            case LiteralKind.Boolean:
                return new AlexBoolean(string.Equals(text, "true", StringComparison.Ordinal), syntax.Span);

            case LiteralKind.Integer:
                if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole))
                    return new AlexInteger(whole, syntax.Span);

                _diagnostics.Add(AlexDiagnostic.Error($"'{text}' is not a whole number.", syntax.Span));
                return new AlexInvalid(syntax.Span);

            case LiteralKind.Float:
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var real))
                    return new AlexFloat(real, syntax.Span);

                _diagnostics.Add(AlexDiagnostic.Error($"'{text}' is not a number.", syntax.Span));
                return new AlexInvalid(syntax.Span);

            default:
                return new AlexInvalid(syntax.Span);
        }
    }

    IReadOnlyList<AlexInterpolation> BindInterpolations(IReadOnlyList<InterpolationSyntax> syntax)
    {
        if (syntax.Count == 0) return Array.Empty<AlexInterpolation>();

        var result = new AlexInterpolation[syntax.Count];
        for (var i = 0; i < syntax.Count; i++)
        {
            var path = new string[syntax[i].Path.Count];
            for (var p = 0; p < path.Length; p++) path[p] = Text(syntax[i].Path[p]);
            result[i] = new AlexInterpolation(path, syntax[i].Span);
        }

        return result;
    }

    // ── schemas and types ────────────────────────────────────────────────────────────────────────

    void BindSchema(RecordDeclarationSyntax syntax)
    {
        var name = Text(syntax.Name);
        var fields = new AlexSchemaField[syntax.Fields.Count];

        for (var i = 0; i < syntax.Fields.Count; i++)
        {
            var field = syntax.Fields[i];
            var defaultValue = field.Default is null ? null : BindValue(field.Default);
            fields[i] = new AlexSchemaField(Text(field.Name), BindType(field.Type), defaultValue, field.Span);
        }

        var schema = new AlexSchema(name, fields, syntax.Span);

        if (!_schemas.TryAdd(name, schema))
        {
            _diagnostics.Add(AlexDiagnostic.Error(
                $"A schema named '{name}' is already declared in this document.", syntax.Name));
        }
    }

    AlexType BindType(TypeSyntax syntax)
    {
        switch (syntax)
        {
            case NameTypeSyntax named:
                var name = Text(named.Name);
                _schemas.TryGetValue(name, out var schema);
                return new AlexNamedType(name, schema, named.Span);

            case ListTypeSyntax list:
                return new AlexListType(BindType(list.ElementType), list.Span);

            case OptionalTypeSyntax optional:
                return new AlexOptionalType(BindType(optional.UnderlyingType), optional.Span);

            case UnionTypeSyntax union:
                return new AlexUnionType(BindType(union.Left), BindType(union.Right), union.Span);

            default:
                return new AlexInvalidType(syntax.Span);
        }
    }

    void CheckType(string name, AlexType? declared, AlexValue value)
    {
        if (declared is null) return;

        // A reference is checked against its target once resolution has run, not here.
        if (value is AlexReference) return;

        if (!declared.Accepts(value))
        {
            _diagnostics.Add(AlexDiagnostic.Error(
                $"Property '{name}' is declared '{declared}' but is {Describe(value)}.", value.Span));
            return;
        }

        if (declared is AlexNamedType { Schema: not null } named && value is AlexObject obj)
            CheckAgainstSchema(named.Schema, obj);

        if (declared is AlexListType listType && value is AlexArray array)
        {
            for (var i = 0; i < array.Count; i++)
            {
                if (array[i] is AlexReference) continue;
                if (listType.ElementType.Accepts(array[i])) continue;

                _diagnostics.Add(AlexDiagnostic.Error(
                    $"Item {i + 1} of '{name}' is declared '{listType.ElementType}' but is {Describe(array[i])}.",
                    array[i].Span));
            }
        }
    }

    void CheckAgainstSchema(AlexSchema schema, AlexObject value)
    {
        for (var i = 0; i < schema.Fields.Count; i++)
        {
            var field = schema.Fields[i];
            if (!value.TryGet(field.Name, out var property))
            {
                // A field with a default is satisfied by its absence; one without is required.
                if (field.Default is null && field.Type is not AlexOptionalType)
                {
                    _diagnostics.Add(AlexDiagnostic.Error(
                        $"'{schema.Name}' requires a '{field.Name}' field.", value.Span));
                }
                continue;
            }

            if (property.Value is AlexReference) continue;
            if (field.Type.Accepts(property.Value)) continue;

            _diagnostics.Add(AlexDiagnostic.Error(
                $"'{schema.Name}.{field.Name}' is declared '{field.Type}' but is {Describe(property.Value)}.",
                property.Value.Span));
        }

        for (var i = 0; i < value.Count; i++)
        {
            if (schema.Field(value[i].Name) is not null) continue;

            _diagnostics.Add(AlexDiagnostic.Warning(
                $"'{schema.Name}' declares no '{value[i].Name}' field.", value[i].NameSpan));
        }
    }

    // ── references ───────────────────────────────────────────────────────────────────────────────

    void ResolveReferences(AlexObject root)
    {
        for (var i = 0; i < _references.Count; i++)
        {
            var pending = _references[i];
            var target = Lookup(root, pending.Reference.Path);

            if (target is null)
            {
                // The specification says unresolved references are errors. The parser accepts them,
                // so without this a typo in '@actions.accept' is a null that surfaces much later as
                // an empty list nobody can explain.
                _diagnostics.Add(AlexDiagnostic.Error(
                    $"Nothing in this document is named '{pending.Reference.Name}'.", pending.Span));
                continue;
            }

            pending.Reference.Target = target;
        }
    }

    AlexValue? Lookup(AlexObject root, IReadOnlyList<string> path)
    {
        if (path.Count == 0) return null;

        // A single-segment name may address a schema; schemas are not object properties.
        if (path.Count == 1 && _schemas.TryGetValue(path[0], out var schema)) return schema;

        AlexValue? current = root;
        for (var i = 0; i < path.Count; i++)
        {
            if (current is not AlexObject obj) return null;
            if (!obj.TryGet(path[i], out var property)) return null;

            // Follow a reference through to what it names, so '@a' pointing at '@b' resolves.
            current = property.Value is AlexReference chained ? chained.Target : property.Value;
            if (current is null) return null;
        }

        return current;
    }

    // ── the sharpest edge in the language ────────────────────────────────────────────────────────

    /// <summary>
    /// Catch a <c>name = value</c> line that was swallowed into a prose body.
    /// </summary>
    /// <remarks>
    /// <para><b>Why this exists.</b> The parser chooses a hash body's kind from its first non-trivia
    /// line alone. Write a concise property <i>after</i> prose and the whole thing is text — the
    /// setting is silently part of the paragraph, with no diagnostic anywhere. For a configuration
    /// format, "your setting was ignored and nothing said so" is the worst failure available, and it
    /// is the single most valuable thing this layer adds.</para>
    ///
    /// <para>A warning rather than an error: a body that genuinely contains prose of the shape
    /// <c>x = y</c> is legal and not rare — model instructions discuss code. The author gets told; the
    /// document still binds.</para>
    /// </remarks>
    void CheckAbsorbedProperties(AlexValue value)
    {
        if (value is not AlexText text) return;

        var body = text.Value;
        var lineStart = 0;

        for (var i = 0; i <= body.Length; i++)
        {
            if (i != body.Length && body[i] != '\n') continue;

            var end = i;
            if (end > lineStart && body[end - 1] == '\r') end--;

            if (LooksLikeProperty(body, lineStart, end))
            {
                var line = body.Substring(lineStart, end - lineStart).Trim();
                _diagnostics.Add(AlexDiagnostic.Warning(
                    $"'{line}' is part of the text above it, not a property — a concise property must "
                    + "come before the first prose line of its scope.",
                    new TextSpan(text.ContentSpan.Start + lineStart, end - lineStart)));
            }

            lineStart = i + 1;
        }
    }

    /// <summary>
    /// Whether a line reads as <c>name = value</c>: an identifier, an equals sign, then something.
    /// </summary>
    /// <remarks>
    /// Deliberately narrow. Prose containing "x = y + 1" or "let total = sum" should not be flagged,
    /// so the name must be a bare identifier occupying the whole of the line's left side.
    /// </remarks>
    static bool LooksLikeProperty(string body, int start, int end)
    {
        var i = start;
        while (i < end && (body[i] == ' ' || body[i] == '\t')) i++;

        var nameStart = i;
        while (i < end && (char.IsLetterOrDigit(body[i]) || body[i] == '-' || body[i] == '_')) i++;
        if (i == nameStart) return false;

        // An identifier must start with a letter; "3 = 4" is arithmetic, not a property.
        if (!char.IsLetter(body[nameStart])) return false;

        while (i < end && (body[i] == ' ' || body[i] == '\t')) i++;
        if (i >= end || body[i] != '=') return false;

        // "==" is a comparison in prose about code, not an assignment.
        if (i + 1 < end && body[i + 1] == '=') return false;

        i++;
        while (i < end && (body[i] == ' ' || body[i] == '\t')) i++;
        return i < end;
    }

    // ── helpers ──────────────────────────────────────────────────────────────────────────────────

    ReadOnlyMemory<byte> Slice(TextSpan span) => _source.Bytes.Slice(span.Start, span.Length);

    string Text(TextSpan span) => _source.GetString(span);

    static string Decode(ReadOnlyMemory<byte> bytes) => Encoding.UTF8.GetString(bytes.Span);

    static string Describe(AlexValue value) => value switch
    {
        AlexNull => "null",
        AlexBoolean => "a boolean",
        AlexInteger => "a whole number",
        AlexFloat => "a number",
        AlexString => "a string",
        AlexText => "text",
        AlexArray => "a list",
        AlexObject => "an object",
        AlexReference reference => $"a reference to '{reference.Name}'",
        AlexIdentifier identifier => $"an identifier named '{identifier.Name}'",
        AlexApplication => "an application",
        AlexSchema => "a schema",
        _ => "unreadable",
    };
}
