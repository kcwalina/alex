using ViaMochi.Alex.Syntax;

namespace ViaMochi.Alex.Model;

/// <summary>
/// A type as written in the source, resolved into something that can actually be checked.
/// </summary>
/// <remarks>
/// <para>The parser produces <see cref="TypeSyntax"/> and then nobody looks at it — every annotation
/// in every Alex document written so far has been decoration. This is the model that gives them
/// meaning, so that <c>attempts: int = 'not a number'</c> becomes an error instead of a value the
/// consumer discovers is a string at the worst possible moment.</para>
/// </remarks>
public abstract class AlexType
{
    private protected AlexType(TextSpan span) => Span = span;

    public TextSpan Span { get; }

    /// <summary>How the type reads back, for a diagnostic a person has to act on.</summary>
    public abstract override string ToString();

    /// <summary>Whether a bound value satisfies this type.</summary>
    /// <remarks>
    /// Unknown named types answer <c>true</c>: a name this binder does not recognise is either a
    /// schema it could not resolve — already reported once, and reporting it again per value would
    /// bury the real message — or a domain type the consumer knows about and this layer does not.
    /// Guessing wrong in the strict direction would reject valid documents.
    /// </remarks>
    public abstract bool Accepts(AlexValue value);
}

/// <summary>A named type: one of the built-ins, or a record schema declared in the document.</summary>
public sealed class AlexNamedType : AlexType
{
    public AlexNamedType(string name, AlexSchema? schema, TextSpan span) : base(span)
    {
        Name = name;
        Schema = schema;
    }

    public string Name { get; }

    /// <summary>The declaration this name resolved to, when it named a record schema.</summary>
    public AlexSchema? Schema { get; }

    public override string ToString() => Name;

    public override bool Accepts(AlexValue value)
    {
        if (value is AlexNull) return false;

        // The built-in vocabulary from the specification. Anything else is a schema name (checked
        // structurally below) or a domain type this layer knows nothing about.
        switch (Name)
        {
            case "text": return value is AlexText or AlexString;
            case "string": return value is AlexString;
            case "bool": return value is AlexBoolean;
            case "int": return value is AlexInteger;
            case "float": return value is AlexFloat or AlexInteger;
            case "number": return value is AlexFloat or AlexInteger;
        }

        // A schema name accepts an object. Field-by-field checking happens in the binder, which can
        // report which field was wrong; answering true/false here could only say "no".
        if (Schema is not null) return value is AlexObject;

        return true;
    }
}

/// <summary>A list of some element type, written <c>[T]</c>.</summary>
public sealed class AlexListType : AlexType
{
    public AlexListType(AlexType elementType, TextSpan span) : base(span) => ElementType = elementType;

    public AlexType ElementType { get; }

    public override string ToString() => "[" + ElementType + "]";

    public override bool Accepts(AlexValue value) => value is AlexArray;
}

/// <summary>An optional type, written <c>T?</c> — the one type null satisfies.</summary>
public sealed class AlexOptionalType : AlexType
{
    public AlexOptionalType(AlexType underlyingType, TextSpan span) : base(span) =>
        UnderlyingType = underlyingType;

    public AlexType UnderlyingType { get; }

    public override string ToString() => UnderlyingType + "?";

    public override bool Accepts(AlexValue value) => value is AlexNull || UnderlyingType.Accepts(value);
}

/// <summary>Either of two types, written <c>A | B</c>.</summary>
public sealed class AlexUnionType : AlexType
{
    public AlexUnionType(AlexType left, AlexType right, TextSpan span) : base(span)
    {
        Left = left;
        Right = right;
    }

    public AlexType Left { get; }

    public AlexType Right { get; }

    public override string ToString() => Left + " | " + Right;

    public override bool Accepts(AlexValue value) => Left.Accepts(value) || Right.Accepts(value);
}

/// <summary>A type the parser could not read. Accepts everything, so one bad annotation costs one error.</summary>
public sealed class AlexInvalidType : AlexType
{
    public AlexInvalidType(TextSpan span) : base(span) { }

    public override string ToString() => "?";

    public override bool Accepts(AlexValue value) => true;
}
