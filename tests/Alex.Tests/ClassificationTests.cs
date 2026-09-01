using System.Text;
using ViaMochi.Alex.Classification;
using ViaMochi.Alex.Parsing;
using ViaMochi.Alex.Syntax;
using Xunit;

namespace ViaMochi.Alex.Tests;

public sealed class ClassificationTests
{
    [Fact]
    public void Hash_scoped_prose_is_not_classified_as_code()
    {
        var tree = Parse("""
            # system-prompt
            You are a command-line coding agent.

            How to work:
            - Save prose for the final summary.
            - Check it (if present) before continuing.
            - Don't highlight in or for as keywords.
            {parallel-tool-instructions}

            # next
            true
            """);

        var classifications = AlexSemanticClassifier.Classify(tree);

        Assert.Contains(classifications, item =>
            item.Kind == AlexClassificationKind.HeaderMarker && Text(tree, item.Span) == "#");
        Assert.Contains(classifications, item =>
            item.Kind == AlexClassificationKind.HeaderName && Text(tree, item.Span) == "system-prompt");
        Assert.DoesNotContain(classifications, item =>
            item.Kind == AlexClassificationKind.Keyword &&
            Text(tree, item.Span) is "for" or "if" or "in");
        Assert.Contains(classifications, item =>
            item.Kind == AlexClassificationKind.Variable &&
            Text(tree, item.Span) == "parallel-tool-instructions");
    }

    [Fact]
    public void Parsed_list_expressions_are_classified_as_code()
    {
        var tree = Parse("""
            - for item in items
            - load 'next.alex'
            """);

        var classifications = AlexSemanticClassifier.Classify(tree);

        Assert.Contains(classifications, item =>
            item.Kind == AlexClassificationKind.Keyword && Text(tree, item.Span) == "for");
        Assert.Contains(classifications, item =>
            item.Kind == AlexClassificationKind.Keyword && Text(tree, item.Span) == "in");
        Assert.Contains(classifications, item =>
            item.Kind == AlexClassificationKind.Keyword && Text(tree, item.Span) == "load");
        Assert.Contains(classifications, item =>
            item.Kind == AlexClassificationKind.String && Text(tree, item.Span) == "'next.alex'");
    }

    [Fact]
    public void Comments_follow_parser_text_rules()
    {
        var tree = Parse("""
            // syntax comment
            # prompt
            Inline // remains text.
              // text comment
            """);

        var comments = AlexSemanticClassifier.Classify(tree)
            .Where(item => item.Kind == AlexClassificationKind.Comment)
            .Select(item => Text(tree, item.Span))
            .ToArray();

        Assert.Equal(["// syntax comment", "// text comment"], comments);
    }

    private static SyntaxTree Parse(string source) => AlexParser.Parse(Encoding.UTF8.GetBytes(source));

    private static string Text(SyntaxTree tree, TextSpan span) => tree.Source.GetString(span);
}
