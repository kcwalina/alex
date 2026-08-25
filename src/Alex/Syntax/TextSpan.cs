namespace ViaMochi.Alex.Syntax;

/// <summary>A half-open range of bytes in a UTF-8 source document.</summary>
public readonly record struct TextSpan(int Start, int Length)
{
    public int End => Start + Length;

    public bool IsEmpty => Length == 0;

    public static TextSpan FromBounds(int start, int end) => new(start, end - start);
}
