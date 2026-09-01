'use strict';

const assert = require('node:assert/strict');
const test = require('node:test');
const { appendSemanticTokens } = require('../semanticTokens');

test('uses the string token type required by the VS Code range overload', () => {
  const calls = [];
  const builder = { push: (...arguments_) => calls.push(arguments_) };
  const document = {
    positionAt(offset) {
      return { line: 0, character: offset };
    },
  };
  class Range {
    constructor(start, end) {
      this.start = start;
      this.end = end;
    }
  }

  appendSemanticTokens(
    builder,
    document,
    Range,
    [{ start: 2, length: 6, kind: 'alexHeaderName' }],
    new Set(['alexHeaderName']),
  );

  assert.equal(calls.length, 1);
  assert.equal(calls[0][1], 'alexHeaderName');
  assert.equal(calls[0].length, 2);
});
