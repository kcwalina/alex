namespace ViaMochi.Alex.Syntax;

public sealed record InvalidTypeSyntax(TextSpan Span) : TypeSyntax(Span);

public sealed record NameTypeSyntax(TextSpan Name, TextSpan Span) : TypeSyntax(Span);

public sealed record ListTypeSyntax(TypeSyntax ElementType, TextSpan Span) : TypeSyntax(Span);

public sealed record OptionalTypeSyntax(TypeSyntax UnderlyingType, TextSpan Span) : TypeSyntax(Span);

public sealed record UnionTypeSyntax(TypeSyntax Left, TypeSyntax Right, TextSpan Span) : TypeSyntax(Span);
