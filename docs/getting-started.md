# Getting started with Alex data modeling

Alex is a data modeling language similar to JSON, with concise syntax for text, nested objects, arrays, types, references, and reusable patches. Alex source files use the `.alex` suffix.

This guide covers only the data model. Experimental proposals for functions, control flow, checks, agents, execution, and interop live separately under [Alex coding](alex-coding/README.md).

When standard JSON can preserve an Alex value or patch, the examples use ordinary JSON, JSON Merge Patch, or JSON Patch. When JSON cannot preserve identity or cycles, the surrounding text says so.

## Start with one text property

A hash header names a property. The lines below it are the property's text value:

```alex
# greeting
Hello, world!
```

Equivalent JSON:

```json
{
  "greeting": "Hello, world!"
}
```

Hash-scoped text needs no quotes, type annotation, or indentation. It continues until the next header at the same or shallower hash depth.

## Add concise properties

When a value fits on one line, use `name = value`:

```alex
name = 'demo'
enabled = true
attempts = 3
```

Equivalent JSON:

```json
{
  "name": "demo",
  "enabled": true,
  "attempts": 3
}
```

Strings outside hash-scoped text require single quotes. `true`, `false`, `null`, integers, and floating-point numbers retain their ordinary literal forms. The newline ends the concise property.

## Nest objects

Additional hashes express hierarchy without braces or indentation:

```alex
# project
name = 'alex'

## build
configuration = 'release'

### output
directory = 'artifacts'
```

Equivalent JSON:

```json
{
  "project": {
    "name": "alex",
    "build": {
      "configuration": "release",
      "output": {
        "directory": "artifacts"
      }
    }
  }
}
```

A deeper header starts a child object, a header at the same depth starts a sibling, and a shallower header closes deeper scopes. Indentation is formatting only.

## Create arrays

A hyphen always introduces an array item. A file may itself be an array:

```alex
- 'Ada'
- 'Grace'
- 'Linus'
```

Equivalent JSON:

```json
[
  "Ada",
  "Grace",
  "Linus"
]
```

A named property can contain an array in the same way:

```alex
# colors
- 'red'
- 'green'
- 'blue'
```

Equivalent JSON:

```json
{
  "colors": [
    "red",
    "green",
    "blue"
  ]
}
```

The complete file `[]` produces an empty array. An empty file produces an empty object.

## Create arrays of objects

A nameless hash begins an anonymous object. Repeated nameless headers at the same depth form an array of objects:

```alex
# people

##
name = 'Ada'
active = true

## contact
city = 'London'

##
name = 'Grace'
active = false

## contact
city = 'New York'
```

Equivalent JSON:

```json
{
  "people": [
    {
      "name": "Ada",
      "active": true,
      "contact": {
        "city": "London"
      }
    },
    {
      "name": "Grace",
      "active": false,
      "contact": {
        "city": "New York"
      }
    }
  ]
}
```

The named `# people` header owns the array. Each nameless `##` begins one element, and named `##` headers add properties to the current element.

At file depth, repeated nameless `#` headers form a root array of objects. Direct hyphen items and nameless object items are separate array forms and cannot be mixed in one array.

## Add types when they help

Types are optional when syntax or context already makes the value clear. Add `: type` to document or constrain a property:

```alex
attempts: int = 3

# title : text
Example configuration

# tags : [text]
- 'sample'
- 'stable'
```

Equivalent JSON:

```json
{
  "attempts": 3,
  "title": "Example configuration",
  "tags": [
    "sample",
    "stable"
  ]
}
```

The colon supplies a type; `=` supplies a value. List types use `[T]`, and `T?` means that a value may be either `T` or `null`.

## Reuse values with references

An `@` followed by a property name refers to that existing value. Two separate properties can therefore share one object without copying it:

```alex
# shared-settings
theme = 'dark'
density = 'compact'

# editor
settings = @shared-settings

# preview
settings = @shared-settings
```

Reference-aware JSON notation:

```json
{
  "shared-settings": {
    "theme": "dark",
    "density": "compact"
  },
  "editor": {
    "settings": {
      "$ref": "shared-settings"
    }
  },
  "preview": {
    "settings": {
      "$ref": "shared-settings"
    }
  }
}
```

`editor.settings` and `preview.settings` are two edges to the same `shared-settings` object. Materializing this value does not create two independent copies. `$ref` is a documentation convention rather than ordinary JSON semantics.

## Work with longer text

Hash-scoped text preserves newlines without quotes or indentation-based scope:

```alex
project-name = 'Alex'
file-count = 12

# summary
Project {project-name} contains {file-count} files.

# status
draft
```

Equivalent JSON:

```json
{
  "project-name": "Alex",
  "file-count": 12,
  "summary": "Project Alex contains 12 files.",
  "status": "draft"
}
```

Text supports interpolation of property names and member paths. Arbitrary computation is outside the data-modeling syntax.

A hash-looking line that must remain text escapes its leading hash as `\#`; the escape backslash is removed from the value.

## Add comments

`//` begins a comment in Alex syntax and continues to the end of the line:

```alex
// Configure retries.
retries = 3 // Keep failures bounded.

# labels
- 'stable'
- 'public' // Visible to consumers.
```

Equivalent JSON:

```json
{
  "retries": 3,
  "labels": [
    "stable",
    "public"
  ]
}
```

Alex has no block comments. Single-quoted strings preserve `//`. In hash-scoped text, a line whose first non-whitespace characters are `//` is excluded, while an inline `//` remains literal.

## Describe configuration changes

An Alex object can be used as a patch over an existing object. Ordinary properties describe the common case without an operation vocabulary:

```alex
# changes
theme = 'dark'
labels = 'stable'
```

The `changes` value is equivalent to this JSON Merge Patch:

```json
{
  "theme": "dark",
  "labels": "stable"
}
```

Supplied object members update the target, nested objects merge recursively, scalar and array values replace their targets, and properties that are not mentioned remain unchanged. Dashes are not used because they always construct arrays.

JSON Merge Patch is used only when it preserves the Alex meaning. For example, JSON Merge Patch treats `null` as deletion, so an Alex patch that stores a literal `null` needs another representation such as JSON Patch.

Ordered transformations and executable patch operations are outside this data-modeling guide. They remain experimental under [Alex coding](alex-coding/README.md).

## Build object graphs

Properties and array positions are edges. References allow those edges to share values or form cycles without a separate graph literal:

```alex
# first
next = @second

# second
previous = @first
```

Reference-aware JSON notation:

```json
{
  "first": {
    "next": {
      "$ref": "second"
    }
  },
  "second": {
    "previous": {
      "$ref": "first"
    }
  }
}
```

Plain JSON cannot retain this cycle without a reference convention. Alex retains stable identity, so both references point to the existing objects.

## Next steps

See the [Alex data-modeling specification](language-specification.md) for the normative syntax and semantics in this guide.

See [Use Alex with MCode](mcode-with-alex.md) for declarative prompt, permission, team, orchestration, and prebuilt-check configuration.

The separate [Alex coding](alex-coding/README.md) area preserves experimental work on authoring executable checks, functions, control flow, runtime execution, and interop without making those features part of the data-modeling specification.
