namespace ViaMochi.Alex.Syntax;

public abstract record SyntaxNode(TextSpan Span);

public sealed record DocumentSyntax(ValueSyntax Root, TextSpan Span) : SyntaxNode(Span);

public abstract record ValueSyntax(TextSpan Span) : SyntaxNode(Span);

public abstract record ObjectMemberSyntax(TextSpan Span) : SyntaxNode(Span);

public abstract record TypeSyntax(TextSpan Span) : SyntaxNode(Span);
