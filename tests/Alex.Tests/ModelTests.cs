using System.Text;
using ViaMochi.Alex.Model;
using Xunit;

namespace Alex.Tests;

/// <summary>
/// The semantics the parser deliberately leaves alone.
/// </summary>
/// <remarks>
/// Each of these is a case that parses <b>clean</b> today: the whole point of the model layer is that a
/// document can be syntactically perfect and still mean something its author did not intend.
/// </remarks>
public class ModelTests
{
    // ── materialization ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Values_are_materialized_once_instead_of_being_spans()
    {
        AlexDocument document = Bind("""
            name = 'Aléx'
            enabled = true
            attempts = 3
            ratio = 0.75
            missing = null
            tags = []
            """);

        Assert.False(document.HasErrors);
        Assert.Equal("Aléx", Assert.IsType<AlexString>(document.Root.Value("name")).Value);
        Assert.True(Assert.IsType<AlexBoolean>(document.Root.Value("enabled")).Value);
        Assert.Equal(3, Assert.IsType<AlexInteger>(document.Root.Value("attempts")).Value);
        Assert.Equal(0.75, Assert.IsType<AlexFloat>(document.Root.Value("ratio")).Value);
        Assert.IsType<AlexNull>(document.Root.Value("missing"));
        Assert.Empty(Assert.IsType<AlexArray>(document.Root.Value("tags")));
    }

    [Fact]
    public void The_raw_utf8_stays_reachable()
    {
        AlexDocument document = Bind("name = 'Aléx'");
        AlexString name = Assert.IsType<AlexString>(document.Root.Value("name"));

        // Five bytes for four characters — the accented letter is two. A caller assembling a prompt
        // can write these straight out without going back through a string.
        Assert.Equal(5, name.Utf8.Length);
        Assert.Equal("Aléx", Encoding.UTF8.GetString(name.Utf8.Span));
    }

    [Fact]
    public void Property_order_is_preserved()
    {
        AlexDocument document = Bind("b = 1\na = 2\nc = 3");

        Assert.Equal("b", document.Root[0].Name);
        Assert.Equal("a", document.Root[1].Name);
        Assert.Equal("c", document.Root[2].Name);
    }

    [Fact]
    public void Applications_are_materialized_without_domain_interpretation()
    {
        AlexDocument document = Bind("""
            # permissions
            - add path = './tests' access = 'write' decision = 'deny'
            """);

        Assert.False(document.HasErrors);
        AlexArray permissions = Assert.IsType<AlexArray>(document.Root.Value("permissions"));
        AlexApplication decision = Assert.IsType<AlexApplication>(permissions[0]);
        Assert.Equal("decision", decision.Argument.Name);
        Assert.Equal("deny", Assert.IsType<AlexString>(decision.Argument.Value).Value);
        AlexApplication access = Assert.IsType<AlexApplication>(decision.Function);
        Assert.Equal("access", access.Argument.Name);
        AlexApplication path = Assert.IsType<AlexApplication>(access.Function);
        Assert.Equal("path", path.Argument.Name);
        Assert.Equal("add", Assert.IsType<AlexIdentifier>(path.Function).Name);
    }

    [Fact]
    public void Nested_headers_are_nested_objects()
    {
        AlexDocument document = Bind("""
            # project

            ## build
            configuration = 'release'
            """);

        AlexObject project = Assert.IsType<AlexObject>(document.Root.Value("project"));
        AlexObject build = Assert.IsType<AlexObject>(project.Value("build"));
        Assert.Equal("release", Assert.IsType<AlexString>(build.Value("configuration")).Value);
    }

    // ── name resolution ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void A_duplicate_property_is_an_error()
    {
        // Parses clean. Without this check the document quietly carries two values for one setting.
        AlexDocument document = Bind("model = 'first'\nmodel = 'second'");

        Assert.True(document.HasErrors);
        Assert.Contains("Duplicate property 'model'", document.DescribeAll());

        // The first one wins, so the value is at least deterministic.
        Assert.Equal("first", Assert.IsType<AlexString>(document.Root.Value("model")).Value);
    }

    // ── reference resolution ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void A_reference_resolves_to_its_target()
    {
        AlexDocument document = Bind("""
            # actions

            ## accept
            label = 'Accept'

            # primary
            action = @actions.accept
            """);

        Assert.False(document.HasErrors);

        AlexObject primary = Assert.IsType<AlexObject>(document.Root.Value("primary"));
        AlexReference reference = Assert.IsType<AlexReference>(primary.Value("action"));

        Assert.Equal("actions.accept", reference.Name);
        AlexObject target = Assert.IsType<AlexObject>(reference.Target);
        Assert.Equal("Accept", Assert.IsType<AlexString>(target.Value("label")).Value);
    }

    [Fact]
    public void A_reference_to_nothing_is_an_error()
    {
        AlexDocument document = Bind("""
            # actions

            ## accept
            label = 'Accept'

            # primary
            action = @actions.acept
            """);

        Assert.True(document.HasErrors);
        Assert.Contains("Nothing in this document is named 'actions.acept'", document.DescribeAll());
    }

    [Fact]
    public void A_reference_chain_resolves_through()
    {
        AlexDocument document = Bind("""
            target = 'here'
            first = @target
            second = @first
            """);

        Assert.False(document.HasErrors);
        AlexReference second = Assert.IsType<AlexReference>(document.Root.Value("second"));
        Assert.Equal("here", Assert.IsType<AlexString>(second.Target).Value);
    }

    // ── type checking ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void An_annotation_the_value_contradicts_is_an_error()
    {
        // The parser accepts this: types are parsed and discarded.
        AlexDocument document = Bind("attempts: int = 'not a number'");

        Assert.True(document.HasErrors);
        Assert.Contains("'attempts' is declared 'int' but is a string", document.DescribeAll());
    }

    [Fact]
    public void An_annotation_the_value_satisfies_binds_clean()
    {
        Assert.False(Bind("attempts: int = 3\nratio: number = 0.75\nready: bool = true").HasErrors);
    }

    [Fact]
    public void Only_an_optional_type_accepts_null()
    {
        Assert.False(Bind("result: text? = null").HasErrors);
        Assert.True(Bind("result: text = null").HasErrors);
    }

    [Fact]
    public void A_union_accepts_either_side()
    {
        Assert.False(Bind("value: int | string = 3").HasErrors);
        Assert.False(Bind("value: int | string = 'three'").HasErrors);
        Assert.True(Bind("value: int | bool = 'three'").HasErrors);
    }

    [Fact]
    public void A_list_element_of_the_wrong_type_names_its_position()
    {
        AlexDocument document = Bind("""
            # counts: [int]
            - 1
            - 'two'
            - 3
            """);

        Assert.True(document.HasErrors);
        Assert.Contains("Item 2 of 'counts' is declared 'int' but is a string", document.DescribeAll());
    }

    [Fact]
    public void A_schema_is_checked_field_by_field()
    {
        AlexDocument document = Bind("""
            # review type
            approved: bool
            summary: text

            # latest: review
            approved = 'yes'
            summary = 'looks fine'
            """);

        Assert.True(document.HasErrors);
        Assert.Contains("'review.approved' is declared 'bool' but is a string", document.DescribeAll());
    }

    [Fact]
    public void A_schema_field_with_no_default_is_required()
    {
        AlexDocument document = Bind("""
            # review type
            approved: bool
            summary: text

            # latest: review
            approved = true
            """);

        Assert.True(document.HasErrors);
        Assert.Contains("'review' requires a 'summary' field", document.DescribeAll());
    }

    [Fact]
    public void A_schema_field_with_a_default_may_be_omitted()
    {
        AlexDocument document = Bind("""
            # review type
            approved: bool
            summary: text = ''

            # latest: review
            approved = true
            """);

        Assert.False(document.HasErrors);
    }

    [Fact]
    public void A_field_the_schema_does_not_declare_is_a_warning_not_an_error()
    {
        AlexDocument document = Bind("""
            # review type
            approved: bool

            # latest: review
            approved = true
            notes = 'extra'
            """);

        // A warning: an unknown field is usually a typo, but a document carrying one is still usable
        // and refusing to start over it would be worse than saying so.
        Assert.False(document.HasErrors);
        Assert.Contains("'review' declares no 'notes' field", document.DescribeAll());
    }

    // ── the silent-absorption guard ──────────────────────────────────────────────────────────────

    [Fact]
    public void A_property_written_after_prose_is_reported()
    {
        // The worst failure a configuration format has: this parses clean, and 'max-turns' is part of
        // the paragraph above it. Nothing anywhere says the setting was ignored.
        AlexDocument document = Bind("""
            # instructions
            Answer briefly and cite your sources.
            max-turns = 40
            """);

        Assert.Contains("'max-turns = 40' is part of the text above it", document.DescribeAll());
    }

    [Fact]
    public void The_absorption_guard_is_a_warning_so_the_document_still_binds()
    {
        AlexDocument document = Bind("""
            # instructions
            Answer briefly.
            timeout = 30
            """);

        Assert.False(document.HasErrors);
        Assert.Contains("part of the text above it", document.DescribeAll());
    }

    [Theory]
    [InlineData("Compare with x == y before continuing.")]                 // a comparison, not a setting
    [InlineData("Let total = the sum of the parts.")]                      // two words on the left
    [InlineData("Solve 3 = x + 1 for x.")]                                 // arithmetic
    [InlineData("A trailing equals sign like this one: name =")]           // nothing on the right
    public void Prose_that_merely_contains_an_equals_sign_is_not_flagged(string line)
    {
        AlexDocument document = Bind("# instructions\nSome preamble.\n" + line + "\n");

        Assert.DoesNotContain("part of the text above it", document.DescribeAll());
    }

    [Fact]
    public void A_property_written_before_prose_is_a_property()
    {
        AlexDocument document = Bind("""
            # agent
            max-turns = 40

            ## instructions
            Answer briefly and cite your sources.
            """);

        Assert.False(document.HasErrors);
        Assert.Empty(document.Diagnostics);

        AlexObject agent = Assert.IsType<AlexObject>(document.Root.Value("agent"));
        Assert.Equal(40, Assert.IsType<AlexInteger>(agent.Value("max-turns")).Value);
    }

    // ── interpolation ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Interpolation_slots_are_replaced_by_the_resolver()
    {
        AlexDocument document = Bind("""
            # summary
            Project {name} is {state}.
            """);

        AlexText summary = Assert.IsType<AlexText>(document.Root.Value("summary"));
        Assert.Equal(2, summary.Interpolations.Count);

        string rendered = summary.Render(slot => slot switch
        {
            "name" => "Alex",
            "state" => "ready",
            _ => null,
        });

        Assert.Equal("Project Alex is ready.", rendered.TrimEnd());
    }

    [Fact]
    public void A_slot_alone_on_its_line_that_resolves_empty_takes_the_line_with_it()
    {
        // Otherwise an unused fragment leaves a blank gap in the middle of an assembled prompt.
        AlexDocument document = Bind("""
            # summary
            before
            {fragment}
            after
            """);

        AlexText summary = Assert.IsType<AlexText>(document.Root.Value("summary"));
        string rendered = summary.Render(_ => "");

        Assert.Equal("before\nafter", rendered.Replace("\r\n", "\n").TrimEnd());
    }

    [Fact]
    public void A_slot_the_resolver_does_not_know_is_left_as_written()
    {
        // The author most likely meant literal braces; deleting their text would be the worse guess.
        AlexDocument document = Bind("""
            # summary
            Use {placeholder} verbatim.
            """);

        AlexText summary = Assert.IsType<AlexText>(document.Root.Value("summary"));
        Assert.Contains("{placeholder}", summary.Render(_ => null));
    }

    [Fact]
    public void An_escaped_leading_hash_reads_back_as_a_hash()
    {
        AlexDocument document = Bind("# summary\n\\## a heading inside the text\n");

        AlexText summary = Assert.IsType<AlexText>(document.Root.Value("summary"));
        Assert.StartsWith("## a heading", summary.Value.TrimStart());
    }

    [Fact]
    public void A_whole_line_comment_is_not_part_of_a_prose_body()
    {
        AlexDocument document = Bind("# summary\nkeep this\n  // but not this\nand this\n");

        AlexText summary = Assert.IsType<AlexText>(document.Root.Value("summary"));
        Assert.DoesNotContain("but not this", summary.Value);
        Assert.Contains("keep this", summary.Value);
        Assert.Contains("and this", summary.Value);
    }

    [Fact]
    public void A_double_slash_after_content_stays_because_prose_contains_urls()
    {
        AlexDocument document = Bind("# summary\nSee https://example.com/docs for details.\n");

        AlexText summary = Assert.IsType<AlexText>(document.Root.Value("summary"));
        Assert.Contains("https://example.com/docs", summary.Value);
    }

    [Fact]
    public void Line_endings_normalize_so_a_document_binds_the_same_on_every_machine()
    {
        AlexDocument document = Bind("# summary\r\nfirst\r\nsecond\r\n");

        AlexText summary = Assert.IsType<AlexText>(document.Root.Value("summary"));
        Assert.DoesNotContain('\r', summary.Value);
        Assert.Contains("first\nsecond", summary.Value);
    }

    [Fact]
    public void Doubled_braces_read_as_literal_braces()
    {
        AlexDocument document = Bind("# summary\nUse {{name}} to interpolate.\n");

        AlexText summary = Assert.IsType<AlexText>(document.Root.Value("summary"));
        Assert.Equal("Use {name} to interpolate.", summary.Render(_ => "replaced").Trim());
    }

    [Fact]
    public void Braces_holding_something_that_is_not_a_name_are_left_alone()
    {
        // A prompt that shows a JSON example must survive rendering unchanged.
        AlexDocument document = Bind("# summary\nAnswer with { \"ok\": true }.\n");

        AlexText summary = Assert.IsType<AlexText>(document.Root.Value("summary"));
        Assert.Contains("{ \"ok\": true }", summary.Render(_ => "replaced"));
    }

    // ── patching ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void A_patch_replaces_named_properties_and_leaves_the_rest()
    {
        AlexDocument document = Bind("model = 'base'\nmax-turns = 40\nreasoning = 'low'")
            .With(Bind("model = 'patched'"));

        Assert.Equal("patched", Assert.IsType<AlexString>(document.Root.Value("model")).Value);
        Assert.Equal(40, Assert.IsType<AlexInteger>(document.Root.Value("max-turns")).Value);
        Assert.Equal("low", Assert.IsType<AlexString>(document.Root.Value("reasoning")).Value);
    }

    [Fact]
    public void Patches_apply_left_to_right()
    {
        AlexDocument document = Bind("model = 'base'")
            .With(Bind("model = 'middle'"), Bind("model = 'last'"));

        Assert.Equal("last", Assert.IsType<AlexString>(document.Root.Value("model")).Value);
    }

    [Fact]
    public void A_patch_replaces_an_object_rather_than_merging_into_it()
    {
        // The specification reads a patch like JSON Merge Patch. Deep-merging would mean an author
        // could never fully replace an object, which is the more common intent.
        AlexDocument document = Bind("""
            # tools
            include-all = true
            deny = 'shell'
            """).With(Bind("""
            # tools
            include-all = false
            """));

        AlexObject tools = Assert.IsType<AlexObject>(document.Root.Value("tools"));
        Assert.False(Assert.IsType<AlexBoolean>(tools.Value("include-all")).Value);
        Assert.Null(tools.Value("deny"));
    }

    [Fact]
    public void A_patch_adds_properties_the_base_never_had()
    {
        AlexDocument document = Bind("model = 'base'").With(Bind("reasoning = 'high'"));

        Assert.Equal("base", Assert.IsType<AlexString>(document.Root.Value("model")).Value);
        Assert.Equal("high", Assert.IsType<AlexString>(document.Root.Value("reasoning")).Value);
    }

    [Fact]
    public void Diagnostics_survive_a_patch_that_did_not_touch_them()
    {
        AlexDocument document = Bind("attempts: int = 'wrong'").With(Bind("model = 'patched'"));

        Assert.True(document.HasErrors);
        Assert.Contains("'attempts' is declared 'int'", document.DescribeAll());
    }

    // ── diagnostics themselves ───────────────────────────────────────────────────────────────────

    [Fact]
    public void A_diagnostic_names_the_line_and_column_it_is_about()
    {
        AlexDocument document = Bind("model = 'ok'\nattempts: int = 'wrong'\n");

        Assert.Contains("(2,17): error:", document.DescribeAll("profile.alex"));
    }

    [Fact]
    public void A_column_counts_characters_not_bytes()
    {
        // 'Aléx' is four characters and five bytes; a column that counted bytes would point one past
        // where the author's editor puts the cursor.
        AlexDocument document = Bind("name = 'Aléx'\nattempts: int = 'wrong'\n");

        Assert.Contains("(2,17): error:", document.DescribeAll());
    }

    [Fact]
    public void The_parsers_own_diagnostics_come_through()
    {
        AlexDocument document = Bind("name = bare\n");

        Assert.True(document.HasErrors);
        Assert.NotEmpty(document.Diagnostics);
    }

    [Fact]
    public void A_list_document_binds_to_a_list_and_still_offers_an_object_root()
    {
        // Root is never null so a consumer reading named settings can report a problem rather than
        // crash; RootValue is how it says "this document is not an object at all".
        AlexDocument document = Bind("- 'Ada'\n- 'Grace'\n");

        Assert.Equal(2, Assert.IsType<AlexArray>(document.RootValue).Count);
        Assert.Empty(document.Root);
    }

    [Fact]
    public void A_document_that_failed_to_parse_still_has_a_root()
    {
        // Binding never throws, so a consumer can report every problem at once rather than the first.
        AlexDocument document = AlexDocument.Parse(new byte[] { 0xff });

        Assert.True(document.HasErrors);
        Assert.NotNull(document.Root);
    }

    static AlexDocument Bind(string source) => AlexDocument.Parse(Encoding.UTF8.GetBytes(source));
}
