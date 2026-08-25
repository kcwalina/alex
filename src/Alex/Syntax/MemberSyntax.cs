namespace ViaMochi.Alex.Syntax;

public enum PropertyStyle
{
    Concise,
    Hash,
}

public sealed record PropertySyntax(
    TextSpan Name,
    TypeSyntax? Type,
    ValueSyntax Value,
    PropertyStyle Style,
    int Depth,
    TextSpan Span) : ObjectMemberSyntax(Span);

public sealed record RecordFieldSyntax(
    TextSpan Name,
    TypeSyntax Type,
    ValueSyntax? Default,
    TextSpan Span) : SyntaxNode(Span);

public sealed record RecordDeclarationSyntax(
    TextSpan Name,
    IReadOnlyList<RecordFieldSyntax> Fields,
    int Depth,
    TextSpan Span) : ObjectMemberSyntax(Span);
