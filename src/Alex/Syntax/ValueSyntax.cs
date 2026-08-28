namespace ViaMochi.Alex.Syntax;

public enum LiteralKind
{
    Null,
    Boolean,
    Integer,
    Float,
}

public enum ArrayStyle
{
    Bracketed,
    List,
    AnonymousObjects,
}

public sealed record EmptyValueSyntax(TextSpan Span) : ValueSyntax(Span);

public sealed record InvalidValueSyntax(TextSpan Span) : ValueSyntax(Span);

public sealed record LiteralValueSyntax(LiteralKind Kind, TextSpan Span) : ValueSyntax(Span);

public sealed record InterpolationSyntax(
    IReadOnlyList<TextSpan> Path,
    TextSpan Span) : SyntaxNode(Span);

public sealed record StringValueSyntax(
    TextSpan Content,
    IReadOnlyList<InterpolationSyntax> Interpolations,
    TextSpan Span) : ValueSyntax(Span);

public sealed record TextValueSyntax(
    IReadOnlyList<InterpolationSyntax> Interpolations,
    IReadOnlyList<TextSpan> EscapedLeadingHashes,
    TextSpan Span) : ValueSyntax(Span);

public sealed record ReferenceValueSyntax(
    IReadOnlyList<TextSpan> Path,
    TextSpan Span) : ValueSyntax(Span);

/// <summary>A lexical name used in an expression, retained without resolving it.</summary>
public sealed record IdentifierValueSyntax(
    IReadOnlyList<TextSpan> Path,
    TextSpan Span) : ValueSyntax(Span);

/// <summary>One positional or named argument in an application expression.</summary>
public sealed record ApplicationArgumentSyntax(
    TextSpan? Name,
    ValueSyntax Value,
    TextSpan Span) : SyntaxNode(Span);

/// <summary>
/// A single left-associated application step. For example, <c>add path access</c> is represented as
/// <c>((add path) access)</c>, without assigning any meaning to <c>add</c>.
/// </summary>
public sealed record ApplicationValueSyntax(
    ValueSyntax Function,
    ApplicationArgumentSyntax Argument,
    TextSpan Span) : ValueSyntax(Span);

public sealed record ObjectValueSyntax(
    IReadOnlyList<ObjectMemberSyntax> Members,
    TextSpan Span) : ValueSyntax(Span);

public sealed record ArrayElementSyntax(
    TypeSyntax? Type,
    ValueSyntax Value,
    TextSpan Span) : SyntaxNode(Span);

public sealed record ArrayValueSyntax(
    ArrayStyle Style,
    IReadOnlyList<ArrayElementSyntax> Elements,
    TextSpan Span) : ValueSyntax(Span);
