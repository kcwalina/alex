# Alex language specification

> Experimental combined draft. The normative data-modeling subset is specified in the [Alex data-modeling specification](../language-specification.md). Coding and execution proposals in this file remain unfinished and separate.

Status: design draft 0.25
Scope: lexical structure, values, bindings, functions, execution, types, modules, and interop transpilation

## 1. Governing principles
Alex is a declarative language for configuration, orchestration, and validation. It is parsed by one Alex parser and uses its own source syntax. It is not Markdown, does not attempt to render as Markdown, and is not constrained by CommonMark token shapes or layout rules. Editor and repository integrations provide syntax coloring, formatting, navigation, and graph visualization.

The core language has no intrinsic concept of prompts, agents, models, tools, checks, workflows, or harnesses. Alex can represent, configure, and compose values from those domains without being the authoring language for every domain. Ordinary modules and typed artifact loaders supply their contracts and values; typed interop operations connect them to external implementations without putting target SDK knowledge in the language.

Alex is optimized for data, configuration patches, references, composition, and target-directed adaptation. Every Alex value is represented by a function. Literal and structural values are nullary producers such as `() -> text` or `() -> [tool]`; operations have transformer shape such as `T -> T` but remain unapplied instructions until a target is selected; ordinary functions may accept explicit parameters. Surface syntax normally omits the empty parameter list and automatic invocation of a nullary producer.

The existence of functions and expressions does not imply that domain-specific algorithms should be rewritten in Alex. Packages SHOULD expose reusable domain values and parameterized constructors that Alex can compose. Algorithms that exceed those abstractions SHOULD remain in the project's existing implementation language and enter Alex through typed modules or artifact loaders. A foreign domain-specific language may also supply typed artifacts, but selecting one is optional and MUST NOT be a requirement of the core configuration model.

Syntax is admitted when it expresses a necessary distinction. Alex is not required to be minimalist, but each feature must have articulable semantics.

Alex may adopt a concise form proven useful by another language, but compatibility with another parser or renderer is not a goal. Single-quoted strings, hyphenated identifiers, whitespace-separated list values, `[T]` list types, `T?` optional types, `(parameters) => result` callable types, and arrow-form anonymous functions are Alex syntax in their own right.

## 2. Source and module model
An Alex source file is a UTF-8 module. LF and CRLF are accepted and normalized to LF. The conventional suffix is `.alex`.

A source file produces one nameless structural value: either an object `{}` or an array `[]`. No extra wrapper object or file-derived name is introduced. The first value-producing structural item selects the shape. A named one-hash header or a concise property selects `{}`; a nameless one-hash header or a top-level hyphen item selects `[]`. An otherwise empty source produces `{}`, while the complete source `[]` explicitly denotes an empty array. Top-level scalar results are not supported.

For an object result, first-level properties are also the module bindings visible through the module namespace. Module bindings are immutable, order-independent, and may refer to later module bindings. Implementations resolve computations by dependency and diagnose evaluation cycles, but a structural reference to another immutable binding does not evaluate or copy that binding. Pure reference cycles are therefore valid object-graph data. Array elements are not namespace bindings. Lexical locals are sequential unless the narrow accumulator rule in section 8 applies, and they are not module members. Dependency loading is a host convention over an ordinary property, specified in section 13.

Text is a first-class value, but an Alex file is always source code rather than a prose document.

### Reading the equivalent JSON sections

Each Alex sample below is followed by the simplest standard JSON representation that preserves its meaning. Materialized data uses ordinary JSON. Property patches use JSON Merge Patch when possible. Ordered changes use JSON Patch only when a merge cannot express their order or operation. Callable and reference examples that neither standard can represent use an explicitly labeled protocol-shaped form. Because plain JSON cannot preserve lexical identity, `{"$ref":"name"}` denotes an Alex reference without pretending that the referenced value is the string `"name"`.

Callable definitions use the familiar LLM tool-definition shape:

```json
{
  "type": "function",
  "name": "function-name",
  "description": "Human-readable behavior.",
  "parameters": {
    "type": "object",
    "properties": {},
    "required": [],
    "additionalProperties": false
  }
}
```

Applications use the corresponding LLM function-call shape:

```json
{
  "type": "function_call",
  "name": "function-name",
  "arguments": {}
}
```

The documentation keeps `arguments` as a JSON object rather than transport-escaping it into a JSON string. Positional Alex arguments are projected through the callable's parameter names when its contract is known; otherwise the representation uses `arg1`, `arg2`, and so on. Runtime call IDs are omitted because they do not exist in Alex source. These shapes describe callable contracts and applications; they are not ordinary JSON materialization of executable code.

## 3. Anonymous structural values and properties
A file with named properties produces an anonymous object `{}`. A hash header opens the full scope of any property:

```alex
# prompt : text
Implement the requested feature.

# attempts : int
3

# run() {
    work prompt
}
```

Equivalent JSON, using an LLM tool definition for `run`:

```json
{
  "prompt": "Implement the requested feature.",
  "attempts": 3,
  "run": {
    "type": "function",
    "name": "run",
    "description": "Applies work to the configured prompt.",
    "parameters": {
      "type": "object",
      "properties": {},
      "required": [],
      "additionalProperties": false
    }
  }
}
```

The function definition records the callable contract. Its Alex body remains the implementation and is not embedded into the LLM tool schema.

The canonical header is `hash-depth name`, optionally followed by `: type`. The body defines the property's function and continues until the next hash header at the same or shallower depth. A deeper header declares a child. Hashes are Alex structural tokens, not Markdown headings, and indentation has no syntactic meaning.

For a non-structural value, a concise assignment MAY place the value on one line:

```alex
attempts: int = 3
reasoning = 'high'
selected = @candidate
```

Equivalent JSON:

```json
{
  "attempts": 3,
  "reasoning": "high",
  "selected": {
    "$ref": "candidate"
  }
}
```

The newline at delimiter depth zero ends a concise assignment. An explicitly opened `(...)` or `[...]` expression may span physical lines until its matching delimiter. Indentation still has no meaning. Within a declaration, `:` supplies a type and `=` supplies a value. In an expression, juxtaposition applies a callable to the value that follows it. `reasoning = 'high'` is shorthand for:

```alex
# reasoning : text
high
```

Equivalent JSON:

```json
{
  "reasoning": "high"
}
```

Names carry no language-defined meaning. In particular, `prompt` and `run` are not reserved roles.

Hash depth constructs nested objects without indentation:

```alex
# development
mode = 'debug'

## build
optimize = false

### output
directory = 'artifacts/dev'

# release
mode = 'production'

## build
optimize = true

### output
directory = 'artifacts/release'
```

Equivalent JSON:

```json
{
  "development": {
    "mode": "debug",
    "build": {
      "optimize": false,
      "output": {
        "directory": "artifacts/dev"
      }
    }
  },
  "release": {
    "mode": "production",
    "build": {
      "optimize": true,
      "output": {
        "directory": "artifacts/release"
      }
    }
  }
}
```

The complete paths are `development.build.output.directory` and `release.build.output.directory`. Concise assignments belong to the current object and must precede its first deeper hash declaration because the deeper header changes the current scope.

A nameless header constructs an anonymous complex element. At nested depth, repeated nameless headers at the same depth form an ordered list belonging to the named property one level above:

```alex
# agents : [agent]

## : agent
name = 'pm'
reasoning = 'high'

### tools : [tool]
- files
- search

## : agent
name = 'qa'
reasoning = 'medium'

### tools : [tool]
- files
- search
- commands
```

Equivalent JSON, retaining imported tool references:

```json
{
  "agents": [
    {
      "name": "pm",
      "reasoning": "high",
      "tools": [
        {
          "$ref": "files"
        },
        {
          "$ref": "search"
        }
      ]
    },
    {
      "name": "qa",
      "reasoning": "medium",
      "tools": [
        {
          "$ref": "files"
        },
        {
          "$ref": "search"
        },
        {
          "$ref": "commands"
        }
      ]
    }
  ]
}
```

The two `##` bodies are anonymous object producers collected into `agents`. A deeper named header belongs to the current anonymous object. The next nameless header at the same depth ends the preceding item and begins its sibling.

A nameless one-hash header uses the same rule at file depth: it begins an anonymous object element of the file's array result. Repeating `#` begins sibling objects without requiring hyphens or braces:

```alex
#
name = 'pm'
reasoning = 'high'

## tools
- files
- search

#
name = 'qa'
reasoning = 'medium'

## tools
- files
- search
- commands
```

Equivalent JSON:

```json
[
  {
    "name": "pm",
    "reasoning": "high",
    "tools": [
      {
        "$ref": "files"
      },
      {
        "$ref": "search"
      }
    ]
  },
  {
    "name": "qa",
    "reasoning": "medium",
    "tools": [
      {
        "$ref": "files"
      },
      {
        "$ref": "search"
      },
      {
        "$ref": "commands"
      }
    ]
  }
]
```

A root array of simple values uses ordinary hyphen items:

```alex
- pm
- coder
- qa
```

Equivalent JSON:

```json
[
  {
    "$ref": "pm"
  },
  {
    "$ref": "coder"
  },
  {
    "$ref": "qa"
  }
]
```

An empty root array is explicit:

```alex
[]
```

Equivalent JSON:

```json
[]
```

An empty source instead produces `{}`. Root arrays require no type annotation. An optional annotation on a nameless `# : T` describes that object element, not the containing array. Once the first structural item selects `{}` or `[]`, ordinary named root properties and root array items cannot be mixed. Direct hyphen items and nameless complex items are also separate array forms and cannot be mixed in the same array in this draft.

## 4. Primitive values and expressions
Concise assignment syntax is literal-oriented. Strings MUST use single quotes; `true`, `false`, `null`, and numbers retain their primitive literal forms. A leading `@` explicitly selects expression grammar when an assignment contains a reference, application, or other computed value:

```alex
reasoning = 'high'
selected = @candidate
```

Equivalent JSON:

```json
{
  "reasoning": "high",
  "selected": {
    "$ref": "candidate"
  }
}
```

Unquoted identifiers are permitted only in expression positions, where they are lexical references rather than implicit text. List items and application arguments already occur in expression positions. Full property bodies identify their grammar from an explicit type such as `text`, from a form selector such as `type`, or from unambiguous syntax:

```alex
# parameters
- planner: agent
- worker: agent

# team : [agent]
- planner
- worker

# orchestration

## planner
completed = @worker
```

Equivalent JSON; `parameters` is module metadata and is not emitted:

```json
{
  "team": [
    {
      "$ref": "planner"
    },
    {
      "$ref": "worker"
    }
  ],
  "orchestration": {
    "planner": {
      "completed": {
        "$ref": "worker"
      }
    }
  }
}
```

`@` is an expression introducer, not a reference operator. It is recognized only as the first non-whitespace character of a concise value or untyped primitive property body, is not included in the resulting expression, and applies through the newline at delimiter depth zero. Callable application uses juxtaposition and associates left to right; parentheses change grouping. In a hash-scoped text body, `@` is an ordinary text character. A concise text value uses a single-quoted string.

## 5. Text
Alex has exactly two text syntaxes.

### 5.1 Hash-scoped text
A property declared as `text` consumes its body as delimiter-free text:

```alex
# instructions : text
Inspect the repository before changing it.

Run relevant tests before finishing.

# attempts : int
3
```

Equivalent JSON:

```json
{
  "instructions": "Inspect the repository before changing it.\n\nRun relevant tests before finishing.",
  "attempts": 3
}
```

The annotation is optional when the body is unambiguously prose:

```alex
# system-prompt
Reply to every request with exactly: Hello, world!
```

Equivalent JSON:

```json
{
  "system-prompt": "Reply to every request with exactly: Hello, world!"
}
```

The inferred and annotated forms have identical semantics. `: text` remains useful for documentation or when text begins with syntax that would otherwise select another body grammar.

Call-shaped text does not select a hidden expression or operation grammar:

```alex
# literal
add 'this is text'

# operations
- add 'this is an operation application'
```

`literal` materializes as the text `"add 'this is text'"`. `operations` is a one-item list containing an unapplied expression, which has no standard JSON patch representation until a target contract supplies its meaning. The parser decides only that the ordinary hyphen expression creates a list item.

The `# attempts` header terminates `instructions`. A text body ends before the next valid hash header whose depth is equal to or shallower than its declaration. A deeper hash run is ordinary text. A line whose leading hash would otherwise terminate the body MUST escape it as `\#`; the escape backslash is removed from the produced text.

Indentation is preserved as content and never establishes or ends scope. Exact leading/trailing newline and blank-line normalization remains to be specified.

### 5.2 String literals
Outside a hash-scoped text body, text MUST use Cop-style single-quoted string literals:

```alex
'hello'
'received {result.count} items'
'{"model": "gpt-5.6"}'
```

Equivalent JSON values, one for each expression:

```json
[
  "hello",
  "received {result.count} items",
  "{\"model\": \"gpt-5.6\"}"
]
```

The outer array is documentation grouping; the Alex sample itself does not construct a list.

Double quotes have no delimiter meaning in Alex. This allows JSON text to retain its ordinary double quotes. Escape rules for apostrophes, control characters, and backslashes will follow Cop and must be copied normatively once stabilized.

### 5.3 Interpolation
Both text forms recognize `{name}` and `{value.member}` interpolation. Applications and arbitrary expressions are not permitted inside interpolation; authors bind them to a name first. `{{` and `}}` produce literal braces.

## 6. Identifiers and tokens
Identifiers may contain hyphens:

```ebnf
identifier         = identifier-segment, { "-", identifier-segment } ;
identifier-segment = ( ASCII-LETTER | "_" ),
                     { ASCII-LETTER | DIGIT | "_" } ;
```

An identifier cannot begin or end with `-` or contain `--`. `total-discount` is one identifier; subtraction requires spaces: `total - discount`.

Alex has one comment form: `//` begins a line comment and consumes everything through, but not including, the following newline.

```alex
// Select the current project worker.
selected = @candidate // This comment ends at the newline.
```

Equivalent JSON:

```json
{
  "selected": {
    "$ref": "candidate"
  }
}
```

Line comments are recognized wherever the parser is reading Alex syntax, including between declarations, between list items, and after a complete expression or concise assignment. A comment-only line does not create or terminate hash scope, and retaining its newline prevents adjacent tokens from being joined.

Single-quoted strings are lexical text, so `//` is always literal inside them. Hash-scoped text preserves inline `//`, including URLs and code samples, but excludes a physical line whose first non-whitespace characters are `//`:

```alex
url = 'https://example.com/docs'

# system-prompt : text
Read https://example.com/docs.
// This entire line is a comment and is not part of the prompt.
Preserve // comments in generated examples.
```

Equivalent JSON:

```json
{
  "url": "https://example.com/docs",
  "system-prompt": "Read https://example.com/docs.\nPreserve // comments in generated examples."
}
```

The comment-only line is removed before text normalization and contributes neither its indentation, slashes, contents, nor terminating newline to the text value. It does not terminate the surrounding hash scope. Blank lines before or after it remain ordinary text lines.

A concise string is complete at its closing single quote, so `//` after that quote starts a trailing comment. Authors may use a hash-scoped text property when delimiter-free or multiline text is clearer.

Alex has no block-comment syntax. `/*` and `*/` do not delimit comments, nested or otherwise.

## 7. Core values and types
Core values include `null`, `bool`, unbounded `int`, binary64 `float`, immutable `text`, lists, records, functions, types, module namespaces, and opaque interop values. Core lists and records are persistent immutable values: operations produce new values rather than mutating an existing value. They are deeply const when all transitively contained values are const.

`A | B` is a union type. A value satisfies it when it satisfies at least one member. Following Cop, `T?` is shorthand for `T | null`; `text?` is therefore the preferred spelling of optional text.

List types use the same visual brackets as list values, without a `list` keyword or angle brackets. `[T]` means a list whose elements have type `T`. A callable type is written `(parameter-types) => result-type` and may preserve parameter names when those names are part of the calling contract.

Every value is a function. Literal and structural value syntax denotes a producer function: `'high'` in primitive position denotes a nullary function returning that text, and a structural list denotes a nullary function returning a list. An object-shaped patch is a transformer over an object; in a producer context it is lifted to a nullary producer by applying it to `null`. In a value position, Alex automatically invokes the resulting nullary producer. A function with declared parameters is never invoked implicitly.

Bracketed lists remain available inside expressions. A complex list property uses `-` to prefix every item:

```alex
# names
- 'one'
- 'two'
```

Equivalent JSON:

```json
{
  "names": [
    "one",
    "two"
  ]
}
```

The property `names` contains `['one' 'two']`. At the top level of a bracketed expression, whitespace, newlines, or optional commas separate items rather than applying them. Thus `[files search]` contains two references. An application used as one bracketed item is grouped: `[(make-check 'a') (make-check 'b')]` contains two application results. In a structural list body, each hyphen introduces one item and the rest of that line is an ordinary expression, so `- load 'pm.alex'` requires no grouping. A hyphen is not intrinsically an operation marker; the expected item type determines what the expression produces. Unquoted identifiers in either list form are references, not implicit text.

A list of complex anonymous objects uses nameless child headers rather than braces:

```alex
# agents

##
name = 'pm'

##
name = 'qa'
```

Equivalent JSON:

```json
{
  "agents": [
    {
      "name": "pm"
    },
    {
      "name": "qa"
    }
  ]
}
```

Direct hyphen items and nameless complex items are two representations of list elements. This draft does not allow them to be mixed within one structural list; authors can bind a complex value by name and use its reference in a direct hyphen list when heterogeneous composition is required.

Lists are ordinary values in either form and may be used inline or assigned to a module binding for reuse:

```alex
worker = @make-worker tools

# tools
- read-files
- edit-files
```

Equivalent JSON with the application represented as an LLM function call:

```json
{
  "worker": {
    "type": "function_call",
    "name": "make-worker",
    "arguments": {
      "tools": {
        "$ref": "tools"
      }
    }
  },
  "tools": [
    {
      "$ref": "read-files"
    },
    {
      "$ref": "edit-files"
    }
  ]
}
```

Here `read-files` and `edit-files` are lexical references. A bare `tools` in the named phase of an application is shorthand for `tools = tools`. The equivalent explicit spelling is `tools = [read-files edit-files]`.

Domain values and types—including agents, model IDs, check results, diagnostics, and tools—must come from program declarations or explicit interop contracts.

A named record type is a full property introduced by the `type` form selector:

```alex
# review type
approved: bool
diagnostics: [diagnostic]
```

Equivalent JSON: none. This sample declares a type rather than constructing a value.

This declares property `review` as a type value. The explicit `type` marker distinguishes a static record contract from an ordinary object while the next one-hash declaration delimits its body.

Types may be inferred. Annotations communicate or enforce contracts rather than satisfy a universal requirement.

A record field may provide a default with `field: Type = expression`. Construction may omit that field, in which case its declared default is used. A field without a default remains required. Defaults must satisfy the field type and may refer only to module bindings and earlier fields, keeping their evaluation order explicit.

### 7.1 Object graphs and data-flow consumers

Alex does not have a second literal syntax for graphs. Its ordinary value model already forms an object graph. Every object property is a named edge to its value, and every list position is an indexed edge to its item. Nested values form a tree when every value has one owner; references extend that same representation with sharing and cycles:

```alex
# api
database = @db
authentication = @auth

## fallbacks
- cache
- db

# db
client = @api

# auth
kind = 'oidc'

# cache
kind = 'memory'
```

Equivalent reference-aware JSON:

```json
{
  "api": {
    "database": {
      "$ref": "db"
    },
    "authentication": {
      "$ref": "auth"
    },
    "fallbacks": [
      {
        "$ref": "cache"
      },
      {
        "$ref": "db"
      }
    ]
  },
  "db": {
    "client": {
      "$ref": "api"
    }
  },
  "auth": {
    "kind": "oidc"
  },
  "cache": {
    "kind": "memory"
  }
}
```

Plain JSON cannot reproduce the shared identities or cycle; `$ref` records those edges.

`api.database` is a named edge to the existing `db` object. The two `fallbacks` positions are indexed edges, and `db.client` closes a cycle back to `api`. No `nodes` or `edges` collection is introduced: spelling either one would merely encode a graph as an unnecessarily indirect tree. A consumer or editor can visualize references in any ordinary Alex value, preserving source mappings from displayed edges to the properties or list items that created them.

A data-flow consumer may assign routing meaning to an ordinary object graph. Alex itself sees only data: each child is an object property, and each nested property contains another value or reference. For example, an orchestration consumer may interpret this object as internal outcome routing and expose the result as a black-box agent:

```alex
# parameters
- planner: agent
- worker: agent

# orchestration

## planner
completed = @worker

## worker
question = @planner
```

Equivalent JSON; module parameters are not emitted:

```json
{
  "orchestration": {
    "planner": {
      "completed": {
        "$ref": "worker"
      }
    },
    "worker": {
      "question": {
        "$ref": "planner"
      }
    }
  }
}
```

Alex gives none of these names routing semantics. Each `## name` is an ordinary object property, each nested property name is ordinary data, and each `@` value is an ordinary expression—in this case, a lexical reference. Duplicate properties are ordinary duplicate-property errors. The orchestration consumer may require source-property names to correspond to supplied agent roles, interpret nested property names as outcomes, and require referenced destinations to satisfy its agent contract. Those are target rules, not language rules or source annotations.

Under that particular consumer, the caller, including an interactive user, is outside this structure. An outcome absent from a source object is an outward message from the black-box orchestration. How an initial message selects an internal recipient, and how a reply resumes a suspended interaction, are responsibilities of that consumer. They are not represented by `entry`, `exit`, or synthetic user nodes in the object.

The Alex object has a structural value equivalent to:

```text
{
  planner: {
    completed: worker
  }
  worker: {
    question: planner
  }
}
```

This is the specification's JSON-like structural notation, not additional Alex surface syntax. The references make this value an object graph. The core representation does not invoke its values or assign domain meaning to property names. An orchestration adapter, state-machine library, or another consumer may target-type and interpret the same data according to its own contract.

Unresolved lexical references and duplicate properties are ordinary Alex errors. Constraints such as matching property names to agents, validating possible outcomes, checking destination types, prohibiting cycles, initial dispatch, continuation, and boundary-message behavior belong entirely to the consuming contract.

The Alex editor plugin SHOULD visualize ordinary object graphs directly from their syntax trees. A consumer may contribute a visualization contract that presents selected object properties as labeled routes and shows an orchestration boundary with external input and output ports, but the Alex core MUST NOT infer that view from an identifier or synthesize user, entry, or exit nodes. A generic object-graph view continues to show ordinary property and list-reference edges. Neither view requires embedded Mermaid source or a separately maintained diagram.

### 7.2 References and patch derivation

An identifier expression refers to its lexical binding. Member selection refers to a binding or property through its containing value or module namespace. References preserve the identity of immutable values; evaluating a reference does not deep-copy the referenced object, list, function, patch, or opaque value.

Most patches only replace a few properties. Alex MUST represent that common case directly before requiring an operation vocabulary. Ordinary properties inside a named patch scope describe those changes:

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

The `changes` body is an object-shaped patch. Its concise properties follow the ordinary literal and `@` expression rules. When its properties are representable by JSON Merge Patch, documentation MUST show the merge patch rather than an expanded operation protocol. Dashes are not used because they always construct array items.

Ordered patch applications require separate syntax only when assignment merging is insufficient—for example, to apply another patch first, update the same path more than once, or insert into an existing array without replacing it. Documentation MUST state that requirement before introducing the operation.

This gives ordinary data reusable sharing. A list such as `[common common common]` contains three references to the same immutable value. `apply common` can reuse a named patch as the beginning of an ordered patch sequence; later operations derive a new value while sharing unchanged structure. Semantic equality does not depend on whether an implementation uses structural sharing, but implementations SHOULD preserve it.

Patch scopes additionally provide the target-independent structural operation `apply patch`. This extra operation is necessary when a new patch must build on another patch without copying its assignments. In source it records a reference to that patch. The following example also appends to an existing `labels` array, which JSON Merge Patch cannot do without replacing the array:

```alex
# common
enabled = true
retries = 3

# specialized
- apply common
- add 'labels' 'stable'
```

After expanding the `common` reference, the ordered changes are equivalent to this JSON Patch:

```json
[
  { "op": "add", "path": "/enabled", "value": true },
  { "op": "add", "path": "/retries", "value": 3 },
  { "op": "add", "path": "/labels/-", "value": "stable" }
]
```

The operation order is explicit in the stored list:

```text
[
  apply common
  add 'labels' 'stable'
]
```

`common` is stored as a binding reference rather than expanded into `specialized`; the expansion above is only the standard JSON presentation. `apply` requires that reference to produce a patch value, and applying it never mutates the patch or the value from which derivation began. Patch-reference cycles are errors. A consumer that cannot expand the reference must explicitly choose a reference-aware encoding because JSON Merge Patch and JSON Patch have no reference primitive.

`apply` is a reserved structural patch operation; a target profile supplies the meaning of operations such as the array `add` above. Operations appear as explicit hyphen-prefixed patch items only after a patch context has been established. Constructing, loading, or composing the patch does not execute the sequence. When applied, its items run from top to bottom.

References are what turn ordinary object trees into object graphs. A property or list item that refers to `common` points to the same immutable binding wherever it appears; it does not embed a fresh copy of that object. Pure structural cycles are ordinary graph data and are not patch-application cycles. A cycle that requires recursively invoking producers or applying patches remains an evaluation error.

### 7.3 Target-directed conversions

An expected target type may expose conversions from other source types. A source value keeps its own type until it is consumed in that target context. For example, an analysis integration may declare a conversion from `[analysis.check]` to `agent`. A list of checks remains a list everywhere else, but an orchestration consumer can accept it in a position where that consumer requires an agent:

```alex
# checker
- analysis.no-empty-catches
- analysis.no-blocking-waits
```

Equivalent reference-aware JSON:

```json
{
  "checker": [
    {
      "$ref": "analysis.no-empty-catches"
    },
    {
      "$ref": "analysis.no-blocking-waits"
    }
  ]
}
```

The binding name `checker` does not select the conversion. Its value has type `[analysis.check]`; its use in an orchestration position supplies the expected `agent` type; the imported target contracts supply the eligible conversions.

Implicit conversion is permitted only when there is an expected type and one unique best conversion from the source type to that type. Exact type identity and ordinary subtype compatibility take precedence over conversion. Implicit conversions MUST NOT chain, MUST NOT depend on the spelling of a binding, and MUST NOT be attempted merely to make an otherwise untyped expression compile. No eligible conversion or multiple equally specific conversions is a static error.

A conversion may construct an adapter. Thus `[analysis.check] -> agent` creates one deterministic checker agent containing the list; it does not claim that lists are agents or convert every check into a separate agent. The result alone has type `agent`.

Alex does not require a general cast operator for this feature. Applying a qualified constructor or conversion function is the explicit form—for example, `analysis.checker checks`. This names the intended adapter, remains visible in ordinary application semantics, and resolves ambiguity without introducing unchecked casts. Runtime-checked downcasts, if added later, are a separate language feature.

### 7.4 Module parameters

Every source module denotes an anonymous producer. Without a parameter declaration its callable shape is nullary. A module may declare inputs with one initial `# parameters` form:

```alex
# parameters
- request: text
- implementer: agent
- reviewer: agent
- verify: agent
- max-rounds: int = 3
```

Equivalent JSON: none. `parameters` declares the anonymous module producer's callable contract and is not part of its result.

`# parameters` is metadata on the file's anonymous producer, not a property named `parameters` in the produced `{}` or `[]`. It must precede ordinary module items and may appear only once. It does not participate in root-shape inference. Each hyphen introduces one parameter descriptor consisting of a name, an optional type, and an optional default. A parameter without a default is required. Defaults must type-check against an explicit or inferred parameter type and may refer only to dependencies and earlier parameters.

Parameter names become immutable lexical bindings throughout the remaining module. They do not become fields in the produced object unless the body explicitly stores references to them. No name has injection semantics: a parameter named `coder` is supplied only by an argument at invocation.

Loading and invocation remain separate. `load specifier` returns the module producer without invoking it. The returned value is applied to ordinary positional or named arguments:

```alex
team-configuration = @(
  load 'team.alex'
    coder = selected-coder
)
```

Equivalent JSON function call using the effective hoisted signature:

```json
{
  "type": "function_call",
  "name": "load",
  "arguments": {
    "specifier": "team.alex",
    "coder": {
      "$ref": "selected-coder"
    }
  }
}
```

Parameter hoisting makes this equivalent to first applying `load 'team.alex'` and then applying its returned module producer to `coder = selected-coder`. Missing arguments partially apply the effective callable signature as described in Section 9. Duplicate arguments, unknown or ambiguous named arguments, and incompatible argument types are static errors. Invocation evaluates defaults and the body independently for that application while preserving references to supplied immutable values. Loading a canonical module once does not memoize all invocations to one result.

### 7.5 Build-profile configuration patches

A build profile MAY interpret selected property paths as configuration components. This does not give their names core-language meaning. The profile defines each recognized path's implicit value type, initial value, supported operations, operation signatures, convenience conversions, final validation, and effect on the artifact being built.

A configuration patch uses ordinary property declarations:

- `name [ : type ] = value` is the newline-scoped shortcut for a non-structural property producer. In particular, `reasoning = 'high'` produces the text `'high'` at `reasoning`.
- `# name [ : type ]` opens the full property scope. Its body defines the property's function and ends at the next header of equal or shallower depth.
- A body containing hyphen items is a list producer. Its expected item type determines whether the results are data values, operations, or another callable kind.
- A body containing nameless child headers is a list producer whose elements are the anonymous complex values produced by those children.
- A body containing concise assignments or deeper named headers is an object-shaped patch.

For a component whose implicit value is a permission collection, replacing the whole collection needs only an assigned value. An operation is justified when the patch must preserve the existing collection and append one rule:

```alex
# permissions
- add './tests' 'write' 'deny'
```

Equivalent JSON Patch:

```json
[
  {
    "op": "add",
    "path": "/permissions/-",
    "value": {
      "path": "./tests",
      "access": "write",
      "decision": "deny"
    }
  }
]
```

Here the body produces a one-item list containing an unresolved application of `add`. When the patch is applied to a profile that expects permission operations, the application target-types as one operation and resolves against the `permissions` contract. The JSON Patch shows its effect after that contract is known: append a rule to the existing array. Another component may define a different `add` signature. Operations may use ordinary positional and named arguments. A conditional expression may be a list item; an omitted false branch contributes no operation when the patch is applied.

Value-producing properties directly install producers in the patch tree. Thus:

```alex
# system-prompt
Use concise explanations.
```

Equivalent JSON:

```json
{
  "system-prompt": "Use concise explanations."
}
```

installs a text producer at `system-prompt`. A target profile may define a convenience conversion such as treating that text as a one-item message collection. The target-independent patch representation remains untyped.

A profile MAY provide a typed configuration receiver and an unqualified shorthand when only one receiver is implied. Under an agent profile:

```alex
# system-prompt
Use concise explanations.
```

Equivalent JSON:

```json
{
  "system-prompt": "Use concise explanations."
}
```

patches the `system-prompt` property of the supplied `coder`. The shorthand does not create a second value or configuration scope.

#### 7.5.1 Named configurations and nested paths

A profile MAY support first-class, reusable configuration patches. A first-level hash header creates a property in the file's nameless `{}` patch value. Its target type is inferred from eventual use or from the profile's implicit configuration receiver. Concise assignments belong to the current object. `##` declarations create child properties, `###` declarations create grandchildren, and so on.

For example:

```alex
# pm
reasoning = 'high'

## system-prompt
You are the product manager.

## permissions
- set '.' 'read' 'allow'
```

Equivalent JSON after applying the agent configuration:

```json
{
  "pm": {
    "reasoning": "high",
    "system-prompt": "You are the product manager.",
    "permissions": [
      {
        "path": ".",
        "access": "read",
        "decision": "allow"
      }
    ]
  }
}
```

Under an agent profile whose implicit receiver is `coder`, this creates property `pm` with a configuration targeting the portable `agent` type. It is not an agent instance. Applying it to an agent invokes the assignment producer, applies the text and permission child patches, and produces a new agent value; it does not mutate either input. Concise assignments of an object must appear before its first deeper hash header because that header changes the current structural scope.

The binding or property name does not participate in target inference. The profile MUST validate every operation and nested path against the target type's configuration contract. A consumer declares the target type it accepts and rejects a configuration for another type. When that expected type is an interface implemented by multiple constructible values, the profile may use the patch's operations and paths to select the unique compatible construction contract. No match or multiple equally specific matches is a static error. Named configuration values may be reused, stored in collections, selected through imported namespaces, and composed without changing their meaning. Loading a module never applies its patch implicitly.

A file containing one configuration represents a nameless `{}` patch value. Its concise assignments and full hash properties address the implicit receiver directly:

```alex
reasoning = 'high'

# system-prompt
Plan the requested work. Do not modify files.

# permissions
- set '.' 'read' 'allow'
```

Equivalent JSON after applying the anonymous agent configuration to `null`:

```json
{
  "reasoning": "high",
  "system-prompt": "Plan the requested work. Do not modify files.",
  "permissions": [
    {
      "path": ".",
      "access": "read",
      "decision": "allow"
    }
  ]
}
```

Under an agent profile, this file is statically validated as an applicable agent configuration. An arbitrary module does not satisfy that contract. Loading remains inert; passing the loaded value where that configuration contract is required applies it.

The profile MUST diagnose unknown paths when it requires a closed configuration schema, unknown operations, invalid arguments, incompatible direct and anonymous list forms, and a final value that violates the component contract. Hyphen-prefixed applications are list elements whose expected item type determines whether they produce operations or ordinary values. Core parsing retains paths, primitive values, list items, anonymous elements, applications, arguments, and order; profile interpretation supplies only the documented build semantics.

## 8. Functions and blocks
A named module function places its parameters in its declaration and delimits its body with braces:

```alex
# choose(condition, left, right) {
    if condition {
        left
    } else {
        right
    }
}
```

Equivalent JSON tool definition:

```json
{
  "type": "function",
  "name": "choose",
  "description": "Returns left when condition is true; otherwise returns right.",
  "parameters": {
    "type": "object",
    "properties": {
      "condition": {},
      "left": {},
      "right": {}
    },
    "required": [
      "condition",
      "left",
      "right"
    ],
    "additionalProperties": false
  }
}
```

Its final expression is its value; an empty body produces `null`. This is the normal way to produce a function result. `return expression` exits the current function early when a result must escape nested control flow. An optional `: type` after the parameters states the result contract.

Anonymous function values use an arrow between the parameter list and their value:

```alex
items.map ((item) => transform item)
```

Equivalent JSON function call:

```json
{
  "type": "function_call",
  "name": "items.map",
  "arguments": {
    "transform": {
      "type": "function",
      "name": "anonymous",
      "description": "Applies transform to one item.",
      "parameters": {
        "type": "object",
        "properties": {
          "item": {}
        },
        "required": [
          "item"
        ],
        "additionalProperties": false
      }
    }
  }
}
```

An anonymous function whose body needs statements uses `(parameters) => { ... }`. The arrow is necessary there because no named module declaration establishes the function body. Named functions use their hash declaration and braces. Indentation inside braces is formatting only.

### 8.1 Predicate functions
A function returning `bool` may combine conditions with ordinary boolean operators:

```alex
# accepted(review, verification) : bool {
    review.approved && verification.passed
}
```

Equivalent JSON tool definition:

```json
{
  "type": "function",
  "name": "accepted",
  "description": "Returns whether the review is approved and verification passed.",
  "parameters": {
    "type": "object",
    "properties": {
      "review": {},
      "verification": {}
    },
    "required": [
      "review",
      "verification"
    ],
    "additionalProperties": false
  }
}
```

`&&` and `||` evaluate left to right with short-circuiting. First-class relational predicates and query syntax for checks remain to be specified separately; they will use the same expression, type, and module systems rather than a special condition-list syntax.

When `name = expression` encounters no visible local named `name`, it introduces a lexical local. A later assignment updates that binding. The binding's type is inferred or explicitly stated when introduced and never changes:

```alex
count = 0
count = count + 1
count = 'one'             // type error
```

Equivalent JSON: none. The sample is intentionally ill-typed and cannot be evaluated.

`const name = expression` introduces a local that cannot be reassigned:

```alex
const configuration = load-configuration
```

Equivalent JSON function call:

```json
{
  "type": "function_call",
  "name": "load-configuration",
  "arguments": {}
}
```

`const` is optional. It prevents rebinding and requires a deeply immutable initializer. Constness is transitive: a list or record is const only when all reachable items and fields are const. Core numbers, booleans, text, and recursively const collections and records are const by construction. A program or interop contract may mark an opaque type const only when no mutation is observable through the Alex value.

Constness is not purity. A deeply const function or capability value may perform declared external effects when applied; invocation does not mutate the function value itself. Effects and capability authorization are checked separately.

Concurrency introduces no separate `shareable` property. Only deeply const values may cross an execution boundary. Concurrent executions receive value snapshots rather than mutable binding cells. A stateful opaque value that is not const cannot cross that boundary. Specialized concurrent mutable primitives are outside this draft and require explicit future design.

An assignment to a misspelled name could otherwise introduce a new local. Implementations SHOULD diagnose unused locals and assignments whose names closely resemble visible bindings. A future strict profile may require explicit declarations in ambiguity-prone scopes.

### 8.2 Loop accumulators
An undeclared name used with `+=` inside a loop introduces a loop-scoped accumulator. The compiler infers its type from the addition and initializes it once, on loop entry, with that type's additive identity. The accumulator is visible throughout the loop, including above its textual `+=`, and retains its value across iterations:

```alex
for item in items {
    consume previous = collected
    collected += item
}
```

Equivalent JSON: none in isolation. The loop updates local execution state and does not itself construct a fixed JSON value.

A named record type is callable as its constructor. Named arguments initialize its fields and must satisfy its declared types:

```alex
(
  review
    approved = true
    diagnostics = []
)
```

Equivalent JSON function call:

```json
{
  "type": "function_call",
  "name": "review",
  "arguments": {
    "approved": true,
    "diagnostics": []
  }
}
```

A callable contract may appear directly in a parameter descriptor:

```alex
# parameters
- verifier: (change: text) => review
```

Equivalent JSON: none. This is module parameter metadata containing a callable type.

Applying a record type as a constructor or referring to a function type are core type-system operations; no generated constructor or domain package is implied.

Programs SHOULD NOT introduce a named callable type solely to adapt a domain value into a function. Passing the domain value and explicitly applying the operation that consumes it preserves the domain vocabulary and avoids an implementation-focused module section. Named callable types remain appropriate when the callable contract itself is independently meaningful and reused.

Core additive identities are `0` for numbers, `''` for text, and `[]` for lists. Libraries may define an additive identity together with `+` for their own types. Missing or ambiguous identities are compile-time errors.

This implicit declaration is deliberately narrow: it applies only to undeclared `+=` targets inside loops. Other compound assignments require an existing binding. Once inferred, an accumulator's type is fixed. Thus a `[diagnostic]` accumulator cannot later receive a number or text value.

Nontrivial helper functions and independently meaningful policies SHOULD be declared as named module bindings rather than nested anonymous functions. This keeps important subroutines visible and reusable. Implementations MUST NOT require extraction of trivial one-use expressions.

## 9. Application and callable values
Juxtaposition applies a callable to the value that follows it:

```alex
function value
reviewer request = prompt change = change
```

Equivalent JSON function calls:

```json
[
  {
    "type": "function_call",
    "name": "function",
    "arguments": {
      "arg1": {
        "$ref": "value"
      }
    }
  },
  {
    "type": "function_call",
    "name": "reviewer",
    "arguments": {
      "request": {
        "$ref": "prompt"
      },
      "change": {
        "$ref": "change"
      }
    }
  }
]
```

Application is left-associative, as in ordinary mathematical notation. Consequently `f a b` means `(f a) b` and directly expresses successive partial application. Parentheses change that order: `f (a b)` first applies `a` to `b`, then supplies the result to `f`. Parentheses are optional when left association already expresses the intended order.

Application binds more tightly than infix and conditional operators. A positional argument is a primary or grouped expression; a nested application must therefore be grouped. For example, `transform item + offset` means `(transform item) + offset`, while `transform (item + offset)` supplies the sum as its argument.

Arguments may be positional or named, and an application chain may use both. Positional arguments MUST precede named arguments and bind in the callable contract's declared order. Named arguments use `name = value` and may appear in any order. A named argument's value is one primary or grouped expression; a computed value such as another application or conditional uses parentheses. A parameter MUST NOT be supplied more than once, whether by position or name. Unknown names and incompatible arguments are errors. Once the first named argument appears, a bare identifier matching an unsupplied parameter may abbreviate `name = name`; other positional arguments are forbidden.

A newline at delimiter depth zero terminates an application. To format an application across lines, group the entire expression:

```alex
result = @(
  reviewer
    request = prompt
    change = change
)
```

Equivalent JSON function call:

```json
{
  "type": "function_call",
  "name": "reviewer",
  "arguments": {
    "request": {
      "$ref": "prompt"
    },
    "change": {
      "$ref": "change"
    }
  }
}
```

The parentheses, not indentation, keep the expression open. The same expression may be written on one line without them. Parentheses also delimit parameter declarations, callable types, anonymous-function parameters, and any expression whose association must change. Curly braces delimit blocks and records; they never imply application.

Functions and interop bindings implement the core callable protocol. Programs may define callable contracts and return function values from ordinary functions. The demo passes typed `agent` values through workflows and applies the module's interop binding explicitly; the core language still has no agent invocation rule.

### 9.1 Partial application and parameter hoisting

Supplying fewer than the required parameters partially applies a callable. The result is another callable that captures the supplied arguments and exposes the unsatisfied parameters in their declared order. Optional parameters do not remain required; when their callable layer is invoked without them, their defaults are evaluated normally.

Parameter hoisting exposes parameters from a statically known callable result as additional parameters of the producing callable. For example:

```text
f: (A, B) => (C, D) => R
```

has the effective invocation signature `(A, B, C, D) => R`, while retaining its original staged callable type. These application chains are valid:

```alex
f a                 // effective result: (B, C, D) => R
f a b               // effective result: (C, D) => R
f a b c             // effective result: (D) => R
f a b c d           // result: R
```

Equivalent JSON function calls:

```json
[
  {
    "type": "function_call",
    "name": "f",
    "arguments": {
      "arg1": {
        "$ref": "a"
      }
    }
  },
  {
    "type": "function_call",
    "name": "f",
    "arguments": {
      "arg1": {
        "$ref": "a"
      },
      "arg2": {
        "$ref": "b"
      }
    }
  },
  {
    "type": "function_call",
    "name": "f",
    "arguments": {
      "arg1": {
        "$ref": "a"
      },
      "arg2": {
        "$ref": "b"
      },
      "arg3": {
        "$ref": "c"
      }
    }
  },
  {
    "type": "function_call",
    "name": "f",
    "arguments": {
      "arg1": {
        "$ref": "a"
      },
      "arg2": {
        "$ref": "b"
      },
      "arg3": {
        "$ref": "c"
      },
      "arg4": {
        "$ref": "d"
      }
    }
  }
]
```

The final chain preserves the staged behavior of first applying `f a b` and then applying its callable result to `c` and `d`. Parameter hoisting changes application and the effective signature presented by tooling; it does not make `(A, B) => (C, D) => R` type-identical to `(A, B, C, D) => R`, erase closure boundaries, or reorder effects.

Application evaluation proceeds layer by layer. The runtime evaluates the callee and the arguments consumed by its current callable layer from left to right, invokes that layer, and only then evaluates arguments hoisted from the returned callable. If required parameters remain when supplied arguments end, the runtime returns a partial callable. If arguments remain but the produced result is not callable, the application is invalid.

Hoisting may continue recursively through any number of statically known callable-result layers. It is unavailable past a result whose callable contract is unknown or ambiguous. Implementations MUST NOT attempt runtime argument guessing to make an otherwise invalid application succeed.

Named parameters participate in the effective signature. A flattened application chain cannot bind a parameter from a later callable layer while an earlier layer still has an unsatisfied required parameter; this preserves staged evaluation rather than capturing later-layer argument expressions prematurely. Within the reachable layer, named arguments may appear in any order. If two callable layers declare the same parameter name, a flattened named argument with that name is ambiguous and is a static error. Authors resolve the collision with explicit staging:

```alex
first-stage = @outer options = first
result = @first-stage options = second
```

Equivalent JSON function calls:

```json
[
  {
    "type": "function_call",
    "name": "outer",
    "arguments": {
      "options": {
        "$ref": "first"
      }
    }
  },
  {
    "type": "function_call",
    "name": "first-stage",
    "arguments": {
      "options": {
        "$ref": "second"
      }
    }
  }
]
```

Positional arguments remain unambiguous because layers are flattened in producer-to-result order. Signature help and diagnostics SHOULD display the effective hoisted signature while retaining visible layer boundaries.

### 9.2 Module loading through parameter hoisting

`load specifier` demonstrates the general rule rather than defining a special variadic overload. Its declared parameter is the specifier, and its result is the loaded artifact producer. When that producer has parameters, they are hoisted into `load`'s effective signature:

```alex
(
  load 'pm.alex'
    model = planning-model
    reasoning = 'high'
)
```

Equivalent JSON function call:

```json
{
  "type": "function_call",
  "name": "load",
  "arguments": {
    "specifier": "pm.alex",
    "model": {
      "$ref": "planning-model"
    },
    "reasoning": {
      "$ref": "high"
    }
  }
}
```

This is semantically equivalent to:

```alex
pm-module = @load 'pm.alex'
pm-module model = planning-model reasoning = 'high'
```

Equivalent JSON function calls:

```json
[
  {
    "type": "function_call",
    "name": "load",
    "arguments": {
      "specifier": "pm.alex"
    }
  },
  {
    "type": "function_call",
    "name": "pm-module",
    "arguments": {
      "model": {
        "$ref": "planning-model"
      },
      "reasoning": {
        "$ref": "high"
      }
    }
  }
]
```

The specifier must still be statically available to the artifact host so the compiler can discover the returned producer's contract. A parameterized module loaded without its arguments remains a callable value; using that value where an agent, configuration, or other non-callable result is required is a static error.

Positional arguments use the same rule, so `load 'pm.alex' planning-model high` is a single application chain spanning both callable layers. Juxtaposition, rather than commas or colons, separates positional arguments.

## 10. Control flow and failure
`if` and `match` are expressions. Successful branches must produce compatible values.

The compact conditional expression `condition ? when-true : when-false` evaluates only the selected branch. Its condition MUST be `bool`, and both result branches MUST have compatible types. When `: when-false` is omitted, a false condition produces `null`; the result type is therefore optional. Build profiles may interpret that omitted branch as a no-op when the selected expression is a conditional configuration instruction.

```alex
# system-prompt
- model.supports-reasoning ? add 'Reasoning guidance.' : add 'General guidance.'
```

After evaluating the condition and selecting the prompt-array contract, the effect is one of these JSON Patches:

```json
[
  {
    "op": "add",
    "path": "/system-prompt/-",
    "value": "Reasoning guidance."
  }
]
```

```json
[
  {
    "op": "add",
    "path": "/system-prompt/-",
    "value": "General guidance."
  }
]
```

`for` and `while` execute their bodies repeatedly. `break` exits the nearest loop and `continue` begins its next iteration. A loop has no `else` clause. An early successful function result uses `return`, leaving code after the loop to handle exhaustion explicitly:

```alex
for attempt in 1..3 {
    result = try-once
    if result.accepted {
        return result
    }
}

fail 'no attempt succeeded'
```

Equivalent JSON: none. The sample describes control flow and may terminate with failure instead of producing a value.

`fail value` terminates the current execution abnormally and may appear where any result type is expected.

## 11. Suspension and concurrency
Alex uses direct-style suspension. An application may suspend its lightweight execution and later resume with an ordinary result. There is no `async` or `await` syntax.

Sequential applications remain sequential. Concurrency is explicit because it changes evaluation:

```alex
results = (
  parallel
    review = (reviewer change)
    tests = (tests-pass change)
)
```

Equivalent JSON function call:

```json
{
  "type": "function_call",
  "name": "parallel",
  "arguments": {
    "review": {
      "type": "function_call",
      "name": "reviewer",
      "arguments": {
        "change": {
          "$ref": "change"
        }
      }
    },
    "tests": {
      "type": "function_call",
      "name": "tests-pass",
      "arguments": {
        "change": {
          "$ref": "change"
        }
      }
    }
  }
}
```

`parallel` is a core form that starts named expressions as sibling executions and returns their results as a record. `race` is the corresponding first-completion form. Both have structured lifetimes and propagate cancellation to active children.

Only deeply const values may cross into sibling executions. The runtime snapshots values, not mutable lexical binding cells. There is no separate shareability category in this draft.

## 12. Interop and transpilation
An interop binding gives a symbolic external operation an Alex callable contract:

```alex
# run interop 'agent.run': (
    agent: agent
    request: text
    context: text = ''
    feedback: [text] = []
) => result
```

Equivalent JSON tool definition:

```json
{
  "type": "function",
  "name": "agent.run",
  "description": "Runs an agent through the selected interop implementation.",
  "parameters": {
    "type": "object",
    "properties": {
      "agent": {
        "description": "An Alex agent value."
      },
      "request": {
        "type": "string"
      },
      "context": {
        "type": "string",
        "default": ""
      },
      "feedback": {
        "type": "array",
        "items": {
          "type": "string"
        },
        "default": []
      }
    },
    "required": [
      "agent",
      "request"
    ],
    "additionalProperties": false
  }
}
```

`interop` is a general language boundary. The core front end knows how to parse and type-check the declaration, but the symbol `agent.run` is opaque to it. In particular, that symbol does not add an agent primitive, agent loop, model API, tool registry, or harness SDK to the language or core runtime.

The typed intermediate representation retains the interop symbol, arguments, result contract, and application sites. A separately selected interop transpiler claims the symbol and lowers it to its external target. Different transpilers may map the same operation to Codex, Claude, GitHub Copilot, or another existing harness without changing the Alex source. An interop transpiler may emit source code, configuration plus a driver, direct SDK calls, or another executable artifact suitable for its target.

Interop transpilers, not the core compiler, understand target-specific model identifiers, tools, reasoning controls, sessions, result formats, credentials, and SDK behavior. A transpiler MUST report an unresolved operation or a contract feature it cannot implement faithfully. It MUST NOT silently reinterpret an unsupported option. The mechanism for selecting and configuring transpilers belongs to the build/interop layer and is outside the source-language grammar.

Applying an interop binding uses ordinary application syntax and direct-style suspension. The application may be effectful; its declared type describes values, while a future effect system may describe its effects. An interop implementation receives no language privilege beyond the explicitly bound operation and the authority granted to the generated artifact.

## 13. Dependencies and visibility
The standard artifact host provides the value-producing expression `load specifier`. Its argument MUST be statically available text. The host resolves the canonical artifact, selects a registered loader, and returns that loader's typed value at the expression position. The standard `.alex` loader returns the Alex module's anonymous producer:

```alex
# parameters
- coder: agent

# team
- load 'pm.alex'
- coder
- load 'qa.alex'
```

Equivalent JSON with load applications represented as function calls:

```json
{
  "team": [
    {
      "type": "function_call",
      "name": "load",
      "arguments": {
        "specifier": "pm.alex"
      }
    },
    {
      "$ref": "coder"
    },
    {
      "type": "function_call",
      "name": "load",
      "arguments": {
        "specifier": "qa.alex"
      }
    }
  ]
}
```

`load` does not derive or inject a local binding name. Because it is an expression, the surrounding expected type applies normally; in this example, a team profile may target-type each returned Alex module patch as an agent. Here `coder` is a declared module parameter for the harness's current worker. Its value has the general `agent` type, as do the product manager and QA members; the role-specific name prevents the worker from being confused with that broader contract.

A caller that needs a reusable name can bind the result explicitly:

```alex
pm = @load 'pm.alex'
```

Equivalent JSON function call:

```json
{
  "type": "function_call",
  "name": "load",
  "arguments": {
    "specifier": "pm.alex"
  }
}
```

Relative specifiers resolve from the loading file. A bare relative filename such as `pm.alex` and `./pm.alex` identify the same sibling file. Package specifiers use the selected project resolver. A canonical artifact initializes once, repeated `load` expressions return references to the same immutable loaded value, and dependency cycles are errors in this draft.

Loaders are extensible and typed. For example, a C# analysis integration may load a compiled project analyzer and return `analysis.check`. Alex's core parser does not parse C#, infer a check from its filename, or know how a check executes. The same boundary may support an optional domain-specific language when a project deliberately selects one. Loader selection and output contracts are part of the selected project toolchain; missing or ambiguous loaders are static errors.

The literal-argument restriction keeps the dependency graph available before ordinary evaluation. Interpolation, computed paths, and runtime-dependent specifiers are errors. `load` is a standard artifact-host expression rather than a domain operation; it never applies, executes, or target-types the loaded value on its own.

The namespace-oriented form uses an ordinary module binding named `uses`. It may occur anywhere among the module's bindings:

```alex
report = @check.run quality-check

# uses
- './check.alex'
- './research-agent.alex'
```

Equivalent JSON with the report application represented as a function call:

```json
{
  "report": {
    "type": "function_call",
    "name": "check.run",
    "arguments": {
      "check": {
        "$ref": "quality-check"
      }
    }
  },
  "uses": [
    "./check.alex",
    "./research-agent.alex"
  ]
}
```

This is not a special kind of declaration. The Alex parser produces a binding named `uses` whose value is `['./check.alex' './research-agent.alex']`. The standard module host scans the complete module and reads that constant list before resolving or evaluating module bindings. Source order therefore does not constrain dependency visibility. Unlike inline `load`, this form derives namespace names and introduces them throughout the module.

Package names become namespace names directly. A relative file specifier derives its namespace by removing the directory and conventional `.alex` suffix. Thus the example introduces `check` and `research-agent`. Relative paths resolve from the using file. A canonical module initializes once; dependency cycles are errors in this draft.

Every item must be statically available text. Interpolation and computed entries are errors under the standard module host because dependencies must be known before ordinary evaluation. Name collisions are diagnostics. Alias syntax is intentionally deferred until a concrete collision or naming problem requires it.

`uses` has no special meaning to the core evaluator, just as `main` has no special meaning to the core evaluator. Hosts that implement a different dependency mechanism may ignore it. The standard host behavior is nevertheless specified so Alex modules are portable.

Style guidance is to place `uses` at the end so human-facing content and the module's primary values appear first. A module may place it elsewhere when dependencies deserve greater prominence.

The standard host does not implicitly inherit a `uses` binding from the filesystem's parent folders. Ambient folder dependencies would make module meaning location-dependent and require inheritance, shadowing, and workspace-boundary rules. A separate project manifest may resolve and version packages but MUST NOT inject unmentioned namespaces into source modules. A future explicit dependency-bundle facility may abbreviate common dependency sets.

For an object-producing module, its first-level bindings form the namespace seen through a namespace-oriented dependency. An array-producing module has no result-property namespace because its elements are anonymous values rather than bindings. Every module has an anonymous producer represented by its parameter declaration and complete structural source; `load specifier` returns that producer directly. Invoking it yields the nameless `{}` or `[]` value selected by the source structure. No binding or property is implicitly named after the file. There are no intrinsically named import or export declarations. A later design may add private module bindings if real programs require them.

## 14. Language, runtime, libraries, interop, and targets
The boundary is normative:

| Layer | Responsibility |
|---|---|
| Language | Text, values, types, patches, object graphs, bindings, predicates, queries, functions, application, control flow, modules, concurrency forms, and the generic typed `interop` boundary |
| Front end and IR | Parsing, type checking, ordinary lowering, and preservation of symbolic interop operations without target SDK knowledge |
| Runtime support | Direct-style execution, suspension, failure propagation, cancellation, and the general mechanics required by generated artifacts |
| Core library | General text, collections, results, diagnostics, durations, and utilities |
| Program modules and artifact loaders | Domain contracts and typed values, including agents, externally authored checks, workflow policies, and source providers |
| Future packages | Program modules published for reuse without acquiring additional language privileges |
| Interop transpiler | Target-specific lowering of symbolic operations to SDK calls, configuration, drivers, native APIs, or other external mechanisms |
| Target | The existing harness or platform that performs the external operation |

The reference demo assumes no domain packages. Its local agent module declares both ordinary Alex types and one interop binding:

```alex
# run interop 'agent.run': (
    agent: agent
    request: text
    context: text = ''
    feedback: [text] = []
) => result
```

Equivalent JSON tool definition:

```json
{
  "type": "function",
  "name": "agent.run",
  "description": "Runs an agent through the selected interop implementation.",
  "parameters": {
    "type": "object",
    "properties": {
      "agent": {
        "description": "An Alex agent value."
      },
      "request": {
        "type": "string"
      },
      "context": {
        "type": "string",
        "default": ""
      },
      "feedback": {
        "type": "array",
        "items": {
          "type": "string"
        },
        "default": []
      }
    },
    "required": [
      "agent",
      "request"
    ],
    "additionalProperties": false
  }
}
```

The same source-level operation can be handled by different interop transpilers. The agent module does not contain the model/tool loop; an existing target harness does. Ordinary Alex code constructs the `agent` type directly:

```alex
(
  agent.agent
    model = 'gpt-5.6'
    reasoning = 'high'
    system-prompt
    tools
)
```

Equivalent JSON function call:

```json
{
  "type": "function_call",
  "name": "agent.agent",
  "arguments": {
    "model": "gpt-5.6",
    "reasoning": "high",
    "system-prompt": {
      "$ref": "system-prompt"
    },
    "tools": {
      "$ref": "tools"
    }
  }
}
```

The type construction, strings, records, lists, named arguments, and name lookup are language features. The meaning of the `agent.agent` fields is established by the local module's contract. Their target-specific interpretation is established by the interop transpiler. Publishing the module later as a package changes dependency resolution and distribution, not language privileges.

Domain modules MUST NOT gain undeclared access to model, process, filesystem, or network effects. Every such boundary must be represented by an interop operation or another explicitly specified capability mechanism. Target SDK dependencies belong to interop transpilers, never to the core front end.

## 15. Entry points
The core language does not reserve `main`, `prompt`, or any other module binding. A generated CLI runner may invoke `main`; another build profile may define prompt-only execution. Entry selection is build-and-runner policy.

## 16. Grammar sketch
```ebnf
module               = [ module-parameters ], module-value ;
module-value         = object-root | simple-array-root
                     | object-array-root | empty-array-root ;
object-root          = { module-item } ;
simple-array-root    = list-item, { newline, list-item } ;
object-array-root    = root-anonymous-property,
                       { root-anonymous-property } ;
root-anonymous-property = "#",
                       [ space, ":", space, type-expression ],
                       newline, property-body ;
empty-array-root     = "[", "]" ;
module-item          = concise-property | property-declaration
                     | named-function | type-declaration
                     | interop-declaration ;
module-parameters    = "#", space, "parameters", newline,
                       parameter-item, { newline, parameter-item } ;
parameter-item       = "-", space, parameter-descriptor ;
concise-property     = identifier, [ ":", type-expression ],
                       "=", inline-value, newline ;
inline-value         = primitive-value
                     | "@", expression ;
primitive-value      = "null" | boolean | number | string-literal ;
property-declaration = property-header, newline, property-body ;
property-header      = structural-depth,
                       [ space, identifier ],
                       [ space, ":", space, type-expression ] ;
structural-depth     = "#", { "#" } ;
property-body        = text-body | list-body
                      | object-body | anonymous-items | primitive-body
                      | empty ;
primitive-body       = primitive-value | "@", expression ;
list-body            = list-item, { newline, list-item } ;
list-item            = "-", space, expression ;
anonymous-items      = anonymous-property,
                       { anonymous-property } ;
anonymous-property   = structural-depth,
                       [ space, ":", space, type-expression ],
                       newline, property-body ;
object-body          = { concise-property | property-declaration } ;
text-body            = text-body-line, { newline, text-body-line } ;
text-body-line       = text-comment-line | text-line ;
text-comment-line    = { space | tab }, line-comment ;
text-line            = { text-character | escaped-leading-hash } ;
escaped-leading-hash = "\\#" ;

type-declaration     = structural-depth, space, identifier,
                       space, "type", newline,
                       { record-field, newline } ;
named-function       = structural-depth, space, identifier, parameters,
                       [ ":", type-expression ], block ;
list-expression      = "[", [ list-element,
                       { list-separator, list-element } ], "]" ;
list-element         = primary-expression | grouped-expression ;
list-separator       = space | newline | "," ;
parameter-descriptor = identifier, [ ":", type-expression ],
                       [ "=", expression ] ;
record-field         = identifier, ":", type-expression,
                       [ "=", expression ] ;

string-literal       = "'", { string-character | interpolation }, "'" ;
line-comment         = "//", { any-character-except-newline } ;
interpolation        = "{", identifier, { ".", identifier }, "}" ;
interop-declaration  = structural-depth, space, identifier,
                       space, "interop", string-literal,
                       ":", function-type ;

anonymous-function   = parameters, "=>", ( expression | block ) ;
function-type        = "(", [ function-type-parameters ], ")",
                       "=>", type-expression ;
function-type-parameters = parameter-descriptor,
                       { separator, parameter-descriptor } ;
list-type            = "[", type-expression, "]" ;
optional-type        = type-expression, "?" ;
parameters           = "(", [ parameter-items ], ")" ;
parameter-items      = parameter-descriptor,
                       { separator, parameter-descriptor } ;
block                = "{", { block-item }, "}" ;
block-item           = const-binding | assignment
                     | compound-assignment | return-statement
                     | expression ;
const-binding        = "const", identifier, [ ":", type-expression ],
                       "=", expression ;
assignment           = identifier, "=", expression ;
compound-assignment  = identifier, "+=", expression ;
return-statement     = "return", expression ;

application-expression = primary-expression,
                       { application-separator,
                         application-argument } ;
application-separator = space | grouped-newline
                     | adjacency-before-group ;
application-argument = primary-expression
                     | identifier, "=", primary-expression ;
grouped-expression   = "(", expression, ")" ;
conditional-expression = expression, "?", expression,
                       [ ":", expression ] ;
separator            = "," | newline ;
```

Structural depth is resolved across the declaration sequence. After optional module metadata, the first value-producing form selects the module result shape. A named one-hash declaration or concise property selects an object result. A nameless one-hash declaration selects an array result and begins its first anonymous object element. A top-level hyphen selects an array result of direct expression elements. The complete source `[]` selects an empty array result. An otherwise empty module selects an empty object result. None of the array forms requires a type annotation; an annotation on a nameless root header applies to its element.

A named declaration of depth `N > 1` becomes a property of the nearest preceding named or anonymous declaration of depth `N - 1`. An anonymous declaration of depth `N > 1` appends an element to the list owned by the declaration at depth `N - 1`. Repeated anonymous declarations at the same depth are sibling elements in source order. For an object-array root, repeated nameless declarations at depth one are sibling root elements, and their named children begin at depth two. An increase of more than one level is invalid. A declaration at the same or shallower depth closes the preceding property and deeper structural context.

After selection, object-root forms and array-root forms cannot be mixed. A simple-array root cannot mix direct hyphen items with nameless complex items. An object-array root cannot declare ordinary named root properties. An array-producing module consequently has no result-property namespace; its elements may still reference parameters, lexical bindings supplied by the environment, and loaded values.

Application is parsed by syntax and associates left to right; it never depends on callable arity, overload resolution, or target typing. A positional argument is one primary or grouped expression. A named argument is `name =` followed by one primary or grouped expression. Juxtaposition normally includes whitespace; a parenthesized group may also immediately follow its callee, so `f(x)` and `f (x)` have the same grouping. An application nested as one argument uses parentheses: `f (g x)`. At the top level inside `[...]`, whitespace separates list elements instead; an element that is itself an application is grouped.

The optional `module-parameters` form is recognized only as the first declaration in a source module. It parameterizes the file's anonymous producer and emits no property or patch operation. Its descriptors introduce immutable lexical bindings over all subsequent module items. Elsewhere, `parameters` remains available as an ordinary identifier and receives no special behavior.

Outside `string-literal` and `text-body`, the lexer discards `line-comment` while retaining its terminating newline. Comments may occur wherever whitespace is accepted and after a syntactically complete construct on a line. There is no block-comment token. Inside a string literal, the two slash characters are ordinary text.

Within `text-body`, `text-comment-line` takes precedence over the otherwise unrestricted `text-line`. The implementation removes that complete physical line, including its newline, before applying the text body's newline normalization. A `//` sequence after any non-whitespace text character remains part of `text-line`; it does not begin a trailing comment in hash-scoped text.

A concise property ends at the first newline at delimiter depth zero and belongs to the current object. An `@` expression ends there too, except that its grouped and bracketed subexpressions may contain newlines until their matching delimiter. A multiline application therefore groups the complete expression; indentation inside that group remains non-semantic. A concise property must precede that object's first deeper hash declaration because the deeper header changes the current scope. Indentation never creates or terminates a scope.

A text body's terminator is the next valid hash header of equal or shallower depth. A deeper hash run is text. `\#` at the beginning of a line forces a literal leading hash and loses its escape backslash. A hyphen body is always a list producer. Nameless child headers produce a list of complex values. Concise assignments and named deeper headers form an object-shaped value or patch. Unmarked content is text even when it resembles an application; computed scalar values use a leading `@`. An explicit type or form selector takes precedence over body-shape inference.

A concise property's value MUST be `null`, a Boolean or numeric literal, a single-quoted string literal, or an expression introduced by `@`. Unquoted identifiers are therefore rejected in concise value position instead of falling back to text. Hash-scoped text remains delimiter-free.

The `-` prefix always introduces a list item. `- load 'pm.alex'`, `- make-check value`, and `- add value` therefore have the same structural shape. Their expected item types determine what the applications produce; the parser never infers a hidden list from application-shaped text.

## 17. Syntax rationale
| Syntax | Distinction expressed |
|---|---|
| `name [ : type ] = value` | assigns a newline-scoped non-structural property; text values require single quotes |
| `# name [ : type ]` | opens a full property scope whose body defines its function |
| `# name : text` | introduces delimiter-free text terminated by hash scope rather than indentation |
| `# name`, `## child`, `### grandchild`, ... | carries property hierarchy without indentation |
| nameless `#` at file depth | selects `[]` and appends an anonymous object element to the file result |
| nameless `##`, `###`, ... | appends an anonymous complex value to its parent property's list |
| top-level `- value` | selects `[]` and adds a direct item to the file result |
| nested `- value` | adds an item to the current list property |
| complete source `[]` | produces an empty untyped root array |
| `- operation argument` | uses ordinary list syntax for an item that may later target-type as an unapplied operation |
| `# name(parameters) { ... }` | declares a named function property |
| `# name type` | declares a named record-type property |
| ordinary properties, lists, and references | form object graphs without a separate node-and-edge notation |
| `load 'specifier'` | returns a canonical artifact's typed loader value inline without deriving a namespace binding |
| `'...'` | delimits every text literal outside a hash-scoped text body while leaving JSON double quotes natural |
| `// ...` | comments through the end of an Alex-syntax line; a comment-only line is also excluded from hash-scoped text, while quoted and inline hash-scoped occurrences remain literal |
| `(parameters) => value` | creates an anonymous callable value where no named module declaration provides function context |
| `(parameters) => T` in a type | describes the input and result contract of a callable value |
| `[T]` | describes a list of `T` using the same brackets that visually identify list values |
| `T?` | abbreviates the common union `T | null` |
| `interop 'symbol': callable-type` | declares a typed external operation while leaving its target implementation to an interop transpiler |
| `@expression` at the beginning of a primitive value | selects expression grammar without wrapping the expression in delimiters |
| `callable argument` | applies by juxtaposition; repetition expresses currying and parameter hoisting directly |
| `f a b` | associates left to right as `(f a) b` |
| `(...)` | identifies parameter declarations or groups an expression to change association or span lines |
| `condition ? value : alternative` | selects one of two values in a compact expression; omission of the alternative produces `null` |
| `{...}` | delimits executable blocks and record expressions, not structural object properties |
| `:` in declarations | associates a name or function result with a type; it has no application meaning |
| `name = value` in applications and constructors | supplies a named argument or field value |
| `# parameters` followed by descriptor items | declares inputs to the file's anonymous producer without adding a property to its result |
| parameters of a callable result | are hoisted into the producing callable's effective invocation signature while evaluation remains staged |
| final expression | supplies the ordinary block result without an explicit exit |
| `return` | exits a function successfully from inside nested control flow |
| `name = value` inside a block | introduces or updates a type-stable lexical local |
| `const name = value` | optionally forbids reassignment of a local binding |
| undeclared `name += value` in a loop | introduces a type-stable accumulator with an inferred additive identity |
| `break` / `continue` | changes the iteration of the nearest loop |
| `parallel` / `race` | changes sequential evaluation into structured concurrency |

## 18. Open questions
1. What are the normative leading/trailing newline and blank-line normalization rules for hash-scoped text?
2. Which escape sequences should quoted Alex strings support?
3. What relational predicate, query, capture, and diagnostic syntax best supports checks?
4. Do modules need explicit private bindings, dependency aliases, or selective namespace access?
5. What effect notation, if any, should public function contracts expose?
6. What failure/result representation best supports recovery?
7. Should `parallel` and `race` accept lists as well as named branches?
8. Should a future qualification syntax address colliding named parameters across hoisted callable layers?
9. How are interop symbol ownership, versioning, transpiler composition, and target capability discovery represented in build metadata?
