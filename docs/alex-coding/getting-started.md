# Getting started with Alex

> Experimental combined draft. The data-modeling-only guide is [Getting started with Alex data modeling](../getting-started.md). Functions, execution, modules, and related proposals in this file are not part of the main data-modeling specification.

Alex is a data modeling language, similar to JSON but optimized for LLM scenarios. Alex source files use the `.alex` suffix.

This guide starts with ordinary data and adds one language feature at a time. When standard JSON can preserve an Alex value or patch, the example shows ordinary JSON, JSON Merge Patch, or JSON Patch. When it cannot, the surrounding text says so instead of inventing a verbose expansion.

## Start with one text property

Hash headers name properties. The lines below a header are its value:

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

Hash-scoped text needs no quotes, type annotation, or indentation. The property continues until the next header at the same or shallower hash depth. Outside a hash-scoped text body, strings must use single quotes.

## Add concise properties

The first example already produces an object. `# name` opens a property scope, so it is useful when the value has multiple lines or nested structure. When a value fits on one line, the `#` can be skipped: write `name = value` instead. The newline tells the parser where that property's value ends:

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

Each line adds a property to the file's nameless object `{}`, and the newline ends its value. Single quotes distinguish strings from booleans, numbers, `null`, and expressions.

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

A deeper header starts a child object, a header at the same depth starts a sibling, and a shallower header closes deeper scopes. The complete path above is `project.build.output.directory`.

## Create an array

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

A named property can contain an array in exactly the same way:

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

The complete file `[]` produces an empty array; an empty file produces an empty object.

## Create an array of objects

A nameless hash begins an anonymous object. At file depth, repeated nameless `#` headers form a root array of objects:

```alex
#
name = 'Ada'
role = 'mathematician'

## contact
city = 'London'

#
name = 'Grace'
role = 'computer-scientist'

## contact
city = 'New-York'
```

Equivalent JSON:

```json
[
  {
    "name": "Ada",
    "role": "mathematician",
    "contact": {
      "city": "London"
    }
  },
  {
    "name": "Grace",
    "role": "computer-scientist",
    "contact": {
      "city": "New-York"
    }
  }
]
```

The first nameless `#` selects `[]`; the second begins a sibling item. Named `##` headers create properties within the current item. No array or element type is required.

The same pattern works inside an object. The named header owns the array, and nameless headers one level deeper create its object elements:

```alex
# people

##
name = 'Ada'
active = true

##
name = 'Grace'
active = false
```

Equivalent JSON:

```json
{
  "people": [
    {
      "name": "Ada",
      "active": true
    },
    {
      "name": "Grace",
      "active": false
    }
  ]
}
```

Once the first value-producing form selects `{}` or `[]`, object-root and array-root forms cannot be mixed. Direct hyphen items and nameless object items are separate array forms and cannot be mixed in one array in this draft.

## Add types when they help

Types are optional where syntax or context makes the value clear. Add `: type` to document or constrain a declaration:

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

The colon supplies a type; `=` supplies a value. A type annotation on a nameless object item describes that item, not its containing array.

## Define a function

A named function uses a hash header for its name and braces for its executable body:

```alex
# greet(name: text) : text {
    'Hello, {name}!'
}
```

JSON Merge Patch and JSON Patch describe data changes, not executable functions, so this declaration has no standard JSON patch expansion.

The final expression is the function result. Indentation inside braces is formatting, not scope. `return expression` is available for an early exit from nested control flow.

## Call a function

Arguments follow the callable and are separated by spaces:

```alex
message = @greet 'Alex'
```

The application itself has no standard JSON patch expansion. Its evaluated result can still be ordinary JSON when the function returns a JSON-compatible value.

On the right side of a concise property, a quoted string, primitive literal, or leading `@` expression supplies the value. Application associates left to right. Parentheses change grouping or keep a multiline expression open:

```alex
message = @(format (greet 'Alex') style)
```

This grouped application likewise has no standard JSON patch expansion.

## Use references

An identifier in expression position refers to an existing lexical value. Reusing it preserves identity rather than deep-copying it:

```alex
primary = 'blue'
selected = @primary
```

Equivalent reference-aware JSON:

```json
{
  "primary": "blue",
  "selected": {
    "$ref": "primary"
  }
}
```

The quotes make `blue` text. The leading `@` makes `primary` a reference expression; without the `@`, an unquoted identifier is not a valid concise value.

## Work with longer text

Hash-scoped text preserves newlines without quotes or indentation-based scope:

```alex
# description
Alex represents structured values and reusable transformations.

Blank lines remain part of the text.

# status
draft
```

Equivalent JSON:

```json
{
  "description": "Alex represents structured values and reusable transformations.\n\nBlank lines remain part of the text.",
  "status": "draft"
}
```

The `# status` header ends `description`. A hash-looking line that should remain text escapes its leading hash as `\#`; the escape backslash is removed. Text supports interpolation of names and member paths:

```alex
project-name = 'Alex'
file-count = 12

# summary
Project {project-name} contains {file-count} files.
```

Equivalent JSON:

```json
{
  "project-name": "Alex",
  "file-count": 12,
  "summary": "Project Alex contains 12 files."
}
```

Interpolation is limited to names and member paths; arbitrary expressions are not evaluated inside the braces.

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

Alex has no wrapped or block comments. Single-quoted strings preserve `//`. In hash-scoped text, a line whose first non-whitespace characters are `//` is excluded, while an inline `//` remains literal.

## From JSON-like data to patches

So far, Alex has looked much like a more convenient JSON notation. The same property syntax can describe changes to an existing value. The simplest mental model is JSON Merge Patch: supplied object members update the target, nested objects merge recursively, scalar and array values replace their targets, and properties that are not mentioned remain unchanged.

Applying an object- or array-shaped Alex patch to `null` materializes a new JSON-like value. That is what the earlier JSON examples show. Applying the same patch to an existing value changes only the supplied properties. Alex does not require either target up front.

JSON Merge Patch is the documentation format whenever it can represent the Alex patch faithfully. JSON Patch is used only when order or an operation such as inserting into an existing array cannot be expressed as a property merge. Alex features with no faithful standard JSON patch representation are identified explicitly instead of being expanded into a large invented object.

JSON cannot preserve shared object identity, so `{"$ref":"name"}` represents an Alex reference rather than the text `"name"`.

## Describe configuration changes

Most configuration changes only replace properties. A named patch can list those assignments directly, without introducing `set` or `add` operations:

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

Each property under `# changes` changes the corresponding property on the patch target. No additional syntax is needed: dashes remain reserved for array items. This form is enough when each property is replaced once. More elaborate operation syntax is justified only when a merge is insufficient—for example, when a patch must append to an existing array without replacing it, or when several changes to the same path must occur in order. Those cases use an ordered patch and should be introduced alongside the requirement that makes the extra machinery necessary.

## Parameterize a module

Every file is an anonymous producer. An initial `# parameters` section declares inputs without adding a `parameters` property to the result:

```alex
# parameters
- formatter: formatter
- maximum: int = 10

# stages
- formatter

limit = @maximum
```

Equivalent JSON after supplying the parameters:

```json
{
  "stages": [
    {
      "$ref": "formatter"
    }
  ],
  "limit": {
    "$ref": "maximum"
  }
}
```

Parameter names are immutable lexical bindings. Parameters without defaults are required; an incomplete invocation remains a partially applied callable.

## Load and compose modules

`load path` returns a loaded artifact's anonymous producer. It derives no local name and performs no patch application by itself:

```alex
# transforms
- load 'trim.alex'
- load 'normalize.alex'
```

Loader applications have no standard JSON patch expansion. After loading, JSON-compatible module results may be shown as ordinary JSON or as a standard patch.

Relative paths resolve from the loading file. Parameter hoisting allows arguments for the returned module producer to continue in the same application chain:

```alex
configuration = @(
  load 'pipeline.alex'
    formatter = selected-formatter
)
```

The staged application has no standard JSON patch expansion; the loaded configuration may have one after its arguments are supplied.

This surface form behaves as staged application: first call `load`, then supply `formatter` to the statically known callable it returns. Supplying too few required arguments produces a partial callable.

## Build object graphs

Properties and array positions are edges. References allow those edges to share values or form cycles without a separate graph literal:

```alex
# first
next = @second

# second
previous = @first
```

Equivalent reference-aware JSON:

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

Plain JSON cannot retain this cycle without a reference convention. Alex retains stable lexical identity, so both references point to the existing objects.

## Understand why patches compose

Every Alex value is represented by a function. Primitive values, arrays, and concrete objects are parameterless producers. Applications that need a target remain recorded until a consumer supplies one.

This function-based representation is why patches can be stored, referenced, loaded, and composed without immediately selecting a target. Names such as `greeting`, `changes`, and `stages` have no built-in language meaning.

## Next steps

The core language does not reserve `main`, `prompt`, or any other property. Entry selection belongs to the runner or consuming build profile.

See [Alex language specification](language-specification.md) for the complete experimental syntax and semantics. See the main [Use Alex with MCode](../mcode-with-alex.md) guide for declarative MCode configuration scenarios.
