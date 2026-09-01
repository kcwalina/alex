'use strict';

function appendSemanticTokens(builder, document, Range, parsed, supportedTokenTypes) {
  for (const token of parsed) {
    if (!supportedTokenTypes.has(token.kind) || token.length <= 0) {
      continue;
    }

    const start = document.positionAt(token.start);
    const end = document.positionAt(token.start + token.length);
    if (start.line === end.line) {
      builder.push(new Range(start, end), token.kind);
    }
  }
}

module.exports = { appendSemanticTokens };
