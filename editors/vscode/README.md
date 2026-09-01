# Alex Language for VS Code

Parser-backed semantic highlighting and basic editor support for Alex (`.alex`) files.

The extension runs the real Alex parser and derives semantic tokens from its syntax tree. It highlights structural hash headers, concise property names, type annotations, list markers, strings and interpolation, references, primitive values, parsed applications, and comments. Hash-scoped prose deliberately emits no code tokens, so words such as `for`, `if`, numbers, operators, and apostrophes retain the editor's normal foreground color.

The extension requires the .NET 10 runtime because it bundles a small colorizer executable that references the same parser used by Alex applications and tests. The TextMate grammar is intentionally neutral; it exists only to register the `source.alex` scope while semantic highlighting is initializing.

## Install from source

From this directory:

```powershell
npx --yes @vscode/vsce package --out alex-language.vsix
code --install-extension .\alex-language.vsix --force
```

Use `code-insiders` instead of `code` when installing into VS Code Insiders.

After installation, reload VS Code. Files ending in `.alex` are associated with the **Alex** language automatically.
