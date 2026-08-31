using System.Text;
using ViaMochi.Alex.Model;
using Xunit;

namespace Alex.Tests;

/// <summary>
/// What may be used as a name.
/// </summary>
/// <remarks>
/// <para>A segment after a hyphen may begin with a digit, so <c>gpt-5</c> is one identifier. Only the
/// first segment must start with a letter or underscore, which is what keeps a bare <c>5</c> a
/// number.</para>
///
/// <para><b>Why this is worth its own file.</b> The old rule failed silently rather than loudly. A
/// header like <c>## gpt-5</c> was not rejected — it stopped being recognised as a header at all, so
/// the entire scope beneath it was read as prose and every property inside it came back as "part of
/// the text above it". The diagnostic pointed at the properties, several lines below the line that
/// actually caused it, and the document still parsed. That is the worst shape a config bug can take,
/// and model names — gpt-4o, claude-3, o1-preview — walk straight into it.</para>
/// </remarks>
public class IdentifierTests
{
    [Theory]
    [InlineData("gpt-5")]
    [InlineData("gpt-4o")]
    [InlineData("claude-3")]
    [InlineData("o1-preview")]
    [InlineData("x-5-y")]
    [InlineData("a-1")]
    [InlineData("todo-offer")]   // the ordinary case, which always worked
    [InlineData("gpt-v5")]
    public void A_segment_after_a_hyphen_may_begin_with_a_digit(string name)
    {
        AlexDocument document = Parse($"# models\n\n## {name}\nmodel = 'chat'\n");

        Assert.Empty(document.Diagnostics);

        AlexObject models = Assert.IsType<AlexObject>(document.Root.Value("models"));
        AlexObject entry = Assert.IsType<AlexObject>(models.Value(name));
        AlexString model = Assert.IsType<AlexString>(entry.Value("model"));
        Assert.Equal("chat", model.Value);
    }

    [Fact]
    public void A_concise_property_may_be_named_that_way_too()
    {
        AlexDocument document = Parse("gpt-5 = 'chat'\n");

        Assert.Empty(document.Diagnostics);
        AlexString value = Assert.IsType<AlexString>(document.Root.Value("gpt-5"));
        Assert.Equal("chat", value.Value);
    }

    /// <summary>An identifier still may not BEGIN with a digit — that is what a number is.</summary>
    [Fact]
    public void A_name_still_cannot_start_with_a_digit()
    {
        AlexDocument document = Parse("# models\n\n## 5gpt\nmodel = 'chat'\n");

        Assert.NotEmpty(document.Diagnostics);
    }

    /// <summary>A negative number is still a number, not a name that happens to start with a hyphen.</summary>
    [Fact]
    public void A_negative_number_is_still_a_number()
    {
        AlexDocument document = Parse("offset = -5\n");

        Assert.Empty(document.Diagnostics);
        AlexInteger value = Assert.IsType<AlexInteger>(document.Root.Value("offset"));
        Assert.Equal(-5, value.Value);
    }

    static AlexDocument Parse(string source) => AlexDocument.Parse(Encoding.UTF8.GetBytes(source));
}
