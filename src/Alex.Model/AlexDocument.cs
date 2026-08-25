using System.Text;
using ViaMochi.Alex.Parsing;
using ViaMochi.Alex.Syntax;

namespace ViaMochi.Alex.Model;

/// <summary>
/// An Alex document with its semantics applied: names resolved, references followed, types checked,
/// values materialized.
/// </summary>
/// <remarks>
/// <para>This is the type a consumer should read configuration out of. Working from the syntax tree
/// directly means re-deriving all of the above per consumer, which is how the first one ended up 484
/// lines long and the second would have ended up 484 different lines long.</para>
/// </remarks>
public sealed class AlexDocument
{
    internal AlexDocument(
        Utf8SourceText source,
        AlexValue rootValue,
        AlexObject root,
        IReadOnlyDictionary<string, AlexSchema> schemas,
        IReadOnlyList<AlexDiagnostic> diagnostics)
    {
        Source = source;
        RootValue = rootValue;
        Root = root;
        Schemas = schemas;
        Diagnostics = diagnostics;
    }

    public Utf8SourceText Source { get; }

    /// <summary>
    /// The document as bound, which is an object for most documents and a list for a document
    /// written as one.
    /// </summary>
    public AlexValue RootValue { get; }

    /// <summary>
    /// The top-level object. Never null, even for a document that failed to bind or that is a list —
    /// so a consumer reading named settings never has to null-check before it can report a problem.
    /// Check <see cref="RootValue"/> when "this document is not an object" is itself worth saying.
    /// </summary>
    public AlexObject Root { get; }

    /// <summary>Record schemas declared in the document, by name.</summary>
    public IReadOnlyDictionary<string, AlexSchema> Schemas { get; }

    public IReadOnlyList<AlexDiagnostic> Diagnostics { get; }

    /// <summary>Whether anything was wrong enough that the document should not be used.</summary>
    /// <remarks>
    /// Warnings do not count. A document carrying only warnings is usable, and treating "we noticed
    /// something" as "refuse to start" would make the absorbed-property check unshippable.
    /// </remarks>
    public bool HasErrors
    {
        get
        {
            for (var i = 0; i < Diagnostics.Count; i++)
                if (Diagnostics[i].Severity == AlexSeverity.Error) return true;
            return false;
        }
    }

    /// <summary>Parse and bind UTF-8 source in one step.</summary>
    public static AlexDocument Parse(ReadOnlyMemory<byte> source) => Bind(AlexParser.Parse(source));

    /// <summary>Parse and bind an owned buffer.</summary>
    public static AlexDocument Parse(byte[] source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Bind(AlexParser.Parse(source));
    }

    /// <summary>Apply semantics to a tree that has already been parsed.</summary>
    public static AlexDocument Bind(SyntaxTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        return AlexBinder.Bind(tree);
    }

    /// <summary>
    /// One diagnostic as <c>source(line,column): message</c>.
    /// </summary>
    /// <remarks>
    /// Line and column are computed here rather than carried on every node — a document has few
    /// diagnostics and many spans, so counting newlines when something is being shown to a person is
    /// cheaper than tracking positions while parsing.
    /// </remarks>
    public string Describe(AlexDiagnostic diagnostic, string sourceName = "document.alex")
    {
        ArgumentNullException.ThrowIfNull(diagnostic);

        var line = 1;
        var column = 1;
        var bytes = Source.Span;
        var stop = Math.Min(diagnostic.Span.Start, bytes.Length);

        for (var i = 0; i < stop; i++)
        {
            if (bytes[i] == (byte)'\n') { line++; column = 1; }
            else if ((bytes[i] & 0xC0) != 0x80) column++;   // skip UTF-8 continuation bytes
        }

        var severity = diagnostic.Severity == AlexSeverity.Error ? "error" : "warning";
        return $"{sourceName}({line},{column}): {severity}: {diagnostic.Message}";
    }

    /// <summary>Every diagnostic, one per line, ready to put in an exception message or a log.</summary>
    public string DescribeAll(string sourceName = "document.alex")
    {
        if (Diagnostics.Count == 0) return string.Empty;

        var builder = new StringBuilder();
        for (var i = 0; i < Diagnostics.Count; i++)
        {
            if (builder.Length > 0) builder.Append('\n');
            builder.Append(Describe(Diagnostics[i], sourceName));
        }

        return builder.ToString();
    }

    /// <summary>
    /// This document with <paramref name="patches"/> layered over it, left to right.
    /// </summary>
    /// <remarks>
    /// <para><b>Replace, not deep-merge, and that is the language's own rule</b> — the specification
    /// reads a patch like JSON Merge Patch: a property named by a later document replaces the earlier
    /// one entirely, and a property nobody mentions is left alone. Deep-merging objects would mean an
    /// author could never fully replace one, which is the more common intent.</para>
    ///
    /// <para>Diagnostics accumulate across the layers, so a problem in a base document is still
    /// reported after a patch that did not touch it.</para>
    /// </remarks>
    public AlexDocument With(params AlexDocument[] patches)
    {
        ArgumentNullException.ThrowIfNull(patches);
        if (patches.Length == 0) return this;

        var properties = new List<AlexProperty>();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);

        for (var i = 0; i < Root.Count; i++)
        {
            index[Root[i].Name] = properties.Count;
            properties.Add(Root[i]);
        }

        var schemas = new Dictionary<string, AlexSchema>(Schemas, StringComparer.Ordinal);
        var diagnostics = new List<AlexDiagnostic>(Diagnostics);

        for (var p = 0; p < patches.Length; p++)
        {
            var patch = patches[p];
            if (patch is null) continue;

            for (var i = 0; i < patch.Root.Count; i++)
            {
                var property = patch.Root[i];
                if (index.TryGetValue(property.Name, out var at)) properties[at] = property;
                else { index[property.Name] = properties.Count; properties.Add(property); }
            }

            foreach (var pair in patch.Schemas) schemas[pair.Key] = pair.Value;
            diagnostics.AddRange(patch.Diagnostics);
        }

        var last = patches[^1] ?? this;
        AlexObject merged = new(properties, Root.Span);
        return new AlexDocument(last.Source, merged, merged, schemas, diagnostics);
    }
}
