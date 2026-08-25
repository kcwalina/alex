# Alex execution-engine implementation

> Experimental coding design. This execution model is not required by the [Alex data-modeling specification](../language-specification.md).

This document records implementation semantics for the Alex execution engine (EE). Evaluating an Alex source file produces an untyped, JSON-patch-like function tree. It does not immediately configure a harness object. The tree can be stored, loaded, composed, and selected independently; a target is selected only when the patch is applied.

The same semantics express ordinary JSON-like data. Applying a structural patch to `null` materializes an object or array. A source module's nameless result may itself be `{}` or `[]`; it is not implicitly wrapped in an object. Alex therefore needs one model for configuration and data construction, not two.

The EE MUST NOT attach behavior to application identifiers such as `system-prompt`, `permissions`, `files`, `search`, `agent`, or `team`.

## Comments and lexical text regions

The lexer recognizes exactly one comment form while reading Alex syntax: `//` consumes the remainder of the physical line while preserving the terminating newline. Comment-only lines do not create, advance, or terminate hash scope. A trailing comment is permitted only after the preceding construct is syntactically complete.

The lexer MUST NOT recognize comments inside single-quoted strings. Within a hash-scoped text body, however, a physical line whose first non-whitespace characters are `//` is a comment-only line. The parser MUST exclude that complete line, including its terminating newline, before text normalization. Such a line does not close or otherwise change the hash scope. A `//` occurring after any non-whitespace text character in the same body remains literal text, preserving URLs and inline code samples.

A concise string is a single-quoted lexical text region. After its closing quote, `//` begins a trailing comment. There is no block-comment token, and `/*` and `*/` MUST NOT receive comment behavior.

## Everything is a function

Every Alex value is represented by a function:

- a primitive is a nullary producer `() -> primitive`;
- a list is a nullary producer `() -> list` whose items are producers;
- an object-shaped patch is a transformer `object? -> object` and is lifted to a nullary producer by applying it to `null` when an object value is required;
- an application in a list may later target-type as a patch operation whose target type and input value are not yet selected;
- a list preserves its item expressions in source order without classifying their eventual result type;
- a named function may declare explicit parameters and is never invoked implicitly.

Surface syntax omits the empty parameter list and automatic invocation of nullary producers. Thus `reasoning = 'high'` creates a producer returning the text `'high'`; a consumer of that property observes the text rather than a user-visible function wrapper.

This lifting is what lets the same declaration configure an existing typed object or produce ordinary data. A reusable agent patch can transform the harness's existing agent; the same object-shaped tree applied to `null` produces a JSON-like object. The source representation itself does not choose between those targets.

There is only one list construct. Hyphen items and nameless complex children produce lists; the eventual item type determines whether their elements are tools, checks, agents, operations, or other values. An application-shaped line without `-` is not a secret list item.

## Module parameters

A source file normally produces a nullary anonymous function tree whose structural result is `{}` or `[]`. An initial parameter declaration changes that producer's callable signature without selecting the result shape:

```alex
# parameters
- coder: agent
- max-rounds: int = 3

# team
- coder
```

`# parameters` is module metadata, not a property operation. The EE MUST NOT place `parameters` in the produced `{}` or attach behavior to the spelling of descriptor names. Each descriptor creates an immutable lexical slot visible to all subsequent module items. Required arguments, defaults, named and positional argument matching, and type constraints use the same application machinery as ordinary functions.

`load path` returns the module producer without invoking it. Applying that producer binds its declared arguments and evaluates a fresh result tree for the invocation. Canonical loading shares the producer and module initialization state; it does not collapse applications with different arguments into one value. A host may invoke a top-level configuration module with explicitly documented arguments, but it MUST NOT inject a binding merely because its name is `coder`, `agent`, or another recognized word.

## Partial application and parameter hoisting

Application resolution operates over a chain of statically known callable results. Juxtaposition supplies arguments and associates left to right: `f a b` has the grouping `(f a) b`. Parentheses may change that grouping. Supplying fewer required arguments than the effective chain captures those arguments in a partial callable. Supplying arguments beyond the current callable layer causes the EE to invoke that layer and continue binding the remaining arguments against the callable it returns. This continuation is parameter hoisting; it is generic application behavior rather than special handling for `load` or modules.

For a callable chain `(A, B) => (C, D) => R`, the EE and tooling may expose the effective signature `(A, B, C, D) => R`. Evaluation MUST nevertheless behave like staged application: evaluate and invoke the `(A, B)` layer before evaluating arguments consumed by `(C, D)`. Closures, defaults, diagnostics, source locations, and effects remain attached to their declaring layer.

The implementation MUST stop hoisting when the result is non-callable or lacks one unique statically known callable contract. Remaining arguments then produce a static error. It MUST NOT inspect runtime values and guess how to partition arguments. Hoisting may recurse through additional callable-result layers.

Named arguments bind against the effective signature, but the EE MUST NOT bind a later-layer parameter while an earlier layer retains an unsatisfied required parameter. A name duplicated across layers is ambiguous in a flattened application chain and requires explicit staged applications. Positional arguments bind in producer-to-result layer order. Missing required arguments return a partial callable; duplicate arguments, unknown or ambiguous names, and type mismatches are errors.

Consequently:

```alex
load 'pm.alex' model = planning-model reasoning = 'high'
```

is evaluated as:

```alex
pm-module = @load 'pm.alex'
pm-module model = planning-model reasoning = 'high'
```

The artifact specifier remains an argument to `load`; the remaining arguments belong to the statically loaded module producer. This does not make `load` variadic or allow it to inject module arguments by name.

The parser constructs a left-associated application chain from juxtaposed expressions:

```alex
result = @function first name = second
```

```alex
result = @(
  function first name = second
)
```

The first form ends at its delimiter-depth-zero newline. The second form groups the complete expression so it may span lines; indentation remains ignored. Application associates left to right. A nested application supplied as one argument uses grouping, as in `outer (inner value)`. At the top level of a bracketed list, whitespace instead separates elements; an application used as one element is grouped. A nullary producer needs no application argument and is invoked automatically when its value is required. The parser determines grouping from syntax without consulting callable arity or target typing.

## Structural notation

This document uses relaxed JSON-like notation:

- `{}` means an object-shaped patch or produced object;
- `[]` means an actual ordered list value;
- property names do not require quotes;
- commas are omitted;
- quotes identify text values;
- `value(x)` denotes a nullary producer returning `x`;
- `[]` contains an ordered list; item types determine whether its values are data, operations, or another callable kind.

For example:

```text
{
  reasoning: value('high')
  tools: value([files search])
  permissions: value([
    set '.' 'read' 'allow'
  ])
}
```

Both bracketed forms are lists. The first contains tool references; the second contains applications that later target-type as permission operations. The patch tree does not invent a hidden collection kind.

This notation illustrates semantics; it is not a serialization format. An implementation may use any internal representation that preserves paths, producer functions, lists, application expressions, lexical references, and source order. The surrounding `{}` is the nameless source object, not a synthetic property.

When documentation or an exporter presents a patch as JSON, it SHOULD use JSON Merge Patch for representable property assignments and JSON Patch only when order or a non-merge operation must be preserved. It MUST NOT substitute a verbose invented function-call object when either standard patch form is sufficient. References and executable applications that neither standard can preserve require an explicitly identified extension or no JSON expansion.

Tree construction is target-independent. Literal producers retain their source kinds, and lexical references retain binding identity. The engine does not inspect a future target's property types, resolve its operation overloads, or perform target-directed conversions while constructing the tree.

## Property declarations and concise assignments

A hash header opens the full scope of any property and may include a type annotation:

```alex
# reasoning : text
high

# attempts : int
3
```

For a non-structural value, `name [ : type ] = value` is a concise assignment whose scope ends at the newline:

```alex
reasoning = 'high'
attempts: int = 3
enabled: bool = true
```

It creates a producer at that property path:

```text
{
  reasoning: value('high')
  attempts: value(3)
  enabled: value(true)
}
```

Both declaration styles create the same producer nodes. `reasoning = 'high'` directly installs `value('high')` at the `reasoning` path; it does not create a `set` operation. When the object patch is eventually applied, that producer replaces the property with the value it returns. Within declarations, `:` supplies a type and `=` supplies a value.

Strings in concise assignments MUST use single quotes. `true`, `false`, `null`, and numbers retain their primitive literal forms. The parser MUST reject a bare identifier or other unquoted text in concise value position. A leading `@` explicitly selects expression grammar for references, applications, and other computed values:

```alex
selected = @candidate
message = @format-message result
```

These create producers that evaluate the referenced or computed expression when invoked. `@` is a parser marker rather than an expression node: it creates no scope, contributes no value, and applies through the newline at delimiter depth zero. Parentheses inside the expression group subexpressions, change application order, or keep a multiline expression open.

A property declared as `text` defines a multiline text producer without indentation scope:

```alex
# system-prompt : text
You are the product manager.
Produce a concise plan.
```

The type annotation is optional when the body is prose. For example, `# system-prompt` followed by an ordinary sentence produces the same text function. Unmarked content remains text even if it resembles an application; an explicit `: text` documents that contract but is not needed to prevent application inference.

The next hash header of equal or shallower depth ends the text; indentation is preserved content and has no syntactic meaning. A terminating-looking hash line can be forced into the text by escaping its leading hash as `\#`.

## Named property scopes and hash depth

A named hash header selects a property of any kind. Hash depth supplies structural depth without indentation:

```alex
# pm
reasoning = 'high'

## tools
- files
- search

## permissions
- set '.' 'read' 'allow'

# qa
reasoning = 'medium'
```

The tree is:

```text
{
  pm: {
    reasoning: value('high')
    tools: value([files search])
    permissions: value([
      set '.' 'read' 'allow'
    ])
  }
  qa: {
    reasoning: value('medium')
  }
}
```

`# pm` starts a first-level property. `## tools` and `## permissions` are its children. A declaration at the same depth begins a sibling; a shallower declaration closes deeper scopes. Depth may increase by only one level at a time.

Concise assignments following a named or anonymous header belong to that object until a deeper header changes the structural scope. They must precede the object's first deeper child.

## Object-shaped merge patches

Replacing properties is the common patch case and MUST NOT require a named operation. Ordinary properties within a named hash scope form an object-shaped patch over the eventual target:

```alex
# changes
theme = 'dark'
labels = 'stable'
```

The parser represents `changes` as an object-shaped patch with two property producers:

```text
{
  theme: value('dark')
  labels: value('stable')
}
```

This object-shaped patch projects naturally to JSON Merge Patch. Dashes are unnecessary and would change the value into an array. More general operation syntax is warranted only when property merging cannot preserve the required behavior, such as appending to an existing array or applying the same path more than once.

## Hyphen lists

A hyphen always introduces one list item:

```alex
# tools
- files
- search
```

This produces:

```text
{
  tools: value([files search])
}
```

List items are expression positions. `files` and `search` are lexical references. Applications remain list-element producers when prefixed with `-`:

```alex
# parameters
- coder: agent

# team
- load 'pm.alex'
- coder
- load 'qa.alex'
```

During tree construction there is no classification between “value applications” and “operation applications” in a hyphen body. Every item is a list item; a later expected type may classify its result.

## Lists that target-type as operations

Operations use the normal list syntax. No property value or target contract is selected while the source tree is constructed:

```alex
# system-prompt
- add 'Reply to every request with exactly: Hello, world!'
```

The complete property contains a one-item list:

```text
{
  system-prompt: value([
    add 'Reply to every request with exactly: Hello, world!'
  ])
}
```

This is an ordinary structural list containing an unresolved application expression. If a later consumer expects a list of prompt operations, the application target-types as an operation at that point.

Several applications are retained in source order:

```alex
# permissions
- set '.' 'read' 'allow'
- add './tests' 'write' 'deny'
```

```text
{
  permissions: value([
    set '.' 'read' 'allow'
    add './tests' 'write' 'deny'
  ])
}
```

The source representation contains no current value and runs nothing. Applications, arguments, and order are retained without selecting a target contract. If the patch is later applied where permission operations are expected, each application resolves to an operation and receives the value produced by its predecessor.

The distinction is purely structural:

```alex
# checks
- make-check 'a'
- make-check 'b'

# permissions
- add 'a'
- add 'b'
```

Both properties are structurally lists of two applications. The expected item type makes the first a list of checks and the second a list of unapplied permission operations; the parser does not use the callable names to distinguish them.

## Nameless hashes and anonymous list elements

A nameless hash header introduces an anonymous complex element. Repeated nameless headers at the same depth form a list owned by the named property one level above:

```alex
# agents : [agent]

## : agent
name = 'pm'
reasoning = 'high'

### system-prompt
You are the product manager.

### tools : [tool]
- files
- search

## : agent
name = 'qa'
reasoning = 'medium'

### system-prompt
Review the implementation.

### tools : [tool]
- files
- search
- commands
```

This produces:

```text
{
  agents: value([
    {
      name: 'pm'
      reasoning: 'high'
      system-prompt: 'You are the product manager.'
      tools: [files search]
    }
    {
      name: 'qa'
      reasoning: 'medium'
      system-prompt: 'Review the implementation.'
      tools: [files search commands]
    }
  ])
}
```

Each `##` is a nullary producer of one anonymous object. `agents` collects their results in source order. `### tools` belongs to the current anonymous object. The next `##` closes the previous item and begins its sibling.

A nameless one-hash header has the same anonymous-element meaning at file depth. It selects `[]` as the module result and begins its first object element; repeated nameless one-hash headers begin sibling elements. Named children of each item begin at depth two. Direct top-level hyphen items independently select a simple root array, and the complete source `[]` produces an empty root array. None of these forms requires a type annotation.

The EE determines root shape structurally after any module-parameter metadata:

- a named one-hash header or concise property selects `{}`;
- a nameless one-hash header selects `[]` with anonymous object elements;
- a top-level hyphen selects `[]` with direct expression elements;
- the complete result form `[]` selects an empty array;
- an otherwise empty module selects an empty object.

After selection, object and array root forms cannot be mixed. Direct hyphen items and nameless complex items cannot be mixed in one structural list in this draft. A complex value can instead be bound by name and referenced from a hyphen list.

The same mechanism nests. A nameless header at depth four under a named `### agents` property creates an anonymous element of that nested list. Deeply nested anonymous data is valid, though named values and references are usually more readable.

## Object graphs and data-flow consumers

The EE has no graph-literal node. The existing structural representation is already an object graph: an object property is a named edge, a list position is an indexed edge, and a reference makes either edge point to an existing immutable value.

```alex
# api
database = @db

## fallbacks
- cache
- db

# db
client = @api

# cache
kind = 'memory'
```

The resulting value is:

```text
{
  api: {
    database: db
    fallbacks: [cache db]
  }
  db: {
    client: api
  }
  cache: {
    kind: 'memory'
  }
}
```

The identifiers in value position are reference nodes, not embedded copies or unresolved source text. Consequently `api.database` and `api.fallbacks[1]` point to the same `db` value, and `db.client` closes a structural cycle. No `nodes` or `edges` arrays are synthesized. Applying this object-shaped patch to `null` creates the shown object graph directly.

To materialize such data, the EE first allocates stable identity slots for named structural values, then fills their properties and lists. Encountering a lexical reference stores an edge to the referenced slot; it does not recursively expand or deep-copy the referent. This permits forward references, sharing, and pure structural cycles. Automatic invocation of a nullary producer exposes its value to a consumer but does not erase reference identity or recursively inline the graph. A computation that actually requires its own unfinished result is still an evaluation cycle and must fail.

An orchestration consumer may interpret ordinary properties and references as routing data, but the EE builds only the object graph:

```alex
# parameters
- pm: agent
- coder: agent
- checker: agent
- qa: agent

# orchestration

## pm
completed = @coder

## coder
completed = @checker
question = @pm

## checker
passed = @qa
failed = @coder

## qa
changes-requested = @coder
```

The EE applies no orchestration-specific parsing or lowering. Each header creates an ordinary child object, each nested assignment creates an ordinary concise property, and each `@` expression here evaluates to a lexical reference. Together these constructs directly produce structural data:

```text
{
  pm: {
    completed: coder
  }
  coder: {
    completed: checker
    question: pm
  }
  checker: {
    passed: qa
    failed: coder
  }
  qa: {
    changes-requested: coder
  }
}
```

The property node is `orchestration: value(objectData)`. Referenced values retain lexical identity, while all names remain ordinary property names. The generic EE constructs this object graph, but it does not invoke referenced values or give particular property names domain meaning. It MUST NOT infer orchestration from the property name or synthesize user, entry, or exit nodes in the patch tree.

A selected orchestration consumer may target-type and adapt the resulting object to an agent-shaped black box. That adapter owns validation, the meaning of source and outcome names, initial-message delivery, and continuation resumption. It may interpret a missing nested property as a message crossing the orchestration boundary. These are consuming-contract semantics, not additional data, core types, or deferred instructions in the EE result.

## References, reuse, and derivation

An identifier in expression position refers to its lexical binding. Repeating a reference one thousand times creates one thousand references to one immutable producer or value, not one thousand embedded copies.

Ordinary properties record property replacements. `apply patch-reference` is needed only when an ordered patch must reuse another patch without copying it. Neither requires a selected target while the patch tree is constructed:

```alex
# common
enabled = true
retries = 3

# specialized
- apply common
- add 'labels' 'stable'
```

```text
{
  common: patch({
    enabled: value(true)
    retries: value(3)
  })
  specialized: patch([
    apply common
    add 'labels' 'stable'
  ])
}
```

Applying `specialized` first invokes `common`, then appends to the existing `labels` array according to the selected array-operation contract. The extra operation is justified because JSON Merge Patch can only replace that array. The representation retains the reference rather than expanding it. Patches and produced values are immutable; implementations SHOULD use persistent structural sharing.

Patch-application cycles are errors and MUST report the complete reference chain. Cyclic structural references are ordinary object-graph data, not patch-application cycles. Plain JSON cannot preserve aliasing, so a JSON exporter must expand references with cycle detection or use a selected reference-aware encoding.

## Materializing data from `null`

Function-tree semantics express simple JSON-like data by applying the tree to `null`:

1. Applying an object-shaped patch to `null` first materializes `{}`.
2. Invoking a property producer replaces that property with its result.
3. A missing nested property begins as `null`; its nested patch is applied recursively.
4. An object-shaped property body applies its nested property producers and materializes `{}` when the target is `null`.
5. A hyphen body invokes its item producers and materializes `[]`.
6. Nameless hash children invoke their complex producers and materialize `[]`.
7. Applying a list whose items target-type as operations to `null` is valid only when the selected operation contract defines that behavior; the EE does not guess a target type from an operation name.

For example:

```alex
reasoning = 'high'

# system-prompt
You are the product manager.

# tools
- files
- search
```

applied to `null` produces:

```text
{
  reasoning: 'high'
  system-prompt: 'You are the product manager.'
  tools: [<files value> <search value>]
}
```

This is ordinary patch application, not a second construction engine. The same tree may instead be applied to a typed, non-null target.

## Target-independent `add`

Consider:

```alex
# system-prompt
- add 'Reply to every request with exactly: Hello, world!'
```

Evaluation records a one-item list containing an unresolved application:

```text
{
  system-prompt: value([
    add 'Reply to every request with exactly: Hello, world!'
  ])
}
```

The tree does not say that `system-prompt` is an array, introduce an element type, or resolve a constructor. If it is later applied where that property is `Array<X>` and exposes `add(X)`, application:

1. Selects the target component at path `system-prompt`.
2. Resolves `add` through that component's operation contract.
3. Binds the supplied argument to the selected signature.
4. Uses the signature's parameter type to perform an approved, unambiguous conversion to `X`.
5. Invokes the operation and returns its transformed value.

If conversion requires `X(String)`, the constructor is selected during application, not tree construction. The configured target contains final values, not operation nodes; the reusable patch remains separate and unchanged.

## Target-directed conversion

A list of checks is unambiguously a produced list because its items have hyphens:

```alex
# checker
- analysis.no-empty-catches
- analysis.no-blocking-waits
```

```text
{
  checker: value([
    analysis.no-empty-catches
    analysis.no-blocking-waits
  ])
}
```

Nothing says `agent`, and `checker` has no special meaning. If a selected target expects an `agent`, application first prefers identity or subtype compatibility. Otherwise it queries the expected target contract for a unique direct conversion from the produced list type. An analysis integration may provide a conversion equivalent to `analysis.checker checks`, but the generic EE knows neither identifier. Missing or ambiguous conversions are errors.

## Files, loading, and composition

Every Alex file produces one nameless function tree. Invoking it yields its nameless `{}` or `[]` result. A reusable agent file contains its properties directly:

```alex
reasoning = 'high'

# system-prompt
You are the product manager.

# tools
- files
- search

# permissions
- set '.' 'read' 'allow'
```

`load 'pm.alex'` returns a reference to that anonymous module producer. It does not declare a `coder` property, derive a name, supply arguments, or apply the patch. A module system may bind it under an importer-selected alias such as `pm`; the alias is external to the loaded value. Repeated canonical loads share one immutable module producer.

A loader may support another source format and return a typed producer. The loader owns parsing, compilation, and diagnostics for that format; the Alex EE does not interpret the foreign language.

By contrast:

```alex
# coder
reasoning = 'high'
```

really creates a `coder` path. The EE MUST NOT erase it or assign it special meaning.

## Applying a function tree

Application receives two independent inputs: a function tree and a selected initial value. The value may be an existing typed target or `null`.

Application proceeds generically:

1. Begin with the nameless object- or array-shaped tree and selected initial value.
2. Visit each property patch in represented source order and obtain the property's expected contract.
3. For a direct producer, invoke it and replace the selected property with its result.
4. For a list, use the expected item type to determine what its retained expressions produce.
5. If they produce ordinary values, invoke them in source order and replace the property with the resulting list.
6. If they produce operations, resolve each application through the selected property's operation contract, bind and convert its arguments, then apply the operations from first to last.
7. Interpret core `set` and `apply` operations within that same ordered application process.
8. Apply nested object patches recursively and materialize anonymous complex list items as required.
9. Validate and return the resulting target value.

The target contract supplies properties, initial values, operation signatures, constructors, conversions, and validation. None is required to create, load, select, or compose the tree.

## Generic engine boundary

The compiler understands only Alex syntax, lexical binding, function production and composition, native value forms, and the structural patch protocol:

- a source file produces a nameless `{}` or `[]`, selected by its first value-producing structural form;
- a nameless one-hash header selects a root array and appends an anonymous object producer;
- a top-level hyphen selects a root array of direct items, while the complete source `[]` produces an empty root array;
- `# name [ : type ]` opens a full property scope, and a named hash can declare a property of any kind;
- `name [ : type ] = value` installs a newline-scoped nullary producer at that property path;
- a leading `@` on an assignment value selects expression grammar without creating a wrapper node or scope;
- `# name : text` produces hash-scoped raw text; indentation never ends the body;
- a nameless deeper hash appends an anonymous complex producer to its parent's list;
- a hyphen always introduces a list item, including an item that may later target-type as an operation;
- unmarked hash-scoped content is text and is never reclassified by looking like an application;
- applications that target-type as operations remain unapplied until target application;
- lexical references preserve immutable sharing;
- `apply reference` records a referenced patch without expanding or applying it during tree construction;
- overload selection and target-directed conversion occur only during application;
- applying a patch never mutates the function tree.

Tree construction may reject malformed depth changes, mixed object and array root forms, incompatible list representations, contradictory declarations, or unresolved lexical references. Target application may reject incompatible paths, operations, arguments, conversions, or final values. Neither phase may guess behavior from a domain-specific identifier.
