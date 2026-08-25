using System.Text;
using ViaMochi.Alex.Parsing;
using ViaMochi.Alex.Syntax;

var tests = new (string Name, Action Body)[]
{
    ("empty document", EmptyDocument),
    ("concise properties", ConciseProperties),
    ("nested objects", NestedObjects),
    ("direct arrays", DirectArrays),
    ("anonymous object arrays", AnonymousObjectArrays),
    ("text and interpolation", TextAndInterpolation),
    ("record schemas and types", RecordSchemasAndTypes),
    ("references", References),
    ("comments and CRLF", CommentsAndCrLf),
    ("syntax diagnostics", SyntaxDiagnostics),
};

var failures = 0;
foreach (var test in tests)
{
    try
    {
        test.Body();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {test.Name}: {exception.Message}");
    }
}

return failures == 0 ? 0 : 1;

static void EmptyDocument()
{
    var tree = Parse("");
    NoErrors(tree);
    var root = Is<ObjectValueSyntax>(tree.Root.Root);
    Equal(0, root.Members.Count);

    tree = Parse("[]");
    NoErrors(tree);
    var array = Is<ArrayValueSyntax>(tree.Root.Root);
    Equal(ArrayStyle.Bracketed, array.Style);
    Equal(0, array.Elements.Count);
}

static void ConciseProperties()
{
    var tree = Parse("""
        name = 'Aléx'
        enabled = true
        attempts: int = 3
        ratio = 0.75
        missing = null
        tags = []
        """);
    NoErrors(tree);

    var root = Is<ObjectValueSyntax>(tree.Root.Root);
    Equal(6, root.Members.Count);
    var name = Is<PropertySyntax>(root.Members[0]);
    Equal("name", Text(tree, name.Name));
    Equal(PropertyStyle.Concise, name.Style);
    Is<StringValueSyntax>(name.Value);
    Equal(LiteralKind.Boolean, Is<LiteralValueSyntax>(
        Is<PropertySyntax>(root.Members[1]).Value).Kind);
    Equal("int", Text(tree, Is<NameTypeSyntax>(
        Is<PropertySyntax>(root.Members[2]).Type!).Name));
    Equal(LiteralKind.Float, Is<LiteralValueSyntax>(
        Is<PropertySyntax>(root.Members[3]).Value).Kind);
    Equal(LiteralKind.Null, Is<LiteralValueSyntax>(
        Is<PropertySyntax>(root.Members[4]).Value).Kind);
    Equal(ArrayStyle.Bracketed, Is<ArrayValueSyntax>(
        Is<PropertySyntax>(root.Members[5]).Value).Style);
}

static void NestedObjects()
{
    var tree = Parse("""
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

    var root = Is<ObjectValueSyntax>(tree.Root.Root);
    Equal(2, root.Members.Count);
    var project = Is<ObjectValueSyntax>(Is<PropertySyntax>(root.Members[0]).Value);
    Equal(2, project.Members.Count);
    var build = Is<ObjectValueSyntax>(Is<PropertySyntax>(project.Members[1]).Value);
    var output = Is<ObjectValueSyntax>(Is<PropertySyntax>(build.Members[1]).Value);
    Equal("directory", Text(tree, Is<PropertySyntax>(output.Members[0]).Name));
    Equal(LiteralKind.Boolean,
        Is<LiteralValueSyntax>(Is<PropertySyntax>(root.Members[1]).Value).Kind);
}

static void DirectArrays()
{
    var tree = Parse("""
        - 'Ada'
        - false
        - @person.name
        - []
        """);
    NoErrors(tree);

    var root = Is<ArrayValueSyntax>(tree.Root.Root);
    Equal(ArrayStyle.List, root.Style);
    Equal(4, root.Elements.Count);
    Is<StringValueSyntax>(root.Elements[0].Value);
    Is<LiteralValueSyntax>(root.Elements[1].Value);
    var reference = Is<ReferenceValueSyntax>(root.Elements[2].Value);
    Equal(2, reference.Path.Count);
    Equal("person", Text(tree, reference.Path[0]));
    Is<ArrayValueSyntax>(root.Elements[3].Value);
}

static void AnonymousObjectArrays()
{
    var tree = Parse("""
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

    var root = Is<ObjectValueSyntax>(tree.Root.Root);
    var people = Is<ArrayValueSyntax>(Is<PropertySyntax>(root.Members[0]).Value);
    Equal(ArrayStyle.AnonymousObjects, people.Style);
    Equal(2, people.Elements.Count);
    Equal("person", Text(tree, Is<NameTypeSyntax>(people.Elements[0].Type!).Name));

    var ada = Is<ObjectValueSyntax>(people.Elements[0].Value);
    Equal(2, ada.Members.Count);
    Equal("contact", Text(tree, Is<PropertySyntax>(ada.Members[1]).Name));
    var grace = Is<ObjectValueSyntax>(people.Elements[1].Value);
    Equal(2, grace.Members.Count);
}

static void TextAndInterpolation()
{
    var tree = Parse("""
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

    var root = Is<ObjectValueSyntax>(tree.Root.Root);
    var summary = Is<TextValueSyntax>(Is<PropertySyntax>(root.Members[1]).Value);
    Equal(1, summary.Interpolations.Count);
    Equal("project-name", Text(tree, summary.Interpolations[0].Path[0]));
    Equal(1, summary.EscapedLeadingHashes.Count);
    Equal("\\#", Text(tree, summary.EscapedLeadingHashes[0]));

    var status = Is<StringValueSyntax>(Is<PropertySyntax>(root.Members[2]).Value);
    Equal(1, status.Interpolations.Count);
}

static void RecordSchemasAndTypes()
{
    var tree = Parse("""
        # review type
        approved: bool
        diagnostics: [text]
        result: text? = ''
        outcome: ok | error
        tags: [text] = []
        """);
    NoErrors(tree);

    var root = Is<ObjectValueSyntax>(tree.Root.Root);
    var declaration = Is<RecordDeclarationSyntax>(root.Members[0]);
    Equal("review", Text(tree, declaration.Name));
    Equal(5, declaration.Fields.Count);
    Is<ListTypeSyntax>(declaration.Fields[1].Type);
    Is<OptionalTypeSyntax>(declaration.Fields[2].Type);
    Is<StringValueSyntax>(declaration.Fields[2].Default!);
    Is<UnionTypeSyntax>(declaration.Fields[3].Type);
    Is<ArrayValueSyntax>(declaration.Fields[4].Default!);
}

static void References()
{
    var tree = Parse("""
        # first
        next = @second

        # second
        previous = @first
        """);
    NoErrors(tree);

    var root = Is<ObjectValueSyntax>(tree.Root.Root);
    var first = Is<ObjectValueSyntax>(Is<PropertySyntax>(root.Members[0]).Value);
    var reference = Is<ReferenceValueSyntax>(Is<PropertySyntax>(first.Members[0]).Value);
    Equal("second", Text(tree, reference.Path[0]));
}

static void CommentsAndCrLf()
{
    var tree = Parse("// heading\r\nname = 'a//b' // trailing\r\nenabled = true\r\n");
    NoErrors(tree);
    var root = Is<ObjectValueSyntax>(tree.Root.Root);
    Equal(2, root.Members.Count);
    Equal("a//b", Text(tree, Is<StringValueSyntax>(
        Is<PropertySyntax>(root.Members[0]).Value).Content));
}

static void SyntaxDiagnostics()
{
    var tree = Parse("name = bare\n");
    True(tree.HasErrors, "Bare inline text must be rejected.");
    Is<InvalidValueSyntax>(Is<PropertySyntax>(
        Is<ObjectValueSyntax>(tree.Root.Root).Members[0]).Value);

    tree = Parse("# root\n### skipped\ntext\n");
    True(tree.HasErrors, "A skipped hash level must be rejected.");

    tree = AlexParser.Parse(new byte[] { 0xff });
    True(tree.HasErrors, "Invalid UTF-8 must be rejected.");
}

static SyntaxTree Parse(string source) => AlexParser.Parse(Encoding.UTF8.GetBytes(source));

static string Text(SyntaxTree tree, TextSpan span) => tree.Source.GetString(span);

static void NoErrors(SyntaxTree tree)
{
    if (!tree.HasErrors)
    {
        return;
    }

    throw new InvalidOperationException(string.Join(", ",
        tree.Diagnostics.Select(d => $"{d.Message} at {d.Span.Start}")));
}

static T Is<T>(object value)
{
    if (value is T result)
    {
        return result;
    }

    throw new InvalidOperationException($"Expected {typeof(T).Name}, got {value.GetType().Name}.");
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
    }
}

static void True(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
