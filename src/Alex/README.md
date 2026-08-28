# Alex parser library

`ViaMochi.Alex` is a dependency-free .NET library that parses Alex data-modeling source directly from UTF-8 bytes and returns a syntax tree.

## Reference the library

Use a project reference while developing the parser and its consumer together:

```xml
<ProjectReference Include="path/to/alex/src/Alex/ViaMochi.Alex.csproj" />
```

Or build a package and reference the resulting version:

```console
dotnet pack src/Alex/ViaMochi.Alex.csproj -c Release
```

```xml
<PackageReference Include="ViaMochi.Alex" Version="0.1.0" />
```

## Parse UTF-8 source

```csharp
using ViaMochi.Alex.Parsing;
using ViaMochi.Alex.Syntax;

ReadOnlyMemory<byte> source = await File.ReadAllBytesAsync("settings.alex");
SyntaxTree tree = AlexParser.Parse(source);

if (tree.HasErrors)
{
    foreach (SyntaxDiagnostic diagnostic in tree.Diagnostics)
    {
        Console.Error.WriteLine($"{diagnostic.Message} at byte {diagnostic.Span.Start}");
    }

    return;
}

var root = (ObjectValueSyntax)tree.Root.Root;
var property = (PropertySyntax)root.Members[0];
ReadOnlySpan<byte> name = tree.Source[property.Name];
```

`Parse(ReadOnlyMemory<byte>)` retains the supplied memory without copying it, so the caller must not mutate that buffer while the tree is in use. `Parse(ReadOnlySpan<byte>)` makes one ownership copy because a span cannot outlive its caller. All source text represented by the tree remains available as zero-copy `ReadOnlySpan<byte>` slices through `Utf8SourceText`.

Hyphen-prefixed list items may also contain newline-delimited application expressions. The parser
retains their lexical identifiers, positional or named arguments, and left-associative structure; it
does not decide whether an application is a permission operation, a function call, or another domain
value.

The library performs syntactic parsing only. Name resolution, type checking, materialization, reference resolution, patch application, and domain-specific interpretation belong in separate layers.
