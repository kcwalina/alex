using System.Text;
using ViaMochi.Alex.Parsing;
using ViaMochi.Alex.Syntax;
using Xunit;

namespace Alex.Tests;

/// <summary>
/// What the parser produces, shape by shape.
/// </summary>
/// <remarks>
/// These were ten cases in a hand-rolled <c>Program.cs</c> that reported the first failure per case and
/// stopped. They are the same ten assertions, in a runner that reports every failure, runs from
/// <c>dotnet test</c>, and can be filtered — which matters now that two products bind configuration
/// through this parser.
/// </remarks>
public class SyntaxTests
{
    [Fact]
    public void An_empty_document_is_an_empty_object()
    {
        SyntaxTree tree = Parse("");
        NoErrors(tree);
        ObjectValueSyntax root = Assert.IsType<ObjectValueSyntax>(tree.Root.Root);
        Assert.Empty(root.Members);
    }

    [Fact]
    public void Empty_brackets_are_an_empty_array()
    {
        SyntaxTree tree = Parse("[]");
        NoErrors(tree);
        ArrayValueSyntax array = Assert.IsType<ArrayValueSyntax>(tree.Root.Root);
        Assert.Equal(ArrayStyle.Bracketed, array.Style);
        Assert.Empty(array.Elements);
    }

    [Fact]
    public void Concise_properties_carry_their_literal_kinds()
    {
        SyntaxTree tree = Parse("""
            name = 'Aléx'
            enabled = true
            attempts: int = 3
            ratio = 0.75
            missing = null
            tags = []
            """);
        NoErrors(tree);

        ObjectValueSyntax root = Assert.IsType<ObjectValueSyntax>(tree.Root.Root);
        Assert.Equal(6, root.Members.Count);

        PropertySyntax name = Assert.IsType<PropertySyntax>(root.Members[0]);
        Assert.Equal("name", Text(tree, name.Name));
        Assert.Equal(PropertyStyle.Concise, name.Style);
        Assert.IsType<StringValueSyntax>(name.Value);

        Assert.Equal(LiteralKind.Boolean, Literal(root, 1).Kind);
        Assert.Equal("int", Text(tree, Assert.IsType<NameTypeSyntax>(
            Assert.IsType<PropertySyntax>(root.Members[2]).Type!).Name));
        Assert.Equal(LiteralKind.Float, Literal(root, 3).Kind);
        Assert.Equal(LiteralKind.Null, Literal(root, 4).Kind);
        Assert.Equal(ArrayStyle.Bracketed, Assert.IsType<ArrayValueSyntax>(
            Assert.IsType<PropertySyntax>(root.Members[5]).Value).Style);
    }

    [Fact]
    public void Hash_levels_nest_objects()
    {
        SyntaxTree tree = Parse("""
            # project
            name = 'alex'

            ## build
            configuration = 'release'

            ### output
            directory = 'artifacts'

            # stable
            true
            """);
        NoErrors(tree);

        ObjectValueSyntax root = Assert.IsType<ObjectValueSyntax>(tree.Root.Root);
        Assert.Equal(2, root.Members.Count);

        ObjectValueSyntax project = Assert.IsType<ObjectValueSyntax>(
            Assert.IsType<PropertySyntax>(root.Members[0]).Value);
        Assert.Equal(2, project.Members.Count);

        ObjectValueSyntax build = Assert.IsType<ObjectValueSyntax>(
            Assert.IsType<PropertySyntax>(project.Members[1]).Value);
        ObjectValueSyntax output = Assert.IsType<ObjectValueSyntax>(
            Assert.IsType<PropertySyntax>(build.Members[1]).Value);

        Assert.Equal("directory", Text(tree, Assert.IsType<PropertySyntax>(output.Members[0]).Name));
        Assert.Equal(LiteralKind.Boolean, Literal(root, 1).Kind);
    }

    [Fact]
    public void Dashes_make_a_direct_array()
    {
        SyntaxTree tree = Parse("""
            - 'Ada'
            - false
            - @person.name
            - []
            """);
        NoErrors(tree);

        ArrayValueSyntax root = Assert.IsType<ArrayValueSyntax>(tree.Root.Root);
        Assert.Equal(ArrayStyle.List, root.Style);
        Assert.Equal(4, root.Elements.Count);
        Assert.IsType<StringValueSyntax>(root.Elements[0].Value);
        Assert.IsType<LiteralValueSyntax>(root.Elements[1].Value);

        ReferenceValueSyntax reference = Assert.IsType<ReferenceValueSyntax>(root.Elements[2].Value);
        Assert.Equal(2, reference.Path.Count);
        Assert.Equal("person", Text(tree, reference.Path[0]));
        Assert.IsType<ArrayValueSyntax>(root.Elements[3].Value);
    }

    [Fact]
    public void List_applications_preserve_positional_and_named_arguments()
    {
        SyntaxTree tree = Parse("""
            # permissions
            - add './tests' 'write' 'deny'
            - add path = './generated' access = 'write' decision = 'deny'
            """);
        NoErrors(tree);

        ObjectValueSyntax root = Assert.IsType<ObjectValueSyntax>(tree.Root.Root);
        ArrayValueSyntax permissions = Assert.IsType<ArrayValueSyntax>(
            Assert.IsType<PropertySyntax>(root.Members[0]).Value);

        ApplicationValueSyntax positionalDecision = Assert.IsType<ApplicationValueSyntax>(
            permissions.Elements[0].Value);
        Assert.Null(positionalDecision.Argument.Name);
        Assert.Equal("deny", Text(tree,
            Assert.IsType<StringValueSyntax>(positionalDecision.Argument.Value).Content));
        ApplicationValueSyntax positionalAccess = Assert.IsType<ApplicationValueSyntax>(
            positionalDecision.Function);
        ApplicationValueSyntax positionalPath = Assert.IsType<ApplicationValueSyntax>(
            positionalAccess.Function);
        Assert.Equal("add", Text(tree,
            Assert.IsType<IdentifierValueSyntax>(positionalPath.Function).Path[0]));

        ApplicationValueSyntax namedDecision = Assert.IsType<ApplicationValueSyntax>(
            permissions.Elements[1].Value);
        Assert.Equal("decision", Text(tree, namedDecision.Argument.Name!.Value));
        ApplicationValueSyntax namedAccess = Assert.IsType<ApplicationValueSyntax>(namedDecision.Function);
        Assert.Equal("access", Text(tree, namedAccess.Argument.Name!.Value));
        ApplicationValueSyntax namedPath = Assert.IsType<ApplicationValueSyntax>(namedAccess.Function);
        Assert.Equal("path", Text(tree, namedPath.Argument.Name!.Value));
        Assert.Equal("add", Text(tree,
            Assert.IsType<IdentifierValueSyntax>(namedPath.Function).Path[0]));
    }

    [Fact]
    public void Repeated_headers_make_an_array_of_anonymous_objects()
    {
        SyntaxTree tree = Parse("""
            # people

            ## : person
            name = 'Ada'

            ## contact
            city = 'London'

            ##
            name = 'Grace'

            ## contact
            city = 'New York'
            """);
        NoErrors(tree);

        ObjectValueSyntax root = Assert.IsType<ObjectValueSyntax>(tree.Root.Root);
        ArrayValueSyntax people = Assert.IsType<ArrayValueSyntax>(
            Assert.IsType<PropertySyntax>(root.Members[0]).Value);

        Assert.Equal(ArrayStyle.AnonymousObjects, people.Style);
        Assert.Equal(2, people.Elements.Count);
        Assert.Equal("person", Text(tree, Assert.IsType<NameTypeSyntax>(people.Elements[0].Type!).Name));

        ObjectValueSyntax ada = Assert.IsType<ObjectValueSyntax>(people.Elements[0].Value);
        Assert.Equal(2, ada.Members.Count);
        Assert.Equal("contact", Text(tree, Assert.IsType<PropertySyntax>(ada.Members[1]).Name));
        Assert.Equal(2, Assert.IsType<ObjectValueSyntax>(people.Elements[1].Value).Members.Count);
    }

    [Fact]
    public void Text_bodies_record_their_interpolations_and_escapes()
    {
        SyntaxTree tree = Parse("""
            project-name = 'Aléx'

            # summary
            Project {project-name} uses {{braces}}.
              \# this leading hash is text
              // this entire line is a text comment
            ### this deeper header remains in the text

            # status
            'ready {project-name}'
            """);
        NoErrors(tree);

        ObjectValueSyntax root = Assert.IsType<ObjectValueSyntax>(tree.Root.Root);
        TextValueSyntax summary = Assert.IsType<TextValueSyntax>(
            Assert.IsType<PropertySyntax>(root.Members[1]).Value);

        Assert.Single(summary.Interpolations);
        Assert.Equal("project-name", Text(tree, summary.Interpolations[0].Path[0]));
        Assert.Single(summary.EscapedLeadingHashes);
        Assert.Equal("\\#", Text(tree, summary.EscapedLeadingHashes[0]));

        StringValueSyntax status = Assert.IsType<StringValueSyntax>(
            Assert.IsType<PropertySyntax>(root.Members[2]).Value);
        Assert.Single(status.Interpolations);
    }

    [Fact]
    public void Record_declarations_carry_field_types_and_defaults()
    {
        SyntaxTree tree = Parse("""
            # review type
            approved: bool
            diagnostics: [text]
            result: text? = ''
            outcome: ok | error
            tags: [text] = []
            """);
        NoErrors(tree);

        ObjectValueSyntax root = Assert.IsType<ObjectValueSyntax>(tree.Root.Root);
        RecordDeclarationSyntax declaration = Assert.IsType<RecordDeclarationSyntax>(root.Members[0]);

        Assert.Equal("review", Text(tree, declaration.Name));
        Assert.Equal(5, declaration.Fields.Count);
        Assert.IsType<ListTypeSyntax>(declaration.Fields[1].Type);
        Assert.IsType<OptionalTypeSyntax>(declaration.Fields[2].Type);
        Assert.IsType<StringValueSyntax>(declaration.Fields[2].Default!);
        Assert.IsType<UnionTypeSyntax>(declaration.Fields[3].Type);
        Assert.IsType<ArrayValueSyntax>(declaration.Fields[4].Default!);
    }

    [Fact]
    public void References_keep_their_dotted_path()
    {
        SyntaxTree tree = Parse("""
            # first
            next = @second

            # second
            previous = @first
            """);
        NoErrors(tree);

        ObjectValueSyntax root = Assert.IsType<ObjectValueSyntax>(tree.Root.Root);
        ObjectValueSyntax first = Assert.IsType<ObjectValueSyntax>(
            Assert.IsType<PropertySyntax>(root.Members[0]).Value);
        ReferenceValueSyntax reference = Assert.IsType<ReferenceValueSyntax>(
            Assert.IsType<PropertySyntax>(first.Members[0]).Value);

        Assert.Equal("second", Text(tree, reference.Path[0]));
    }

    [Fact]
    public void Comments_are_stripped_but_not_inside_strings()
    {
        SyntaxTree tree = Parse("// heading\r\nname = 'a//b' // trailing\r\nenabled = true\r\n");
        NoErrors(tree);

        ObjectValueSyntax root = Assert.IsType<ObjectValueSyntax>(tree.Root.Root);
        Assert.Equal(2, root.Members.Count);
        Assert.Equal("a//b", Text(tree, Assert.IsType<StringValueSyntax>(
            Assert.IsType<PropertySyntax>(root.Members[0]).Value).Content));
    }

    [Fact]
    public void Bare_inline_text_is_a_syntax_error()
    {
        SyntaxTree tree = Parse("name = bare\n");
        Assert.True(tree.HasErrors);
        Assert.IsType<InvalidValueSyntax>(Assert.IsType<PropertySyntax>(
            Assert.IsType<ObjectValueSyntax>(tree.Root.Root).Members[0]).Value);
    }

    [Fact]
    public void A_skipped_hash_level_is_a_syntax_error()
    {
        Assert.True(Parse("# root\n### skipped\ntext\n").HasErrors);
    }

    [Fact]
    public void Invalid_utf8_is_a_syntax_error()
    {
        Assert.True(AlexParser.Parse(new byte[] { 0xff }).HasErrors);
    }

    internal static SyntaxTree Parse(string source) => AlexParser.Parse(Encoding.UTF8.GetBytes(source));

    static string Text(SyntaxTree tree, TextSpan span) => tree.Source.GetString(span);

    static LiteralValueSyntax Literal(ObjectValueSyntax root, int index) =>
        Assert.IsType<LiteralValueSyntax>(Assert.IsType<PropertySyntax>(root.Members[index]).Value);

    static void NoErrors(SyntaxTree tree)
    {
        if (!tree.HasErrors) return;

        List<string> messages = new();
        foreach (SyntaxDiagnostic diagnostic in tree.Diagnostics)
            messages.Add($"{diagnostic.Message} at {diagnostic.Span.Start}");

        Assert.Fail(string.Join(", ", messages));
    }
}
