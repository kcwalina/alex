# Alex data-modeling specification

Status: data-modeling draft

Scope: lexical structure, primitive values, text, objects, arrays, schemas, references, object graphs, and declarative patches.

Experimental proposals for authoring executable checks, functions, control flow, runtime execution, and interop are not part of this specification. They are preserved separately under [Alex coding](alex-coding/README.md).

## 1. Governing principles

Alex is a declarative data modeling language. It describes immutable values and changes to values. It is parsed as Alex source rather than Markdown, JSON, YAML, or TOML.

The data model has no intrinsic concept of prompts, agents, models, tools, checks, workflows, entry points, effects, or runtime execution. A consumer may assign domain meaning to an Alex value, but that meaning does not change the core syntax or structural result.

Syntax is admitted when it expresses a data distinction. In particular:

- hash depth expresses object hierarchy;
- a hyphen always expresses an array item;
- single quotes delimit strings outside hash-scoped text;
- `@name` expresses a reference rather than a copied value;
- `: type` describes or constrains a value;
- ordinary object properties describe declarative patches.

Indentation is formatting only and has no syntactic meaning.

## 2. Source and result model

An Alex source file is UTF-8. LF and CRLF are accepted and normalized to LF. The conventional suffix is `.alex`.

A source file produces one nameless structural value: either an object `{}` or an array `[]`. No file-derived wrapper property is introduced.

The first value-producing structural item selects the root shape:

- a named one-hash header or concise property selects an object;
- a nameless one-hash header selects an array of anonymous objects;
- a top-level hyphen selects an array of direct values;
- the complete source `[]` selects an empty array;
- an otherwise empty source selects an empty object.

Object-root and array-root forms cannot be mixed. Direct hyphen items and anonymous-object items are separate array forms and cannot be mixed in one array.

### 2.1 Reading JSON representations

Documentation uses the simplest standard JSON representation that preserves the relevant meaning:

- materialized values use ordinary JSON;
- representable object changes use JSON Merge Patch;
- changes that JSON Merge Patch cannot preserve may use JSON Patch;
- references use `{"$ref":"name"}` as an explicitly nonstandard documentation convention.

Plain JSON does not preserve identity or cycles. A JSON representation containing `$ref` is therefore explanatory notation rather than ordinary JSON semantics.

## 3. Objects and properties

A named hash header opens a property scope:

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

The canonical header is one or more hashes, followed by a property name and an optional type annotation. The body continues until the next valid hash header at the same or shallower depth.

### 3.1 Concise properties

A non-structural value may appear on the same line:

```alex
name = 'demo'
enabled = true
attempts: int = 3
```

Equivalent JSON:

```json
{
  "name": "demo",
  "enabled": true,
  "attempts": 3
}
```

The newline ends a concise property. `:` supplies a type, and `=` supplies a value. Strings MUST use single quotes in this form.

### 3.2 Hash depth

Hash depth expresses nested objects:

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

A declaration at depth `N > 1` belongs to the nearest preceding named or anonymous declaration at depth `N - 1`. Depth may increase by only one level at a time. A header at the same or shallower depth closes the preceding deeper scopes.

Concise properties belong to the current object. They MUST appear before that object's first deeper named header because the deeper header changes the current structural scope.

Duplicate properties in the same object are errors.

## 4. Arrays

A hyphen always introduces one array item:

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

The item after a hyphen may be a primitive value or reference. Its newline ends the item.

### 4.1 Root arrays

Top-level hyphens select a root array:

```alex
- 'Ada'
- 'Grace'
```

Equivalent JSON:

```json
[
  "Ada",
  "Grace"
]
```

The complete source `[]` represents an empty root array. Empty brackets elsewhere are the empty array value.

### 4.2 Arrays of objects

A nameless child header introduces an anonymous object. Repeated nameless headers at the same depth form an array:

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

Each nameless `##` begins one element of `people`. A named header at that same child depth adds a property to the current anonymous element. The next nameless header begins its sibling.

A nameless one-hash header has the same meaning at file depth and selects a root array of objects.

## 5. Primitive values

Core primitive values are:

- `null`;
- `true` and `false`;
- unbounded integers;
- binary64 floating-point numbers;
- immutable text.

Concise values recognize `null`, Boolean literals, numeric literals, single-quoted strings, and references. There is no bare-inline-string fallback.

```alex
missing = null
enabled = false
attempts = 3
ratio = 0.75
name = 'Alex'
```

An unquoted word such as `Alex`, `high`, or `demo` is not a string value.

## 6. Text

Alex has two text forms.

### 6.1 Hash-scoped text

A property body may contain delimiter-free text:

```alex
# description
Alex represents structured values.

Blank lines remain part of the text.
```

The next valid hash header of equal or shallower depth terminates the body. Indentation is preserved as content and never ends the scope.

A line whose leading hash would otherwise terminate the body MUST escape it as `\#`; the escape backslash is removed from the produced text.

An explicit `: text` annotation is permitted:

```alex
# description : text
Alex represents structured values.
```

### 6.2 String literals

Outside hash-scoped text, strings MUST use single quotes:

```alex
name = 'Alex'
json-example = '{"enabled": true}'
```

Double quotes have no delimiter meaning in Alex. This allows embedded JSON text to retain its ordinary double quotes.

### 6.3 Interpolation

Both text forms recognize `{name}` and `{value.member}` interpolation:

```alex
project-name = 'Alex'
file-count = 12

# summary
Project {project-name} contains {file-count} files.
```

Interpolation is limited to names and member paths. It does not contain arbitrary computation. `{{` and `}}` produce literal braces.

## 7. Identifiers and comments

Identifiers may contain hyphens:

```ebnf
identifier         = identifier-segment, { "-", identifier-tail-segment } ;
identifier-segment = ( ASCII-LETTER | "_" ),
                     { ASCII-LETTER | DIGIT | "_" } ;
identifier-tail-segment = ( ASCII-LETTER | DIGIT | "_" ),
                     { ASCII-LETTER | DIGIT | "_" } ;
```

An identifier cannot begin or end with `-` or contain `--`.

Only the **first** segment must begin with a letter or underscore; a segment after a hyphen may begin
with a digit. So `gpt-5`, `claude-3` and `o1-preview` are single identifiers, while a bare `5` remains
a number rather than a name.

`//` begins a line comment wherever the parser is reading Alex syntax. It consumes the remainder of the physical line while preserving the terminating newline.

```alex
// Configure retries.
retries = 3 // Keep failures bounded.
```

Single-quoted strings preserve `//` as text. In a hash-scoped text body, an entire physical line whose first non-whitespace characters are `//` is excluded. A `//` sequence after other text on the same hash-scoped line remains literal.

Alex has no block-comment syntax. `/*` and `*/` have no comment meaning.

## 8. Types and schemas

Type annotations document or constrain values without changing their structural shape.

Core type names are `null`, `bool`, `int`, `float`, and `text`.

List types use `[T]`:

```alex
# tags : [text]
- 'sample'
- 'stable'
```

`T?` abbreviates `T | null`. `A | B` is a union type.

### 8.1 Record schemas

A named record schema uses the `type` form selector:

```alex
# review type
approved: bool
diagnostics: [text]
```

This declares a schema value named `review`; it does not construct a `review` data object.

A field may have a literal or reference default:

```alex
# request type
context: text = ''
tags: [text] = []
```

A field without a default is required. Defaults MUST satisfy the declared field type.

An annotation on a nameless object item describes that element rather than its containing array.

## 9. References and object graphs

`@name` refers to an existing named value. `@name.member` refers through a member path.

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

Named values are immutable and order-independent within their containing object, so a reference may point forward to a later property.

`editor.settings` and `preview.settings` are distinct properties whose values reference the single `shared-settings` object. References preserve identity; they do not deep-copy their target.

The same identity model also allows cycles:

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

Pure structural cycles are valid object-graph data. A consumer that requires plain JSON must either expand acyclic references or use an explicitly selected reference-aware encoding.

Unresolved references are errors.

## 10. Declarative patches

An Alex object may be interpreted as a patch over an existing object. The patch supplies properties to add or replace while leaving omitted properties unchanged:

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

Nested object bodies apply recursively. Scalar and array values replace their targets. Dashes always construct arrays; they do not mark property changes.

Applying an object-shaped Alex value to `null` materializes a new object. Applying it to an existing object produces a new value and does not mutate either the patch or the original value.

JSON Merge Patch is an interchange representation only when it preserves the Alex meaning. In particular, JSON Merge Patch uses `null` to delete a property, while Alex retains `null` as a data value. A patch that stores literal `null` therefore requires JSON Patch or another explicitly selected representation.

Ordered transformations, collection insertion, deletion operations, and executable patch behavior are outside this data-modeling specification.

## 11. Data-modeling grammar

This grammar covers only the declarative data surface specified above:

```ebnf
document             = empty-array-root | array-root | object-root ;
empty-array-root     = "[", "]" ;
object-root          = { object-item } ;
array-root           = list-item, { newline, list-item }
                     | anonymous-property, { anonymous-property } ;

object-item          = concise-property | property-declaration
                     | type-declaration ;
concise-property     = identifier, [ ":", type-expression ],
                       "=", inline-value, newline ;
inline-value         = primitive-value | reference-value | empty-array ;

property-declaration = property-header, newline, property-body ;
property-header      = structural-depth,
                       [ space, identifier ],
                       [ space, ":", space, type-expression ] ;
structural-depth     = "#", { "#" } ;
property-body        = text-body | list-body | object-body
                     | anonymous-items | primitive-body | empty ;
primitive-body       = primitive-value | reference-value | empty-array ;
object-body          = { concise-property | property-declaration } ;

list-body            = list-item, { newline, list-item } ;
list-item            = "-", space, data-value ;
data-value           = primitive-value | reference-value | empty-array ;
empty-array          = "[", "]" ;

anonymous-items      = anonymous-property,
                       { anonymous-property } ;
anonymous-property   = structural-depth,
                       [ space, ":", space, type-expression ],
                       newline, property-body ;

primitive-value      = "null" | boolean | number | string-literal ;
reference-value      = "@", identifier, { ".", identifier } ;
string-literal       = "'", { string-character | interpolation }, "'" ;
interpolation        = "{", identifier, { ".", identifier }, "}" ;

text-body            = text-body-line, { newline, text-body-line } ;
text-body-line       = text-comment-line | text-line ;
text-comment-line    = { space | tab }, line-comment ;
text-line            = { text-character | escaped-leading-hash } ;
escaped-leading-hash = "\\#" ;
line-comment         = "//", { any-character-except-newline } ;

type-declaration     = structural-depth, space, identifier,
                       space, "type", newline,
                       { record-field, newline } ;
record-field         = identifier, ":", type-expression,
                       [ "=", inline-value ] ;
type-expression      = union-type | optional-type | list-type | identifier ;
union-type           = type-expression, "|", type-expression ;
optional-type        = type-expression, "?" ;
list-type            = "[", type-expression, "]" ;
```

Structural depth is resolved across the declaration sequence. An increase of more than one level is invalid. A declaration at the same or shallower depth closes the preceding property and deeper structural context.

Outside string literals and hash-scoped text, line comments are discarded while their terminating newlines are retained.

A concise property ends at its first newline. A hash-scoped text body ends at the next valid header of equal or shallower depth. A hyphen always introduces an array item. Concise properties and named deeper headers form objects. Nameless child headers form arrays of objects.

## 12. Conformance boundary

An implementation conforming to this specification MUST support the declarative syntax and semantics described here without requiring an execution runtime, effect system, agent harness, check engine, interop transpiler, or entry-point convention.

A tool MAY additionally implement proposals from [Alex coding](alex-coding/README.md), but those proposals MUST remain separable from data parsing, validation, materialization, reference preservation, and patch projection.
