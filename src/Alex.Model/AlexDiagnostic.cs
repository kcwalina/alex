using ViaMochi.Alex.Syntax;

namespace ViaMochi.Alex.Model;

/// <summary>How much a diagnostic matters.</summary>
public enum AlexSeverity
{
    /// <summary>Worth saying, but the document still binds and can be used.</summary>
    Warning,

    /// <summary>The document is not usable as written.</summary>
    Error,
}

/// <summary>
/// Something the binder found, and where in the source it is.
/// </summary>
/// <remarks>
/// <para>Carries a <see cref="TextSpan"/> rather than a line number because the parser works in byte
/// offsets and converting once, at the point of display, is cheaper and lossless. <see
/// cref="AlexDocument.Describe"/> turns one into <c>source(line,col): message</c> when a human has to
/// read it.</para>
/// </remarks>
public sealed record AlexDiagnostic(AlexSeverity Severity, string Message, TextSpan Span)
{
    public static AlexDiagnostic Error(string message, TextSpan span) =>
        new(AlexSeverity.Error, message, span);

    public static AlexDiagnostic Warning(string message, TextSpan span) =>
        new(AlexSeverity.Warning, message, span);
}
