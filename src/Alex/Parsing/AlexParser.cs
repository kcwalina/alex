using System.Text.Unicode;
using ViaMochi.Alex.Syntax;

namespace ViaMochi.Alex.Parsing;

/// <summary>Parses the declarative Alex data-modeling syntax from UTF-8 bytes.</summary>
public static class AlexParser
{
    /// <summary>
    /// Parses a buffer without copying it. The caller must not mutate the buffer while the
    /// returned syntax tree is in use.
    /// </summary>
    public static SyntaxTree Parse(ReadOnlyMemory<byte> source)
    {
        var sourceText = new Utf8SourceText(source);
        var parser = new Parser(sourceText);
        return parser.Parse();
    }

    /// <summary>Parses an owned byte array without copying it.</summary>
    public static SyntaxTree Parse(byte[] source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Parse(source.AsMemory());
    }

    /// <summary>
    /// Parses an ephemeral span. One copy is required so that source slices in the returned
    /// tree remain valid.
    /// </summary>
    public static SyntaxTree Parse(ReadOnlySpan<byte> source) => Parse(source.ToArray());

    private ref struct Parser
    {
        private readonly Utf8SourceText _sourceText;
        private readonly ReadOnlySpan<byte> _source;
        private readonly Line[] _lines;
        private readonly List<SyntaxDiagnostic> _diagnostics;
        private readonly int _contentStart;
        private int _lineIndex;

        public Parser(Utf8SourceText sourceText)
        {
            _sourceText = sourceText;
            _source = sourceText.Span;
            _diagnostics = [];
            _contentStart = HasUtf8Bom(_source) ? 3 : 0;
            _lines = ScanLines(_source, _contentStart, _diagnostics);
            _lineIndex = 0;

            if (!Utf8.IsValid(_source))
            {
                _diagnostics.Add(new SyntaxDiagnostic(
                    "The source is not valid UTF-8.",
                    new TextSpan(0, _source.Length)));
            }
        }

        public SyntaxTree Parse()
        {
            SkipSyntaxTrivia();

            ValueSyntax root;
            if (AtEnd)
            {
                root = new ObjectValueSyntax([], new TextSpan(_contentStart, 0));
            }
            else if (IsCompleteEmptyArrayDocument())
            {
                var brackets = GetSyntaxSlice(CurrentLine);
                _lineIndex++;
                SkipSyntaxTrivia();
                root = EmptyArray(brackets);
            }
            else if (TryScanListItem(CurrentLine, out _))
            {
                root = ParseListArray(parentDepth: 0);
            }
            else if (TryScanHeader(CurrentLine, out var firstHeader) &&
                     firstHeader.Depth == 1 && !firstHeader.HasName)
            {
                root = ParseAnonymousArray(parentDepth: 0);
            }
            else
            {
                root = ParseObject(parentDepth: 0);
            }

            SkipSyntaxTrivia();
            while (!AtEnd)
            {
                AddDiagnostic("This item cannot be mixed with the selected root form.", CurrentLineSpan);
                _lineIndex++;
                SkipSyntaxTrivia();
            }

            var document = new DocumentSyntax(root, new TextSpan(0, _source.Length));
            return new SyntaxTree(_sourceText, document, _diagnostics.ToArray());
        }

        private ObjectValueSyntax ParseObject(int parentDepth)
        {
            var members = new List<ObjectMemberSyntax>();
            var start = -1;
            var end = -1;

            while (true)
            {
                SkipSyntaxTrivia();
                if (AtEnd)
                {
                    break;
                }

                if (TryScanHeader(CurrentLine, out var header))
                {
                    if (header.Depth <= parentDepth)
                    {
                        break;
                    }

                    if (!header.HasName)
                    {
                        AddDiagnostic("An anonymous item cannot be mixed with object properties.", header.Span);
                        SkipAnonymousHeader(header);
                        continue;
                    }

                    if (header.Depth != parentDepth + 1)
                    {
                        AddDiagnostic("Hash depth may increase by only one level.", header.Span);
                    }

                    var member = ParseNamedHeader(header);
                    members.Add(member);
                    start = start < 0 ? member.Span.Start : start;
                    end = member.Span.End;
                    continue;
                }

                if (TryScanConciseProperty(CurrentLine, out var concise))
                {
                    var member = ParseConciseProperty(concise);
                    members.Add(member);
                    start = start < 0 ? member.Span.Start : start;
                    end = member.Span.End;
                    continue;
                }

                AddDiagnostic("Expected a property declaration.", CurrentLineSpan);
                _lineIndex++;
            }

            var position = start < 0 ? CurrentPosition : start;
            return new ObjectValueSyntax(members.ToArray(),
                start < 0 ? new TextSpan(position, 0) : TextSpan.FromBounds(start, end));
        }

        private ObjectMemberSyntax ParseNamedHeader(HeaderInfo header)
        {
            _lineIndex++;
            return header.IsRecord
                ? ParseRecordDeclaration(header)
                : ParseHashProperty(header);
        }

        private PropertySyntax ParseHashProperty(HeaderInfo header)
        {
            var type = ParseOptionalType(header.Type);
            var value = ParseHeaderValue(header.Depth);
            var end = Math.Max(header.Span.End, value.Span.End);
            return new PropertySyntax(
                header.Name,
                type,
                value,
                PropertyStyle.Hash,
                header.Depth,
                TextSpan.FromBounds(header.Span.Start, end));
        }

        private RecordDeclarationSyntax ParseRecordDeclaration(HeaderInfo header)
        {
            var fields = new List<RecordFieldSyntax>();
            var end = header.Span.End;

            while (true)
            {
                SkipSyntaxTrivia();
                if (AtEnd)
                {
                    break;
                }

                if (TryScanHeader(CurrentLine, out var next) && next.Depth <= header.Depth)
                {
                    break;
                }

                if (TryScanRecordField(CurrentLine, out var fieldInfo))
                {
                    var field = ParseRecordField(fieldInfo);
                    fields.Add(field);
                    end = field.Span.End;
                    continue;
                }

                AddDiagnostic("Expected a record field.", CurrentLineSpan);
                _lineIndex++;
            }

            return new RecordDeclarationSyntax(
                header.Name,
                fields.ToArray(),
                header.Depth,
                TextSpan.FromBounds(header.Span.Start, end));
        }

        private RecordFieldSyntax ParseRecordField(RecordFieldInfo field)
        {
            _lineIndex++;
            var type = ParseType(field.Type);
            var defaultValue = field.Default is { } value ? ParseInlineValue(value) : null;
            return new RecordFieldSyntax(field.Name, type, defaultValue, field.Span);
        }

        private PropertySyntax ParseConciseProperty(ConciseInfo concise)
        {
            _lineIndex++;
            var type = ParseOptionalType(concise.Type);
            var value = ParseInlineValue(concise.Value);
            return new PropertySyntax(
                concise.Name,
                type,
                value,
                PropertyStyle.Concise,
                Depth: 0,
                concise.Span);
        }

        private ValueSyntax ParseHeaderValue(int parentDepth)
        {
            var bodyStartLine = _lineIndex;
            var probe = FindNextSyntaxLine(bodyStartLine);

            if (probe == _lines.Length || IsTerminatingHeader(probe, parentDepth))
            {
                _lineIndex = probe;
                return new EmptyValueSyntax(new TextSpan(PositionOfLine(probe), 0));
            }

            var line = _lines[probe];
            if (TryScanHeader(line, out var child))
            {
                if (child.Depth > parentDepth + 1)
                {
                    AddDiagnostic("Hash depth may increase by only one level.", child.Span);
                }

                _lineIndex = probe;
                return child.HasName
                    ? ParseObject(parentDepth)
                    : ParseAnonymousArray(parentDepth);
            }

            if (TryScanConciseProperty(line, out _))
            {
                _lineIndex = bodyStartLine;
                return ParseObject(parentDepth);
            }

            if (TryScanListItem(line, out _))
            {
                _lineIndex = bodyStartLine;
                return ParseListArray(parentDepth);
            }

            var syntax = GetSyntaxSlice(line);
            if (CanBePrimitiveBody(probe, parentDepth) && LooksLikeInlineValue(syntax))
            {
                _lineIndex = probe + 1;
                var value = ParseInlineValue(syntax);
                SkipSyntaxTrivia();
                return value;
            }

            _lineIndex = bodyStartLine;
            return ParseText(parentDepth);
        }

        private ArrayValueSyntax ParseListArray(int parentDepth)
        {
            var elements = new List<ArrayElementSyntax>();
            var start = -1;
            var end = -1;

            while (true)
            {
                SkipSyntaxTrivia();
                if (AtEnd || IsTerminatingHeader(_lineIndex, parentDepth))
                {
                    break;
                }

                if (!TryScanListItem(CurrentLine, out var item))
                {
                    AddDiagnostic("Expected a hyphen-prefixed array item.", CurrentLineSpan);
                    _lineIndex++;
                    continue;
                }

                _lineIndex++;
                var value = ParseListItemValue(item.Value);
                var element = new ArrayElementSyntax(null, value, item.Span);
                elements.Add(element);
                start = start < 0 ? item.Span.Start : start;
                end = item.Span.End;
            }

            var position = start < 0 ? CurrentPosition : start;
            return new ArrayValueSyntax(
                ArrayStyle.List,
                elements.ToArray(),
                start < 0 ? new TextSpan(position, 0) : TextSpan.FromBounds(start, end));
        }

        private ArrayValueSyntax ParseAnonymousArray(int parentDepth)
        {
            var elements = new List<ArrayElementSyntax>();
            var itemDepth = parentDepth + 1;
            var start = -1;
            var end = -1;

            while (true)
            {
                SkipSyntaxTrivia();
                if (AtEnd || IsTerminatingHeader(_lineIndex, parentDepth))
                {
                    break;
                }

                if (!TryScanHeader(CurrentLine, out var header) ||
                    header.HasName || header.Depth != itemDepth)
                {
                    AddDiagnostic("Expected an anonymous object header.", CurrentLineSpan);
                    _lineIndex++;
                    continue;
                }

                var element = ParseAnonymousElement(header, parentDepth);
                elements.Add(element);
                start = start < 0 ? element.Span.Start : start;
                end = element.Span.End;
            }

            var position = start < 0 ? CurrentPosition : start;
            return new ArrayValueSyntax(
                ArrayStyle.AnonymousObjects,
                elements.ToArray(),
                start < 0 ? new TextSpan(position, 0) : TextSpan.FromBounds(start, end));
        }

        private ArrayElementSyntax ParseAnonymousElement(HeaderInfo header, int parentDepth)
        {
            _lineIndex++;
            var type = ParseOptionalType(header.Type);
            var members = new List<ObjectMemberSyntax>();
            var objectStart = CurrentPosition;
            var end = header.Span.End;

            while (true)
            {
                SkipSyntaxTrivia();
                if (AtEnd)
                {
                    break;
                }

                if (TryScanHeader(CurrentLine, out var child))
                {
                    if (child.Depth <= parentDepth ||
                        (!child.HasName && child.Depth == header.Depth))
                    {
                        break;
                    }

                    if (!child.HasName)
                    {
                        AddDiagnostic("An anonymous item needs a named array property.", child.Span);
                        SkipAnonymousHeader(child);
                        continue;
                    }

                    if (child.Depth > header.Depth + 1)
                    {
                        AddDiagnostic("Hash depth may increase by only one level.", child.Span);
                    }

                    var member = ParseNamedHeader(child);
                    members.Add(member);
                    end = member.Span.End;
                    continue;
                }

                if (TryScanConciseProperty(CurrentLine, out var concise))
                {
                    var member = ParseConciseProperty(concise);
                    members.Add(member);
                    end = member.Span.End;
                    continue;
                }

                AddDiagnostic("Expected a property in the anonymous object.", CurrentLineSpan);
                _lineIndex++;
            }

            var objectEnd = Math.Max(objectStart, end);
            var value = new ObjectValueSyntax(
                members.ToArray(),
                TextSpan.FromBounds(objectStart, objectEnd));
            return new ArrayElementSyntax(
                type,
                value,
                TextSpan.FromBounds(header.Span.Start, Math.Max(header.Span.End, objectEnd)));
        }

        private void SkipAnonymousHeader(HeaderInfo header)
        {
            _lineIndex++;
            _ = ParseHeaderValue(header.Depth);
        }

        private TextValueSyntax ParseText(int parentDepth)
        {
            var start = CurrentPosition;
            var end = start;
            List<InterpolationSyntax>? interpolations = null;
            List<TextSpan>? escapedHashes = null;

            while (!AtEnd && !IsTerminatingHeader(_lineIndex, parentDepth))
            {
                var line = CurrentLine;
                var content = _source.Slice(line.Start, line.ContentEnd - line.Start);
                var first = SkipHorizontalWhitespace(content, 0);

                if (!StartsWith(content, first, (byte)'/', (byte)'/'))
                {
                    if (StartsWith(content, first, (byte)'\\', (byte)'#'))
                    {
                        (escapedHashes ??= []).Add(new TextSpan(line.Start + first, 2));
                    }

                    CollectInterpolations(line.Start, line.ContentEnd, ref interpolations);
                }

                end = line.End;
                _lineIndex++;
            }

            return new TextValueSyntax(
                interpolations?.ToArray() ?? [],
                escapedHashes?.ToArray() ?? [],
                TextSpan.FromBounds(start, end));
        }

        private ValueSyntax ParseInlineValue(TextSpan span)
        {
            span = TrimHorizontal(span);
            var text = _source.Slice(span.Start, span.Length);

            if (text.SequenceEqual("null"u8))
            {
                return new LiteralValueSyntax(LiteralKind.Null, span);
            }

            if (text.SequenceEqual("true"u8) || text.SequenceEqual("false"u8))
            {
                return new LiteralValueSyntax(LiteralKind.Boolean, span);
            }

            if (text.SequenceEqual("[]"u8))
            {
                return EmptyArray(span);
            }

            if (TryClassifyNumber(text, out var numberKind))
            {
                return new LiteralValueSyntax(numberKind, span);
            }

            if (TryParseString(span, out var stringValue))
            {
                return stringValue;
            }

            if (TryParseReference(span, out var reference))
            {
                return reference;
            }

            AddDiagnostic("Expected null, a Boolean, number, string, reference, or empty array.", span);
            return new InvalidValueSyntax(span);
        }

        /// <summary>
        /// A list item may be an ordinary data value or an application expression. The distinction
        /// is entirely syntactic: an item beginning with a lexical identifier uses expression
        /// grammar, while strings, numbers, literals, explicit references, and <c>[]</c> retain the
        /// existing data-value grammar. No operation names are known here.
        /// </summary>
        private ValueSyntax ParseListItemValue(TextSpan span)
        {
            span = TrimHorizontal(span);
            var text = _source.Slice(span.Start, span.Length);
            if (text.Length == 0 || !IsIdentifierStart(text[0]) ||
                text.SequenceEqual("null"u8) ||
                text.SequenceEqual("true"u8) ||
                text.SequenceEqual("false"u8))
            {
                return ParseInlineValue(span);
            }

            return ParseApplicationExpression(span);
        }

        /// <summary>
        /// Parses the ungrouped, newline-delimited application form used by hyphen list items.
        /// Application associates left to right, so each returned node represents one argument
        /// application and keeps the tree independent of callable arity or target semantics.
        /// </summary>
        private ValueSyntax ParseApplicationExpression(TextSpan span)
        {
            var position = span.Start;
            var end = span.End;
            if (!TryParseIdentifierValue(ref position, end, out var function))
            {
                AddDiagnostic("Expected an application name.", span);
                return new InvalidValueSyntax(span);
            }

            ValueSyntax expression = function;
            var sawNamedArgument = false;
            while (position < end)
            {
                var separator = position;
                SkipHorizontalWhitespace(ref position, end);
                if (position == end) break;
                if (position == separator)
                {
                    AddDiagnostic("Application arguments must be separated by whitespace.",
                        new TextSpan(position, 1));
                }

                var argumentStart = position;
                TextSpan? name = null;
                var probe = position;
                if (TryReadIdentifier(ref probe, end, out var candidate))
                {
                    SkipHorizontalWhitespace(ref probe, end);
                    if (probe < end && _source[probe] == (byte)'=')
                    {
                        name = candidate;
                        position = probe + 1;
                        SkipHorizontalWhitespace(ref position, end);
                        sawNamedArgument = true;
                    }
                }

                if (name is null && sawNamedArgument)
                {
                    AddDiagnostic("Positional arguments must precede named arguments.",
                        new TextSpan(argumentStart, Math.Max(1, end - argumentStart)));
                }

                if (!TryParseApplicationPrimary(ref position, end, out var value))
                {
                    AddDiagnostic("Expected an application argument.",
                        new TextSpan(Math.Min(position, end), 0));
                    return new InvalidValueSyntax(span);
                }

                var argument = new ApplicationArgumentSyntax(
                    name,
                    value,
                    TextSpan.FromBounds(argumentStart, value.Span.End));
                expression = new ApplicationValueSyntax(
                    expression,
                    argument,
                    TextSpan.FromBounds(span.Start, value.Span.End));
            }

            return expression;
        }

        private bool TryParseApplicationPrimary(
            ref int position,
            int end,
            out ValueSyntax value)
        {
            if (position >= end)
            {
                value = null!;
                return false;
            }

            var start = position;
            if (_source[position] == (byte)'\'')
            {
                position++;
                while (position < end && _source[position] != (byte)'\'') position++;
                if (position == end)
                {
                    var invalid = TextSpan.FromBounds(start, end);
                    AddDiagnostic("Unterminated single-quoted string.", invalid);
                    value = new InvalidValueSyntax(invalid);
                    return true;
                }

                position++;
                value = ParseInlineValue(TextSpan.FromBounds(start, position));
                return true;
            }

            if (_source[position] == (byte)'[' &&
                position + 1 < end && _source[position + 1] == (byte)']')
            {
                position += 2;
                value = EmptyArray(TextSpan.FromBounds(start, position));
                return true;
            }

            if (_source[position] == (byte)'@')
            {
                while (position < end && !IsHorizontalWhitespace(_source[position])) position++;
                value = ParseInlineValue(TextSpan.FromBounds(start, position));
                return true;
            }

            if (IsIdentifierStart(_source[position]) &&
                TryParseIdentifierValue(ref position, end, out var identifier))
            {
                var token = _source.Slice(identifier.Span.Start, identifier.Span.Length);
                if (identifier.Path.Count == 1 &&
                    (token.SequenceEqual("null"u8) ||
                     token.SequenceEqual("true"u8) ||
                     token.SequenceEqual("false"u8)))
                {
                    value = ParseInlineValue(identifier.Span);
                    return true;
                }

                value = identifier;
                return true;
            }

            while (position < end && !IsHorizontalWhitespace(_source[position])) position++;
            value = ParseInlineValue(TextSpan.FromBounds(start, position));
            return true;
        }

        private bool TryParseIdentifierValue(
            ref int position,
            int end,
            out IdentifierValueSyntax value)
        {
            var start = position;
            if (!TryReadIdentifier(ref position, end, out var first))
            {
                value = null!;
                return false;
            }

            var path = new List<TextSpan> { first };
            while (position < end && _source[position] == (byte)'.')
            {
                var dot = position++;
                if (!TryReadIdentifier(ref position, end, out var segment))
                {
                    position = dot;
                    break;
                }
                path.Add(segment);
            }

            value = new IdentifierValueSyntax(
                path.ToArray(),
                TextSpan.FromBounds(start, position));
            return true;
        }

        private bool TryParseString(TextSpan span, out StringValueSyntax value)
        {
            var text = _source.Slice(span.Start, span.Length);
            if (text.Length < 2 || text[0] != (byte)'\'' || text[^1] != (byte)'\'')
            {
                value = null!;
                return false;
            }

            if (text[1..^1].Contains((byte)'\''))
            {
                value = null!;
                return false;
            }

            var content = new TextSpan(span.Start + 1, span.Length - 2);
            List<InterpolationSyntax>? interpolations = null;
            CollectInterpolations(content.Start, content.End, ref interpolations);
            value = new StringValueSyntax(content, interpolations?.ToArray() ?? [], span);
            return true;
        }

        private bool TryParseReference(TextSpan span, out ReferenceValueSyntax value)
        {
            var end = span.End;
            var position = span.Start;
            if (position == end || _source[position] != (byte)'@')
            {
                value = null!;
                return false;
            }

            position++;
            if (!TryReadIdentifier(ref position, end, out var first))
            {
                value = null!;
                return false;
            }

            var path = new List<TextSpan> { first };
            while (position < end && _source[position] == (byte)'.')
            {
                position++;
                if (!TryReadIdentifier(ref position, end, out var segment))
                {
                    value = null!;
                    return false;
                }

                path.Add(segment);
            }

            if (position != end)
            {
                value = null!;
                return false;
            }

            value = new ReferenceValueSyntax(path.ToArray(), span);
            return true;
        }

        private void CollectInterpolations(
            int start,
            int end,
            ref List<InterpolationSyntax>? destination)
        {
            var position = start;
            while (position < end)
            {
                if (_source[position] != (byte)'{')
                {
                    position++;
                    continue;
                }

                if (position + 1 < end && _source[position + 1] == (byte)'{')
                {
                    position += 2;
                    continue;
                }

                if (TryParseInterpolation(position, end, out var interpolation))
                {
                    (destination ??= []).Add(interpolation);
                    position = interpolation.Span.End;
                    continue;
                }

                position++;
            }
        }

        private bool TryParseInterpolation(
            int start,
            int end,
            out InterpolationSyntax interpolation)
        {
            var position = start + 1;
            if (!TryReadIdentifier(ref position, end, out _))
            {
                interpolation = null!;
                return false;
            }

            while (position < end && _source[position] == (byte)'.')
            {
                position++;
                if (!TryReadIdentifier(ref position, end, out _))
                {
                    interpolation = null!;
                    return false;
                }
            }

            if (position >= end || _source[position] != (byte)'}')
            {
                interpolation = null!;
                return false;
            }

            var close = position;
            position = start + 1;
            var path = new List<TextSpan>();
            TryReadIdentifier(ref position, close, out var segment);
            path.Add(segment);
            while (position < close)
            {
                position++;
                TryReadIdentifier(ref position, close, out segment);
                path.Add(segment);
            }

            interpolation = new InterpolationSyntax(
                path.ToArray(),
                TextSpan.FromBounds(start, close + 1));
            return true;
        }

        private TypeSyntax? ParseOptionalType(TextSpan? span) =>
            span is { } type ? ParseType(type) : null;

        private TypeSyntax ParseType(TextSpan span)
        {
            var parser = new TypeParser(_source, span);
            if (parser.TryParse(out var type))
            {
                return type;
            }

            AddDiagnostic("Invalid type expression.", span);
            return new InvalidTypeSyntax(span);
        }

        private bool CanBePrimitiveBody(int lineIndex, int parentDepth)
        {
            var next = FindNextSyntaxLine(lineIndex + 1);
            return next == _lines.Length || IsTerminatingHeader(next, parentDepth);
        }

        private bool LooksLikeInlineValue(TextSpan span)
        {
            var text = _source.Slice(span.Start, span.Length);
            if (text.Length == 0)
            {
                return false;
            }

            return text[0] is (byte)'\'' or (byte)'@' or (byte)'[' or (byte)'-' or >= (byte)'0' and <= (byte)'9' ||
                   text.SequenceEqual("null"u8) ||
                   text.SequenceEqual("true"u8) ||
                   text.SequenceEqual("false"u8);
        }

        private bool IsCompleteEmptyArrayDocument()
        {
            var slice = GetSyntaxSlice(CurrentLine);
            if (!_source.Slice(slice.Start, slice.Length).SequenceEqual("[]"u8))
            {
                return false;
            }

            return FindNextSyntaxLine(_lineIndex + 1) == _lines.Length;
        }

        private static ArrayValueSyntax EmptyArray(TextSpan span) =>
            new(ArrayStyle.Bracketed, [], span);

        private bool IsTerminatingHeader(int lineIndex, int parentDepth) =>
            lineIndex < _lines.Length &&
            TryScanHeader(_lines[lineIndex], out var header) &&
            header.Depth <= parentDepth;

        private void SkipSyntaxTrivia()
        {
            while (!AtEnd && GetSyntaxSlice(CurrentLine).Length == 0)
            {
                _lineIndex++;
            }
        }

        private int FindNextSyntaxLine(int start)
        {
            while (start < _lines.Length && GetSyntaxSlice(_lines[start]).Length == 0)
            {
                start++;
            }

            return start;
        }

        private bool AtEnd => _lineIndex >= _lines.Length;

        private Line CurrentLine => _lines[_lineIndex];

        private TextSpan CurrentLineSpan => CurrentLine.Span;

        private int CurrentPosition => PositionOfLine(_lineIndex);

        private int PositionOfLine(int lineIndex) =>
            lineIndex < _lines.Length ? _lines[lineIndex].Start : _source.Length;

        private void AddDiagnostic(string message, TextSpan span) =>
            _diagnostics.Add(new SyntaxDiagnostic(message, span));

        private TextSpan GetSyntaxSlice(Line line)
        {
            var start = line.Start;
            var end = line.ContentEnd;
            while (start < end && IsHorizontalWhitespace(_source[start]))
            {
                start++;
            }

            var inString = false;
            for (var position = start; position < end; position++)
            {
                var current = _source[position];
                if (current == (byte)'\'')
                {
                    inString = !inString;
                }
                else if (!inString && current == (byte)'/' &&
                         position + 1 < end && _source[position + 1] == (byte)'/')
                {
                    end = position;
                    break;
                }
            }

            while (end > start && IsHorizontalWhitespace(_source[end - 1]))
            {
                end--;
            }

            return TextSpan.FromBounds(start, end);
        }

        private TextSpan TrimHorizontal(TextSpan span)
        {
            var start = span.Start;
            var end = span.End;
            while (start < end && IsHorizontalWhitespace(_source[start]))
            {
                start++;
            }

            while (end > start && IsHorizontalWhitespace(_source[end - 1]))
            {
                end--;
            }

            return TextSpan.FromBounds(start, end);
        }

        private bool TryScanHeader(Line line, out HeaderInfo header)
        {
            var slice = GetSyntaxSlice(line);
            var position = slice.Start;
            var end = slice.End;
            var depth = 0;

            while (position < end && _source[position] == (byte)'#')
            {
                depth++;
                position++;
            }

            if (depth == 0 ||
                (position < end && !IsHorizontalWhitespace(_source[position])))
            {
                header = default;
                return false;
            }

            SkipHorizontalWhitespace(ref position, end);
            if (position == end)
            {
                header = new HeaderInfo(depth, default, null, false, slice);
                return true;
            }

            if (_source[position] == (byte)':')
            {
                position++;
                var type = TrimHorizontal(TextSpan.FromBounds(position, end));
                if (type.IsEmpty || !IsValidType(type))
                {
                    header = default;
                    return false;
                }

                header = new HeaderInfo(depth, default, type, false, slice);
                return true;
            }

            if (!TryReadIdentifier(ref position, end, out var name))
            {
                header = default;
                return false;
            }

            SkipHorizontalWhitespace(ref position, end);
            if (position == end)
            {
                header = new HeaderInfo(depth, name, null, false, slice);
                return true;
            }

            if (_source.Slice(position, end - position).SequenceEqual("type"u8))
            {
                header = new HeaderInfo(depth, name, null, true, slice);
                return true;
            }

            if (_source[position] != (byte)':')
            {
                header = default;
                return false;
            }

            position++;
            var annotation = TrimHorizontal(TextSpan.FromBounds(position, end));
            if (annotation.IsEmpty || !IsValidType(annotation))
            {
                header = default;
                return false;
            }

            header = new HeaderInfo(depth, name, annotation, false, slice);
            return true;
        }

        private bool TryScanConciseProperty(Line line, out ConciseInfo concise)
        {
            var slice = GetSyntaxSlice(line);
            var position = slice.Start;
            var end = slice.End;

            if (!TryReadIdentifier(ref position, end, out var name))
            {
                concise = default;
                return false;
            }

            SkipHorizontalWhitespace(ref position, end);
            TextSpan? type = null;
            if (position < end && _source[position] == (byte)':')
            {
                position++;
                var equals = IndexOf((byte)'=', position, end);
                if (equals < 0)
                {
                    concise = default;
                    return false;
                }

                type = TrimHorizontal(TextSpan.FromBounds(position, equals));
                position = equals;
            }

            if (position >= end || _source[position] != (byte)'=')
            {
                concise = default;
                return false;
            }

            position++;
            var value = TrimHorizontal(TextSpan.FromBounds(position, end));
            concise = new ConciseInfo(name, type, value, slice);
            return true;
        }

        private bool TryScanRecordField(Line line, out RecordFieldInfo field)
        {
            var slice = GetSyntaxSlice(line);
            var position = slice.Start;
            var end = slice.End;

            if (!TryReadIdentifier(ref position, end, out var name))
            {
                field = default;
                return false;
            }

            SkipHorizontalWhitespace(ref position, end);
            if (position >= end || _source[position] != (byte)':')
            {
                field = default;
                return false;
            }

            position++;
            var equals = IndexOf((byte)'=', position, end);
            TextSpan type;
            TextSpan? defaultValue = null;
            if (equals < 0)
            {
                type = TrimHorizontal(TextSpan.FromBounds(position, end));
            }
            else
            {
                type = TrimHorizontal(TextSpan.FromBounds(position, equals));
                defaultValue = TrimHorizontal(TextSpan.FromBounds(equals + 1, end));
            }

            field = new RecordFieldInfo(name, type, defaultValue, slice);
            return true;
        }

        private bool TryScanListItem(Line line, out ListItemInfo item)
        {
            var slice = GetSyntaxSlice(line);
            var position = slice.Start;
            if (position >= slice.End || _source[position] != (byte)'-')
            {
                item = default;
                return false;
            }

            position++;
            if (position >= slice.End || !IsHorizontalWhitespace(_source[position]))
            {
                item = default;
                return false;
            }

            SkipHorizontalWhitespace(ref position, slice.End);
            item = new ListItemInfo(
                TextSpan.FromBounds(position, slice.End),
                slice);
            return true;
        }

        private bool IsValidType(TextSpan span)
        {
            var scanner = new TypeScanner(_source, span);
            return scanner.TryScan();
        }

        private int IndexOf(byte value, int start, int end)
        {
            var relative = _source.Slice(start, end - start).IndexOf(value);
            return relative < 0 ? -1 : start + relative;
        }

        private bool TryReadIdentifier(ref int position, int end, out TextSpan identifier) =>
            TryReadIdentifier(_source, ref position, end, out identifier);

        private static bool TryReadIdentifier(
            ReadOnlySpan<byte> source,
            ref int position,
            int end,
            out TextSpan identifier)
        {
            var start = position;
            if (position >= end || !IsIdentifierStart(source[position]))
            {
                identifier = default;
                return false;
            }

            position++;
            while (position < end && IsIdentifierPart(source[position]))
            {
                position++;
            }

            while (position < end && source[position] == (byte)'-')
            {
                // A segment after a hyphen may begin with a digit, so `gpt-5` and `claude-3` are one
                // identifier. Only the FIRST segment must start with a letter or underscore — an
                // identifier still cannot begin with a digit, which is what keeps `5` a number.
                //
                // This used to require IsIdentifierStart here, and the failure it produced was
                // silent rather than loud: `## gpt-5` stopped being a header at all, so the whole
                // scope beneath it was read as prose and every property in it was reported as
                // "part of the text above it". Model names are the obvious casualty — gpt-4o,
                // claude-3, o1-preview.
                if (position + 1 >= end || !IsIdentifierPart(source[position + 1]))
                {
                    break;
                }

                position += 2;
                while (position < end && IsIdentifierPart(source[position]))
                {
                    position++;
                }
            }

            identifier = TextSpan.FromBounds(start, position);
            return true;
        }

        private static bool TryClassifyNumber(ReadOnlySpan<byte> text, out LiteralKind kind)
        {
            var position = 0;
            if (position < text.Length && text[position] == (byte)'-')
            {
                position++;
            }

            var integerStart = position;
            while (position < text.Length && IsDigit(text[position]))
            {
                position++;
            }

            if (position == integerStart)
            {
                kind = default;
                return false;
            }

            var isFloat = false;
            if (position < text.Length && text[position] == (byte)'.')
            {
                isFloat = true;
                position++;
                var fractionStart = position;
                while (position < text.Length && IsDigit(text[position]))
                {
                    position++;
                }

                if (position == fractionStart)
                {
                    kind = default;
                    return false;
                }
            }

            if (position < text.Length && text[position] is (byte)'e' or (byte)'E')
            {
                isFloat = true;
                position++;
                if (position < text.Length && text[position] is (byte)'+' or (byte)'-')
                {
                    position++;
                }

                var exponentStart = position;
                while (position < text.Length && IsDigit(text[position]))
                {
                    position++;
                }

                if (position == exponentStart)
                {
                    kind = default;
                    return false;
                }
            }

            if (position != text.Length)
            {
                kind = default;
                return false;
            }

            kind = isFloat ? LiteralKind.Float : LiteralKind.Integer;
            return true;
        }

        private static void SkipHorizontalWhitespace(ref int position, int end, ReadOnlySpan<byte> source)
        {
            while (position < end && IsHorizontalWhitespace(source[position]))
            {
                position++;
            }
        }

        private void SkipHorizontalWhitespace(ref int position, int end) =>
            SkipHorizontalWhitespace(ref position, end, _source);

        private static int SkipHorizontalWhitespace(ReadOnlySpan<byte> source, int position)
        {
            while (position < source.Length && IsHorizontalWhitespace(source[position]))
            {
                position++;
            }

            return position;
        }

        private static bool StartsWith(ReadOnlySpan<byte> source, int position, byte first, byte second) =>
            position + 1 < source.Length &&
            source[position] == first &&
            source[position + 1] == second;

        private static bool IsHorizontalWhitespace(byte value) =>
            value is (byte)' ' or (byte)'\t';

        private static bool IsIdentifierStart(byte value) =>
            value is >= (byte)'A' and <= (byte)'Z' or
                >= (byte)'a' and <= (byte)'z' or
                (byte)'_';

        private static bool IsIdentifierPart(byte value) =>
            IsIdentifierStart(value) || IsDigit(value);

        private static bool IsDigit(byte value) => value is >= (byte)'0' and <= (byte)'9';

        private static bool HasUtf8Bom(ReadOnlySpan<byte> source) =>
            source.Length >= 3 &&
            source[0] == 0xef && source[1] == 0xbb && source[2] == 0xbf;

        private static Line[] ScanLines(
            ReadOnlySpan<byte> source,
            int start,
            List<SyntaxDiagnostic> diagnostics)
        {
            var lines = new List<Line>();
            var position = start;
            while (position < source.Length)
            {
                var lineStart = position;
                while (position < source.Length && source[position] != (byte)'\n')
                {
                    if (source[position] == (byte)'\r' &&
                        (position + 1 >= source.Length || source[position + 1] != (byte)'\n'))
                    {
                        diagnostics.Add(new SyntaxDiagnostic(
                            "A carriage return must be followed by a line feed.",
                            new TextSpan(position, 1)));
                    }

                    position++;
                }

                var contentEnd = position;
                if (contentEnd > lineStart && source[contentEnd - 1] == (byte)'\r')
                {
                    contentEnd--;
                }

                if (position < source.Length)
                {
                    position++;
                }

                lines.Add(new Line(lineStart, contentEnd, position));
            }

            return lines.ToArray();
        }

        private readonly record struct Line(int Start, int ContentEnd, int End)
        {
            public TextSpan Span => TextSpan.FromBounds(Start, ContentEnd);
        }

        private readonly record struct HeaderInfo(
            int Depth,
            TextSpan Name,
            TextSpan? Type,
            bool IsRecord,
            TextSpan Span)
        {
            public bool HasName => !Name.IsEmpty;
        }

        private readonly record struct ConciseInfo(
            TextSpan Name,
            TextSpan? Type,
            TextSpan Value,
            TextSpan Span);

        private readonly record struct RecordFieldInfo(
            TextSpan Name,
            TextSpan Type,
            TextSpan? Default,
            TextSpan Span);

        private readonly record struct ListItemInfo(TextSpan Value, TextSpan Span);

        /// <summary>Validates a type range during header lookahead without building nodes.</summary>
        private ref struct TypeScanner
        {
            private readonly ReadOnlySpan<byte> _source;
            private readonly int _end;
            private int _position;

            public TypeScanner(ReadOnlySpan<byte> source, TextSpan span)
            {
                _source = source;
                _position = span.Start;
                _end = span.End;
            }

            public bool TryScan()
            {
                SkipWhitespace();
                return ScanUnion() && SkipRemainingWhitespace();
            }

            private bool ScanUnion()
            {
                if (!ScanOptional())
                {
                    return false;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (_position >= _end || _source[_position] != (byte)'|')
                    {
                        return true;
                    }

                    _position++;
                    SkipWhitespace();
                    if (!ScanOptional())
                    {
                        return false;
                    }
                }
            }

            private bool ScanOptional()
            {
                if (!ScanPrimary())
                {
                    return false;
                }

                SkipWhitespace();
                while (_position < _end && _source[_position] == (byte)'?')
                {
                    _position++;
                    SkipWhitespace();
                }

                return true;
            }

            private bool ScanPrimary()
            {
                SkipWhitespace();
                if (_position >= _end)
                {
                    return false;
                }

                if (_source[_position] != (byte)'[')
                {
                    return TryReadIdentifier(_source, ref _position, _end, out _);
                }

                _position++;
                if (!ScanUnion())
                {
                    return false;
                }

                SkipWhitespace();
                if (_position >= _end || _source[_position] != (byte)']')
                {
                    return false;
                }

                _position++;
                return true;
            }

            private bool SkipRemainingWhitespace()
            {
                SkipWhitespace();
                return _position == _end;
            }

            private void SkipWhitespace() =>
                SkipHorizontalWhitespace(ref _position, _end, _source);
        }

        private ref struct TypeParser
        {
            private readonly ReadOnlySpan<byte> _source;
            private readonly int _end;
            private int _position;

            public TypeParser(ReadOnlySpan<byte> source, TextSpan span)
            {
                _source = source;
                _position = span.Start;
                _end = span.End;
            }

            public bool TryParse(out TypeSyntax type)
            {
                SkipWhitespace();
                if (!TryParseUnion(out type))
                {
                    return false;
                }

                SkipWhitespace();
                return _position == _end;
            }

            private bool TryParseUnion(out TypeSyntax type)
            {
                if (!TryParseOptional(out type))
                {
                    return false;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (_position >= _end || _source[_position] != (byte)'|')
                    {
                        return true;
                    }

                    _position++;
                    SkipWhitespace();
                    if (!TryParseOptional(out var right))
                    {
                        return false;
                    }

                    type = new UnionTypeSyntax(
                        type,
                        right,
                        TextSpan.FromBounds(type.Span.Start, right.Span.End));
                }
            }

            private bool TryParseOptional(out TypeSyntax type)
            {
                if (!TryParsePrimary(out type))
                {
                    return false;
                }

                SkipWhitespace();
                while (_position < _end && _source[_position] == (byte)'?')
                {
                    var start = type.Span.Start;
                    _position++;
                    type = new OptionalTypeSyntax(
                        type,
                        TextSpan.FromBounds(start, _position));
                    SkipWhitespace();
                }

                return true;
            }

            private bool TryParsePrimary(out TypeSyntax type)
            {
                SkipWhitespace();
                if (_position >= _end)
                {
                    type = null!;
                    return false;
                }

                if (_source[_position] == (byte)'[')
                {
                    var start = _position++;
                    if (!TryParseUnion(out var element))
                    {
                        type = null!;
                        return false;
                    }

                    SkipWhitespace();
                    if (_position >= _end || _source[_position] != (byte)']')
                    {
                        type = null!;
                        return false;
                    }

                    _position++;
                    type = new ListTypeSyntax(
                        element,
                        TextSpan.FromBounds(start, _position));
                    return true;
                }

                if (!TryReadIdentifier(_source, ref _position, _end, out var name))
                {
                    type = null!;
                    return false;
                }

                type = new NameTypeSyntax(name, name);
                return true;
            }

            private void SkipWhitespace() =>
                SkipHorizontalWhitespace(ref _position, _end, _source);
        }
    }
}
