# Alex Language for VS Code

Syntax highlighting and basic editor support for Alex (`.alex`) files.

The grammar highlights structural hash headers, concise property names, type annotations, list markers, strings and interpolation, references, primitive values, operators, control-flow keywords, and comments. Headers use the standard `markup.heading` theme scope so they stand apart from their body text. References—including both `@` and the referenced identifier—use the standard variable/reference scope in property values, list items, and standalone hash bodies. Hash-scoped prose deliberately keeps the editor's normal foreground color so long descriptions remain calm and readable while their surrounding structure stands out.

## Install from source

From this directory:

```powershell
npx --yes @vscode/vsce package --out alex-language.vsix
code --install-extension .\alex-language.vsix --force
```

Use `code-insiders` instead of `code` when installing into VS Code Insiders.

After installation, reload VS Code. Files ending in `.alex` are associated with the **Alex** language automatically.
