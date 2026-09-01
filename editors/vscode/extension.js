'use strict';

const childProcess = require('child_process');
const path = require('path');
const vscode = require('vscode');
const { appendSemanticTokens } = require('./semanticTokens');

const tokenTypes = [
  'alexHeaderMarker',
  'alexHeaderName',
  'property',
  'type',
  'string',
  'number',
  'keyword',
  'variable',
  'operator',
  'alexPunctuation',
  'comment',
];

const legend = new vscode.SemanticTokensLegend(tokenTypes);
const supportedTokenTypes = new Set(tokenTypes);

function activate(context) {
  const output = vscode.window.createOutputChannel('Alex Language');
  const server = context.asAbsolutePath(path.join('server', 'bin', 'Alex.Colorizer.dll'));
  const provider = {
    provideDocumentSemanticTokens(document, cancellationToken) {
      return classifyDocument(document, cancellationToken, server, output);
    },
  };

  context.subscriptions.push(
    output,
    vscode.languages.registerDocumentSemanticTokensProvider(
      { language: 'alex', scheme: '*' },
      provider,
      legend,
    ),
  );
}

function classifyDocument(document, cancellationToken, server, output) {
  return new Promise((resolve, reject) => {
    const process = childProcess.spawn('dotnet', [server], {
      windowsHide: true,
      stdio: ['pipe', 'pipe', 'pipe'],
    });
    const stdout = [];
    const stderr = [];
    let finished = false;

    const cancellation = cancellationToken.onCancellationRequested(() => {
      if (!finished) {
        process.kill();
        finished = true;
        resolve(null);
      }
    });

    process.stdout.on('data', chunk => stdout.push(chunk));
    process.stderr.on('data', chunk => stderr.push(chunk));
    process.on('error', error => completeWithError(error));
    process.on('close', code => {
      if (finished) {
        return;
      }

      if (code !== 0) {
        completeWithError(new Error(
          `Alex parser exited with code ${code}: ${Buffer.concat(stderr).toString('utf8')}`,
        ));
        return;
      }

      try {
        const parsed = JSON.parse(Buffer.concat(stdout).toString('utf8'));
        const builder = new vscode.SemanticTokensBuilder(legend);
        appendSemanticTokens(builder, document, vscode.Range, parsed, supportedTokenTypes);

        finished = true;
        cancellation.dispose();
        resolve(builder.build());
      } catch (error) {
        completeWithError(error);
      }
    });

    process.stdin.on('error', completeWithError);
    process.stdin.end(document.getText(), 'utf8');

    function completeWithError(error) {
      if (finished) {
        return;
      }

      finished = true;
      cancellation.dispose();
      output.appendLine(error.stack || String(error));
      reject(error);
    }
  });
}

function deactivate() {}

module.exports = { activate, deactivate };
