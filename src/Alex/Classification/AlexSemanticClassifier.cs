using ViaMochi.Alex.Syntax;

namespace ViaMochi.Alex.Classification;

public enum AlexClassificationKind
{
    HeaderMarker,
    HeaderName,
    Property,
    Type,
    String,
    Number,
    Keyword,
    Variable,
    Operator,
    Punctuation,
    Comment,
}

public readonly record struct AlexClassification(TextSpan Span, AlexClassificationKind Kind);

/// <summary>Classifies Alex source from its parsed syntax tree for editor semantic highlighting.</summary>
public static class AlexSemanticClassifier
{
    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "if", "else", "for", "in", "while", "return", "fail", "parallel", "race", "const", "load",
    };

    public static IReadOnlyList<AlexClassification> Classify(SyntaxTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var classifier = new Classifier(tree);
        return classifier.Classify();
    }

    private sealed class Classifier(SyntaxTree tree)
    {
        private readonly ReadOnlyMemory<byte> _sourceMemory = tree.Source.Bytes;
        private readonly List<AlexClassification> _classifications = [];
        private readonly List<TextSpan> _textSpans = [];

        private ReadOnlySpan<byte> Source => _sourceMemory.Span;

        public IReadOnlyList<AlexClassification> Classify()
        {
            VisitValue(tree.Root.Root);
            ClassifyComments();
            _classifications.Sort(static (left, right) =>
            {
                var start = left.Span.Start.CompareTo(right.Span.Start);
                return start != 0 ? start : left.Span.Length.CompareTo(right.Span.Length);
            });
            return _classifications;
        }

        private void VisitMember(ObjectMemberSyntax member)
        {
            switch (member)
            {
                case PropertySyntax property:
                    if (property.Style == PropertyStyle.Hash)
                    {
                        AddHeader(property.Span.Start, property.Depth, property.Name);
                    }
                    else
                    {
                        Add(property.Name, AlexClassificationKind.Property);
                    }

                    if (property.Type is not null)
                    {
                        AddByteOnLine(property.Name.End, (byte)':', AlexClassificationKind.Operator);
                        VisitType(property.Type);
                    }

                    if (property.Style == PropertyStyle.Concise)
                    {
                        AddByteOnLine(property.Name.End, (byte)'=', AlexClassificationKind.Operator);
                    }

                    VisitValue(property.Value);
                    break;

                case RecordDeclarationSyntax record:
                    AddHeader(record.Span.Start, record.Depth, record.Name);
                    AddWordOnLine(record.Name.End, "type"u8, AlexClassificationKind.Keyword);
                    foreach (var field in record.Fields)
                    {
                        Add(field.Name, AlexClassificationKind.Property);
                        AddByteOnLine(field.Name.End, (byte)':', AlexClassificationKind.Operator);
                        VisitType(field.Type);
                        if (field.Default is not null)
                        {
                            AddByteOnLine(field.Type.Span.End, (byte)'=', AlexClassificationKind.Operator);
                            VisitValue(field.Default);
                        }
                    }

                    break;
            }
        }

        private void VisitValue(ValueSyntax value)
        {
            switch (value)
            {
                case ObjectValueSyntax obj:
                    foreach (var member in obj.Members)
                    {
                        VisitMember(member);
                    }

                    break;

                case ArrayValueSyntax array:
                    VisitArray(array);
                    break;

                case StringValueSyntax text:
                    Add(text.Span, AlexClassificationKind.String);
                    break;

                case TextValueSyntax text:
                    _textSpans.Add(text.Span);
                    foreach (var interpolation in text.Interpolations)
                    {
                        VisitInterpolation(interpolation);
                    }

                    break;

                case ReferenceValueSyntax reference:
                    Add(new TextSpan(reference.Span.Start, 1), AlexClassificationKind.Punctuation);
                    AddPath(reference.Path);
                    break;

                case IdentifierValueSyntax identifier:
                    foreach (var part in identifier.Path)
                    {
                        var kind = Keywords.Contains(tree.Source.GetString(part))
                            ? AlexClassificationKind.Keyword
                            : AlexClassificationKind.Variable;
                        Add(part, kind);
                    }

                    AddPathDots(identifier.Path);
                    break;

                case ApplicationValueSyntax application:
                    VisitValue(application.Function);
                    if (application.Argument.Name is { } name)
                    {
                        Add(name, AlexClassificationKind.Property);
                        AddByteBetween(name.End, application.Argument.Value.Span.Start, (byte)'=', AlexClassificationKind.Operator);
                    }

                    VisitValue(application.Argument.Value);
                    break;

                case LiteralValueSyntax literal:
                    Add(literal.Span, literal.Kind is LiteralKind.Integer or LiteralKind.Float
                        ? AlexClassificationKind.Number
                        : AlexClassificationKind.Keyword);
                    break;
            }
        }

        private void VisitArray(ArrayValueSyntax array)
        {
            if (array.Style == ArrayStyle.Bracketed && array.Span.Length >= 2)
            {
                Add(new TextSpan(array.Span.Start, 1), AlexClassificationKind.Punctuation);
                Add(new TextSpan(array.Span.End - 1, 1), AlexClassificationKind.Punctuation);
            }

            foreach (var element in array.Elements)
            {
                if (array.Style == ArrayStyle.List && ByteAt(element.Span.Start) == (byte)'-')
                {
                    Add(new TextSpan(element.Span.Start, 1), AlexClassificationKind.Punctuation);
                }
                else if (array.Style == ArrayStyle.AnonymousObjects)
                {
                    var depth = CountByte(element.Span.Start, (byte)'#');
                    if (depth > 0)
                    {
                        Add(new TextSpan(element.Span.Start, depth), AlexClassificationKind.HeaderMarker);
                    }
                }

                if (element.Type is not null)
                {
                    VisitType(element.Type);
                }

                VisitValue(element.Value);
            }
        }

        private void VisitType(TypeSyntax type)
        {
            switch (type)
            {
                case NameTypeSyntax name:
                    Add(name.Name, AlexClassificationKind.Type);
                    break;
                case ListTypeSyntax list:
                    Add(new TextSpan(list.Span.Start, 1), AlexClassificationKind.Punctuation);
                    VisitType(list.ElementType);
                    Add(new TextSpan(list.Span.End - 1, 1), AlexClassificationKind.Punctuation);
                    break;
                case OptionalTypeSyntax optional:
                    VisitType(optional.UnderlyingType);
                    Add(new TextSpan(optional.Span.End - 1, 1), AlexClassificationKind.Operator);
                    break;
                case UnionTypeSyntax union:
                    VisitType(union.Left);
                    AddByteBetween(union.Left.Span.End, union.Right.Span.Start, (byte)'|', AlexClassificationKind.Operator);
                    VisitType(union.Right);
                    break;
            }
        }

        private void VisitInterpolation(InterpolationSyntax interpolation)
        {
            Add(new TextSpan(interpolation.Span.Start, 1), AlexClassificationKind.Punctuation);
            AddPath(interpolation.Path);
            Add(new TextSpan(interpolation.Span.End - 1, 1), AlexClassificationKind.Punctuation);
        }

        private void AddHeader(int start, int depth, TextSpan name)
        {
            Add(new TextSpan(start, depth), AlexClassificationKind.HeaderMarker);
            Add(name, AlexClassificationKind.HeaderName);
        }

        private void AddPath(IReadOnlyList<TextSpan> path)
        {
            foreach (var part in path)
            {
                Add(part, AlexClassificationKind.Variable);
            }

            AddPathDots(path);
        }

        private void AddPathDots(IReadOnlyList<TextSpan> path)
        {
            for (var index = 1; index < path.Count; index++)
            {
                AddByteBetween(path[index - 1].End, path[index].Start, (byte)'.', AlexClassificationKind.Punctuation);
            }
        }

        private void ClassifyComments()
        {
            var position = 0;
            while (position < Source.Length)
            {
                var lineStart = position;
                while (position < Source.Length && Source[position] is not (byte)'\r' and not (byte)'\n')
                {
                    position++;
                }

                ClassifyCommentOnLine(lineStart, position);
                if (position < Source.Length && Source[position] == (byte)'\r')
                {
                    position++;
                }

                if (position < Source.Length && Source[position] == (byte)'\n')
                {
                    position++;
                }
            }
        }

        private void ClassifyCommentOnLine(int start, int end)
        {
            var textSpan = _textSpans.FirstOrDefault(span => start < span.End && end > span.Start);
            if (!textSpan.IsEmpty)
            {
                var first = start;
                while (first < end && Source[first] is (byte)' ' or (byte)'\t')
                {
                    first++;
                }

                if (first + 1 < end && Source[first] == (byte)'/' && Source[first + 1] == (byte)'/')
                {
                    Add(TextSpan.FromBounds(first, end), AlexClassificationKind.Comment);
                }

                return;
            }

            var inString = false;
            for (var index = start; index + 1 < end; index++)
            {
                if (Source[index] == (byte)'\\')
                {
                    index++;
                    continue;
                }

                if (Source[index] == (byte)'\'')
                {
                    inString = !inString;
                    continue;
                }

                if (!inString && Source[index] == (byte)'/' && Source[index + 1] == (byte)'/')
                {
                    Add(TextSpan.FromBounds(index, end), AlexClassificationKind.Comment);
                    return;
                }
            }
        }

        private void AddWordOnLine(int start, ReadOnlySpan<byte> word, AlexClassificationKind kind)
        {
            var end = LineEnd(start);
            var relative = Source[start..end].IndexOf(word);
            if (relative >= 0)
            {
                Add(new TextSpan(start + relative, word.Length), kind);
            }
        }

        private void AddByteOnLine(int start, byte value, AlexClassificationKind kind) =>
            AddByteBetween(start, LineEnd(start), value, kind);

        private void AddByteBetween(int start, int end, byte value, AlexClassificationKind kind)
        {
            if (start < 0 || end > Source.Length || start >= end)
            {
                return;
            }

            var relative = Source[start..end].IndexOf(value);
            if (relative >= 0)
            {
                Add(new TextSpan(start + relative, 1), kind);
            }
        }

        private int LineEnd(int start)
        {
            var end = start;
            while (end < Source.Length && Source[end] is not (byte)'\r' and not (byte)'\n')
            {
                end++;
            }

            return end;
        }

        private int CountByte(int start, byte value)
        {
            var count = 0;
            while (start + count < Source.Length && Source[start + count] == value)
            {
                count++;
            }

            return count;
        }

        private byte ByteAt(int position) => position >= 0 && position < Source.Length ? Source[position] : (byte)0;

        private void Add(TextSpan span, AlexClassificationKind kind)
        {
            if (!span.IsEmpty)
            {
                _classifications.Add(new AlexClassification(span, kind));
            }
        }
    }
}
