# Alex coding experiments

This folder preserves experimental work on extending Alex beyond declarative data modeling. It is intentionally separate from the main [Alex data-modeling documentation](../README.md).

The material here explores:

- functions, applications, blocks, and local bindings;
- conditionals, loops, failure, suspension, and concurrency;
- parameterized modules, loading, and dependency visibility;
- executable checks and coding-agent workflows;
- target-directed operations, interop, and transpilation;
- execution-engine implementation ideas and unresolved design questions.

These documents are design inputs, not requirements of the Alex data model:

- [Broad getting-started draft](getting-started.md) is the earlier combined guide.
- [Broad language draft](language-specification.md) is the earlier combined specification, including unfinished coding proposals.
- [Execution-engine notes](ee-implementation.md) describe the proposed executable representation and application model.
- [Modular workflow demo](demo/modular-workflow/README.md) contains the executable agent/check example and its adjacent Alex sources.

The main [MCode configuration guide](../mcode-with-alex.md) remains outside this folder because it composes declarative values and prebuilt checks rather than implementing check algorithms in Alex.

The stable separation rule is simple: the root documentation must remain useful to a data-modeling implementation that has no execution runtime. Coding proposals may depend on the data model, but the data model must not depend on them.
