# Modular workflow with interop

This demo assumes that no reusable Alex packages exist yet. Its small domain APIs are declared in adjacent source files, while operations backed by substantial external infrastructure use typed interop:

- `host.alex` declares an interop operation for external process execution.
- `agent.alex` defines the Alex-facing agent contract and declares an interop operation for an external agent harness.
- `check.alex` implements a small command-check abstraction over process interop.
- `implementer-agent.alex` describes one reusable implementation agent using the local agent abstraction.
- `review-workflow.alex` declares a typed, reusable implementation-and-review algorithm.
- `main.alex` composes the complete program.

The Alex front end parses and type-checks `interop` like any other typed boundary, then preserves the symbolic operation in its intermediate representation. It contains no knowledge of Codex, Claude, GitHub Copilot, operating-system APIs, or their SDKs.

A separately selected interop transpiler maps each symbolic operation to a target. For example, one transpiler can lower `agent.run` to a Codex harness driver and another can lower the same operation to a Claude or GitHub Copilot harness driver. Likewise, a platform transpiler resolves `system.process.execute`. The transpiler may emit source code, configuration plus a driver, or another executable artifact appropriate to its target.

The agentic harness loop intentionally does not appear in Alex source or in the core language. Alex owns agent values, workflow policy, control flow, composition, and portable result contracts; the selected harness owns the loop. If a target cannot implement an operation or option faithfully, its transpiler reports that incompatibility during compilation.

If these local APIs eventually become packages, publishing changes how `uses` resolves them. It does not turn their domain operations into language primitives.
