# Use Alex with MCode

This guide uses Alex as declarative configuration for MCode. Its analysis scenarios select and configure prebuilt check values; they do not implement analysis algorithms in Alex. Proposals for authoring executable checks in Alex remain separate under [Alex coding](alex-coding/README.md).

## Start with a prompt
MCode, like any other agent harness, can be used by typing a prompt and running it:

```text
Fix the CSV parser so quoted fields can contain commas, and add a regression test.
```

For many tasks, that is all you need. MCode chooses its normal coder behavior and works on the request.

## Configuration patches

MCode begins with a complete configuration supplied by the harness. An Alex configuration does not recreate that configuration from scratch. Instead, each property patches one component when MCode builds that part of the harness.

Most configuration patches only replace properties. That case should be read like JSON Merge Patch:

```alex
reasoning = 'high'
max-turns = 20
```

```json
{
  "reasoning": "high",
  "max-turns": 20
}
```

Properties not mentioned by the patch remain unchanged. A hash header opens a full property scope; an optional `: type` annotates its type. For non-structural values, `name = value` is the concise form. Strings require single quotes, while hash-scoped text remains delimiter-free.

Operation syntax is needed only when replacement would lose information—for example, when a patch must preserve an existing collection and append one item. The first two scenarios introduce that syntax at the point where the requirement appears. Each configurable property contract defines which operations and arguments it supports; Alex does not infer operations from property names.

## Scenario 1: set the system prompt

The smallest useful Alex customization is to supply a system prompt. Create `hello-world.alex`:

```alex
# system-prompt
Reply to every request with exactly: Hello, world!
```

Then run MCode with that Alex file and a user prompt:

```text
mcode --alex hello-world.alex "Introduce yourself."
```

The eventual target contract for `system-prompt` is an ordered collection of messages. Its prose body unambiguously infers `text`, so no type annotation is necessary. Because the source supplies a text producer rather than a list of operation applications, MCode replaces the preset collection with one system message when the patch is applied. The user prompt remains separate:

- System prompt: `Reply to every request with exactly: Hello, world!`
- User prompt: `Introduce yourself.`

The result is:

```text
Hello, world!
```

To preserve the preset messages and append another one instead, use an explicit operation:

```alex
# system-prompt
- add 'Reply to every request with exactly: Hello, world!'
```

The hyphen is essential: this property contains a one-item list whose application later target-types as an operation. Without the hyphen, `add 'Reply...'` would be hash-scoped text. The same list syntax represents tools, agents, checks, and operations; item types provide the meaning rather than a secret body-shape rule.

The selected coder is available explicitly as `coder`. Concise assignments and full hash properties of the anonymous file object target that value, so `# system-prompt` configures the current coder without a `coder` wrapper. The explicit `coder` reference remains available when that value must be reused or composed.

## Scenario 2: protect the test folder

MCode normally gives its file tools access to the project. When the patch is applied, the selected `permissions` value is the collection of rules supplied by the harness. This configuration preserves those rules and adds a write denial for the root `tests` folder:

```alex
# permissions
- add './tests' 'write' 'deny'
```

Run it in the same way as the first scenario:

```text
mcode --alex project.alex "Rename the CSV parser and update its callers."
```

The positional parameters are `path`, `access`, and `decision`. The equivalent named application is:

```alex
# permissions
- add path = './tests' access = 'write' decision = 'deny'
```

The added rule denies write permission for the named folder and everything beneath it. It applies to every MCode tool that can write files, including command execution. Reading and unrelated preset permissions are unaffected, so MCode can still inspect the tests.

An attempt to create, modify, rename, or delete a protected file is returned to the coder as a permission error. For a move or rename, MCode checks both the source and destination.

Permission operations are ordered too. A configuration that should ignore all preset permissions can replace them and then extend the replacement:

```alex
# permissions
- set '.' 'read' 'allow'
- add './src' 'write' 'allow'
- add './src/generated' 'write' 'deny'
```

`set` replaces the preset collection with one read rule when this patch is eventually applied. The following operations extend that replacement. The example permits reading the project and writing beneath `src`, except beneath `src/generated`.

Property paths and their operation contracts belong to a portable agent-configuration profile, not to Alex's core language or to MCode. The profile documents each property's value type, initial value, supported operations, parameter signatures, and validation rules. A harness adapter applies that contract to MCode, Pi, or another extensible harness.

## Scenario 3: configure a team of agents

MCode can run a product manager before its coder and a quality-assurance agent afterward. A fixed team is convenient, but it cannot express that each member may need a different model, reasoning level, system prompt, set of tools, or permissions.

The portable profile treats `team` like the earlier components. Its implicit value is an ordered collection of agents containing the selected harness's coder. Here “agent” is the broad behavioral contract: it receives the current orchestration context and returns an outcome with messages. It may be driven by an LLM, deterministic code, a human, or another implementation. Outcomes describe what the agent actually produced: a coder or worker might return `completed` or `question`, while a validating agent might return `approved` or `denied`. Because order is fundamental to this collection, the simple configuration replaces the collection with a direct list rather than patching positions within the preset list.

Agent configurations are first-class typed values. Concise assignments use `name = value`, with single quotes required for string values. `#`, `##`, and deeper hashes open full property scopes at successive object levels; hash-scoped text remains delimiter-free, and an optional colon adds a type annotation. Hyphens always introduce list items, and indentation has no syntactic meaning.

### Keep reusable agent configurations in one file

Create `team.alex`:

```alex
# parameters
- coder: agent

# pm
reasoning = 'high'

## system-prompt
You are the product manager. Turn the user request into a concise implementation plan with explicit acceptance criteria. Do not modify the project.

## tools
- files
- search

## permissions
- set '.' 'read' 'allow'

# qa
reasoning = 'medium'

## system-prompt
You are the quality-assurance reviewer. Inspect the implementation against the request and acceptance criteria. Report actionable defects. Do not modify the project.

## tools
- files
- search
- commands

## permissions
- set '.' 'read' 'allow'

# team
- pm
- coder
- qa
```

Run the team with the same user-prompt interface:

```text
mcode --alex team.alex "Add import and export support for project settings."
```

`# parameters` declares the input contract of the anonymous module producer. It is not a property in the produced configuration object. MCode's Alex adapter invokes this top-level module with its selected coder as the required `coder` argument; the name is therefore declared in source and supplied by the harness invocation contract rather than appearing as an ambient global.

The agent profile infers `pm` and `qa` as configuration values targeting the portable agent type, using the supplied `coder` as the base value. `reasoning` uses the one-line assignment shortcut. `## system-prompt`, `## tools`, and `## permissions` are full child scopes. The tools bodies are value lists, while the permission bodies contain ordered operation lists that remain unapplied until a target agent is selected.

Because `team` contains an ordinary value list, it replaces the preset one-coder team. `coder` is the supplied current coder value, including any top-level `system-prompt`, `model`, `reasoning`, `tools`, or `permissions` patches applied before module invocation. MCode therefore reuses that coder without reconstructing it. The resulting nodes run in list order: product manager, current coder, quality-assurance reviewer.

The `team` item type is the portable agent contract. Internally its execution shape is conceptually `(context: orchestration.context) => orchestration.result`, but authors configure agent values rather than restating that signature. A configuration such as `pm` or `qa` is applied to `coder` as the available base configuration to produce another agent. This is behavioral polymorphism, not a closed union of `llm-agent | checker | user`; the orchestrator never tests which implementation an agent uses. Any value that does not satisfy the agent contract is a static type error.

A configuration value is independent of the place where it is applied. The same `qa` value can configure members in several teams, configure several members of one team, or be passed to another composition function. Applying it never mutates the configuration value.

MCode runs the agents in team order. Every agent receives the original user prompt, the current project view, and the structured results of its predecessors. Agents share the task workspace, but every tool invocation is constrained by that agent's effective capabilities and permissions. An agent without write capabilities is naturally read-only; the orchestrator does not need a special category for it.

### Move agent configurations into modules

When a file contains one agent configuration, the file itself represents the nameless configuration patch. Its concise assignments and full hash property scopes use the same syntax as any coder-targeted configuration patch; the file does not need to reference a coder until a caller applies it. Move the product-manager configuration into `pm.alex`:

```alex
reasoning = 'high'

# system-prompt
You are the product manager. Turn the user request into a concise implementation plan with explicit acceptance criteria. Do not modify the project.

# tools
- files
- search

# permissions
- set '.' 'read' 'allow'
```

Move the reviewer configuration into `qa.alex`:

```alex
reasoning = 'medium'

# system-prompt
You are the quality-assurance reviewer. Inspect the implementation against the request and acceptance criteria. Report actionable defects. Do not modify the project.

# tools
- files
- search
- commands

# permissions
- set '.' 'read' 'allow'
```

The orchestration-only `team.alex` declares its coder input and uses those configuration modules directly:

```alex
# parameters
- coder: agent

# team
- load 'pm.alex'
- coder
- load 'qa.alex'
```

`load path` loads a module and returns its anonymous producer at that expression position; it does not invent a local name or provide arguments. Relative paths resolve from the loading file, and omitting `./` still means that file's directory. A canonical module is loaded once even when several expressions refer to it.

The `pm.alex` and `qa.alex` files above are parameterless, so their nullary producers are automatically invoked in the team value. If an agent-configuration module declares parameters, parameter hoisting lets the same list provide them without a separately staged application:

```alex
# team
- (
    load 'pm.alex'
      model = planning-model
      reasoning = 'high'
  )
- coder
- load 'qa.alex'
```

Left-associated application supplies first the artifact path and then the hoisted `model` and `reasoning` arguments. The parentheses group the complete list-item expression and may be omitted if the application remains on one line. Using a parameterized module without satisfying its required parameters leaves a callable value; a team expecting an `agent` rejects that value.

Because each `load` result is consumed in `team`, where an agent is required, the profile target-types its patch against the supplied coder configuration, applies it to `coder`, and verifies that the result satisfies the agent contract. Loading a module still applies nothing by itself. A module may instead return an already configured agent, including a deterministic or interactive one; a value that is neither an applicable agent configuration nor an agent is a static type error in this list.

The namespace-oriented `# uses` list remains useful when the surrounding file needs a stable namespace such as `pm` or `qa` in several expressions. Inline `load path` is preferable when the module value is consumed once and needs no name.

The portable agent, configuration, and orchestration contracts contain no MCode, Pi, or provider SDK knowledge. A separately selected harness adapter lowers the resulting typed team to its target. If it cannot faithfully represent a requested model option, tool, permission, node, or orchestration behavior, it reports an incompatibility instead of silently changing the configuration.

## Scenario 4: mix deterministic analysis with agents

Agent review and static analysis differ in implementation, but they play the same role in an orchestration graph. Both receive the current task context, perform work, and return an `orchestration.result`. The polymorphic unit is a checker containing any number of static-analysis rules—not each individual rule.

The selected `analysis` integration supplies a library of typed checks. For a C# project, it may implement them with Roslyn analyzers or compiler APIs. Those implementation details live in the integration package, not as another source language in the user's project. In this example:

- `analysis.no-empty-catches` reports an error for every empty C# catch block.
- `analysis.no-blocking-waits` reports blocking waits in asynchronous C# code.

Alex treats both as ordinary `analysis.check` values, groups them into one checker agent, and places that agent in the orchestration graph. The complete `checked-project.alex` file is:

```alex
# parameters
- coder: agent

# checker
- analysis.no-empty-catches
- analysis.no-blocking-waits

# orchestration

## pm
completed = @coder

## coder
completed = @checker
question = @pm

## checker
approved = @qa
denied = @coder

## qa
denied = @coder

# uses
- 'analysis'
- 'orchestration'
- './pm.alex'
- './qa.alex'
```

Run MCode normally:

```text
mcode --alex checked-project.alex "Make the import pipeline asynchronous."
```

As in the team example, the adapter satisfies the declared top-level `coder` parameter with MCode's selected coder before evaluating the configuration. The orchestration object never obtains that value from an undeclared global.

`checker` is simply a `[analysis.check]` value. It is not intrinsically an agent and its name has no special meaning. Its use in a position that the orchestration consumer requires to be an agent supplies the expected `agent` type, and the analysis integration contributes the target-directed conversion `[analysis.check] -> agent`. That conversion constructs one deterministic checker agent containing the complete list. It does not turn each individual check into an orchestration node.

Target-directed conversion is deliberately narrow. It runs only where an `agent` is expected, it never chains through several implicit conversions, and exactly one best conversion must exist. Otherwise application is a static error. When explicitness is useful or ambiguity must be resolved, the equivalent constructor form is `analysis.checker checks`; Alex does not need a separate cast operator for this case.

Each packaged value satisfies the narrower `analysis.check` contract. The resulting analysis agent invokes every check, aggregates their diagnostics, and produces `approved` when the aggregate passes or `denied` with diagnostic messages when it fails.

MCode invokes `coder` and `checker` through the same agent contract. The context parameter and result type belong to that contract and do not need to be repeated by every agent declaration. MCode does not branch on whether an agent uses an LLM, compiler services, a test runner, ordinary Alex code, or several lower-level rules. The checker is read-only because its capabilities are read-only, not because orchestration has a special check category.

### Where the checks are defined

`analysis.no-empty-catches` and `analysis.no-blocking-waits` are exported by the ordinary `analysis` dependency listed at the end of the file. They are analogous to library functions or analyzer rules: using them does not add their implementation language to the project. The selected C# analysis adapter documents their IDs, supported languages, diagnostic behavior, and versions.

The Alex execution engine knows neither name. It sees two imported values whose type is `analysis.check`. Another analysis package could export different checks under different names while still providing the same `[analysis.check] -> agent` conversion.

### Read the orchestration routing

Alex constructs an ordinary object graph. A child object, its nested property names, and its references have no built-in routing meaning. The selected orchestration consumer interprets them as sources, outcome-labeled edges, and destinations. The file is not embedded Mermaid and does not use a separate node-and-edge representation. The Alex VS Code plugin can offer a routing-diagram preview when that consumer contributes the corresponding visualization contract.

The diagram shows the same object consumed as executable configuration, not a separately maintained route table. Under this consumer, the user is outside the orchestration. The orchestration itself satisfies the portable agent contract: its caller sends it messages and receives messages from it without needing to know which internal member handles them. Its behavior is:

- A checker denial returns diagnostics to the coder. When the coder completes its repair, the normal path runs the checker again and then QA.
- A QA denial also returns feedback to the coder. The repaired work passes through the checker again before returning to QA.
- A coder question is routed to the product manager. When the product manager completes its response, the normal path returns to the coder.
- A product-manager question has no internal route, so it is returned from the orchestration. When the caller replies, the orchestration resumes the suspended product-manager interaction.
- A QA approval has no internal route, so it is returned from the orchestration as the final result.

Every `@` destination—including references to `pm`, `coder`, `checker`, and `qa`—is an ordinary expression that evaluates to a lexical reference. The child and outcome names are ordinary property names. The orchestration consumer requires child names to identify the corresponding supplied agent roles and requires destination references to satisfy the portable agent contract. Duplicate properties are ordinary Alex errors; interpreting a missing outcome property as a message crossing the orchestration boundary is consumer behavior rather than an Alex rule.

The object does not declare an entry agent, an exit agent, or a `user` node. Initial-message delivery and continuation resumption belong to the orchestration-agent contract supplied by the harness. They are runtime state, not properties in the Alex data.

### What the orchestration property produces

The orchestration property uses only ordinary properties, assignments, and references; its surrounding module supplies the referenced bindings as shown in the complete example above:

```alex
# orchestration

## pm
completed = @coder

## coder
completed = @checker
question = @pm

## checker
approved = @qa
denied = @coder

## qa
denied = @coder
```

There is no `flow` annotation or core `flow` type. The object is the direct value of the property, so it becomes one nullary producer. The property source above produces this shape directly:

```text
{
  orchestration: value({
    pm: {
      completed: coder
    }
    coder: {
      completed: checker
      question: pm
    }
    checker: {
      approved: qa
      denied: coder
    }
    qa: {
      denied: coder
    }
  })
}
```

The names are ordinary property names, and each destination is an ordinary reference retained in the target-independent patch tree. Repeated occurrences of an agent point to one immutable binding rather than embedding copies. Applying the patch to `null` materializes the JSON-like structure above. Passing it to an orchestration consumer causes that consumer to validate its agent contract, possible outcomes, and routing. Under that contract, omitted outcomes are external outputs of the black-box orchestration agent.

The plugin visualizer reads the same object that execution consumes, together with visualization metadata supplied by the selected orchestration contract. There is no separately maintained diagram and no conversion through Mermaid. Source locations remain attached to properties so selecting a visual edge can navigate to its Alex declaration. Without a consumer-specific contract, Alex can still visualize the value as a generic object graph but assigns it no routing semantics.

Properties that the consumer interprets as returning to an earlier source are ordinary routes, not a distinct retry mechanism. Every invocation receives the current project plus the result that selected the route, so diagnostic or question messages reach the intended agent. Cycles are valid data; the harness enforces a configured transition or resource budget so an unsatisfied orchestration cannot loop forever.

The earlier `team` list remains the simple, non-branching form: every member runs once in list order, and each result becomes part of the context passed to the next member. It does not invent a common outcome such as `approved` for every member. This particular consumer rejects a configuration that declares both `team` and `orchestration`; once outcomes select different destinations, the orchestration object is its complete source of truth.

### Move the orchestration into a parameterized module

The route structure can be reused independently of the agents that fill its roles. Create `orchestration.alex`:

```alex
# parameters
- pm: agent
- coder: agent
- checker: agent
- qa: agent

# pm
completed = @coder

# coder
completed = @checker
question = @pm

# checker
approved = @qa
denied = @coder

# qa
denied = @coder
```

This module produces the routing-shaped object itself. Alex does not know or care that an orchestration consumer will use it. The four parameter names are lexical references used by that object; they are not properties added to it. Nothing in the module chooses models, prompts, tools, permissions, or implementations for those agents.

A consuming configuration loads the module producer and applies it to the agents for this project:

```alex
# parameters
- coder: agent

# checker
- analysis.no-empty-catches
- analysis.no-blocking-waits

orchestration = @(
  load 'orchestration.alex'
    pm = (load 'pm.alex')
    coder = coder
    checker = checker
    qa = (load 'qa.alex')
)

# uses
- 'analysis'
- 'orchestration'
```

Parameter hoisting lets the one application chain cross the callable boundary: `load` consumes the artifact path, then its callable result consumes the four agent arguments. The outer parentheses allow the complete expression to span lines; the parentheses around each nested `load` make that application one named-argument value. Parentheses group expressions and do not invoke anything. The expected `agent` parameter type causes the caller's agent profile to apply the loaded PM and QA configuration patches to the explicitly supplied `coder` base. The checker list target-types through the documented `[analysis.check] -> agent` conversion. Another project can apply the same module to different agent values without modifying it.

### Add a project-specific rule to the checker

Most project rules should not require a new analysis language. The analysis package can expose parameterized check factories for common structural policies. For example, this project can prohibit direct console output by configuring a packaged call-site check entirely in Alex:

```alex
# checker
- analysis.no-empty-catches
- analysis.no-blocking-waits
- (
    analysis.forbid-calls
      symbols = [
      'System.Console.Write'
      'System.Console.WriteLine'
    ]
      files = ['./src/**/*.cs']
      id = 'no-console-output'
      severity = 'error'
      message = 'Use the project logger instead of writing to the console.'
  )

# uses
- 'analysis'
- 'orchestration'
```

`analysis.forbid-calls` is a library constructor, not Alex syntax and not an analysis algorithm implemented in Alex. Its named arguments are ordinary data. The C# analysis adapter owns symbol resolution, source traversal, and diagnostic production, then returns one `analysis.check` value. Other adapters may offer different factories appropriate to their source languages.

When a policy cannot be expressed by a suitable packaged factory, implement it in the project's existing language. A C# project can place a Roslyn analyzer in its existing solution and expose the resulting value through an ordinary dependency:

```alex
# checker
- analysis.no-empty-catches
- project-checks.no-console-output

# uses
- 'analysis'
- 'project-checks'
- 'orchestration'
```

Here `project-checks.no-console-output` is implemented in C#, exported by the `project-checks` dependency, and typed as `analysis.check`. The selected C# integration defines how a project or package exports that value; Alex merely references it. The portable agent contract adapts its diagnostics to ordinary orchestration messages just as it does for packaged checks.

The normal consuming project therefore uses two languages: its implementation language and Alex. A third check DSL may be supported by an optional artifact loader for teams that deliberately choose one, but it is never required by this model. Nothing named `analysis`, `project-checks`, or `orchestration` is intrinsic to Alex; ordinary dependencies provide all of these contracts and values.
