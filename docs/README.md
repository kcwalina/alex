# Alex documentation

The main Alex documentation defines a declarative data-modeling language:

- [Getting started](getting-started.md) introduces text, objects, arrays, types, references, graphs, and patches.
- [Data-modeling specification](language-specification.md) defines their normative syntax and semantics.
- [Use Alex with MCode](mcode-with-alex.md) applies that declarative model to prompts, permissions, teams, orchestration graphs, and prebuilt analysis checks.

Experimental work on implementing imperative or executable behavior in Alex is intentionally separate:

- [Alex coding](alex-coding/README.md) contains executable check implementations, functions, control flow, runtime execution, interop, and unfinished programming-language design notes.

Nothing under `alex-coding/` is required to parse, validate, materialize, or consume the Alex data model.
