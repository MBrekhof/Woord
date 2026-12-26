// The page side of CodeEditor.cs. Messages in: code, problems, dark, start, press, mark. Messages out: loaded, ready, code, key, mark.
const host = window.chrome.webview;

require.config({ paths: { vs: 'vs' } });
require(['vs/editor/editor.main'], () => {
    const editor = monaco.editor.create(document.getElementById('code'), {
        language: 'csharp', automaticLayout: true, readOnly: true, minimap: { enabled: false }, scrollBeyondLastLine: false, ariaLabel: 'Macro',
        // A macro may come from the chat: nothing may hide to the right, and no link in it may lead out.
        wordWrap: 'on', links: false, unicodeHighlight: { nonBasicASCII: false, invisibleCharacters: true, ambiguousCharacters: true }
    });
    const model = editor.getModel();

    // Also for code that Woord sent: what was typed just before could still be on its way, so the last word is always from here.
    model.onDidChangeContent(() => {
        monaco.editor.setModelMarkers(model, 'woord', []);
        host.postMessage({ code: model.getValue() });
    });
    editor.onKeyDown(e => {
        const key = e.keyCode === monaco.KeyCode.F5 ? 'run' : e.keyCode === monaco.KeyCode.KeyS && e.ctrlKey ? 'save' : null;
        if (!key) return;
        e.preventDefault();
        e.stopPropagation();
        if (!e.browserEvent.repeat) host.postMessage({ key });
    });

    host.addEventListener('message', ({ data }) => {
        // A button of the window goes past here too, so that what was typed just before it arrives first.
        if (data.press) host.postMessage({ key: data.press });
        if (data.mark) host.postMessage({ mark: true });
        if (data.dark !== undefined) monaco.editor.setTheme(data.dark ? 'vs-dark' : 'vs');
        if (data.code !== undefined) {
            model.setValue(data.code);
            editor.focus();
        }
        if (data.problems) {
            const problems = data.problems.filter(p => p.line > 0);
            monaco.editor.setModelMarkers(model, 'woord', problems.map(p => {
                const line = Math.min(p.line, model.getLineCount());
                return {
                    severity: monaco.MarkerSeverity.Error, message: p.message, startLineNumber: line, endLineNumber: line,
                    startColumn: model.getLineFirstNonWhitespaceColumn(line) || 1, endColumn: model.getLineMaxColumn(line)
                };
            }));
            if (problems.length) {
                editor.setPosition({ lineNumber: problems[0].line, column: 1 });
                editor.revealLineInCenterIfOutsideViewport(problems[0].line);
            }
        }
        if (data.start) {
            // Not earlier: the code of Woord would replace what was typed before it came.
            editor.updateOptions({ readOnly: false });
            host.postMessage({ ready: true });
        }
    });
    host.postMessage({ loaded: true });
});
