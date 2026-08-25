namespace ViaMochi.Alex.Syntax;

public sealed record SyntaxDiagnostic(string Message, TextSpan Span);

public sealed class SyntaxTree
{
    internal SyntaxTree(
        Utf8SourceText source,
        DocumentSyntax root,
        IReadOnlyList<SyntaxDiagnostic> diagnostics)
    {
        Source = source;
        Root = root;
        Diagnostics = diagnostics;
    }

    public Utf8SourceText Source { get; }

    public DocumentSyntax Root { get; }

    public IReadOnlyList<SyntaxDiagnostic> Diagnostics { get; }

    public bool HasErrors => Diagnostics.Count != 0;
}
