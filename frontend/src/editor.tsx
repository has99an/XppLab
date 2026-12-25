import { useEffect, useRef } from "react";
import Editor, { loader, type OnMount } from "@monaco-editor/react";
import * as monaco from "monaco-editor/esm/vs/editor/editor.api";
import "monaco-editor/esm/vs/editor/contrib/find/browser/findController.js";
import "monaco-editor/esm/vs/editor/contrib/hover/browser/hoverContribution.js";
import EditorWorker from "monaco-editor/esm/vs/editor/editor.worker?worker";
import type { Diagnostic } from "./api";

self.MonacoEnvironment = { getWorker: () => new EditorWorker() };
loader.config({ monaco });
monaco.languages.register({ id: "xpp" });
monaco.languages.setMonarchTokensProvider("xpp", {
  tokenizer: {
    root: [
      [/\/\/.*$/, "comment"],
      [/\/\*/, "comment", "@comment"],
      [
        /\b(?:int|int64|real|str|boolean|container|void|List|Map|Set)\b/,
        "type",
      ],
      [
        /\b(?:if|else|while|for|break|continue|return|class|extends|new|static|public|private|protected|select|where|join|exists|notExists|order|by|firstOnly|forUpdate|ttsBegin|ttsCommit|ttsAbort|changeCompany|this|super|true|false|mod)\b/,
        "keyword",
      ],
      [/\b(?:info|strFmt|int2Str|str2Int|conPeek|conLen)\b/, "predefined"],
      [/\b\d+(?:\.\d+)?[lL]?\b/, "number"],
      [/"(?:[^"\\]|\\.)*"/, "string"],
      [/'(?:[^'\\]|\\.)*'/, "string"],
      [/[a-zA-Z_]\w*/, "identifier"],
      [/[{}()[\]]/, "delimiter"],
      [/[=+\-*/%!<>|&]+/, "operator"],
    ],
    comment: [
      [/[^*]+/, "comment"],
      [/\*\//, "comment", "@pop"],
      [/\*/, "comment"],
    ],
  },
});
monaco.editor.defineTheme("xpp-light", {
  base: "vs",
  inherit: true,
  rules: [
    { token: "keyword", foreground: "315E4A", fontStyle: "bold" },
    { token: "type", foreground: "795B28" },
    { token: "string", foreground: "9B4C28" },
    { token: "comment", foreground: "727E71" },
  ],
  colors: {
    "editor.background": "#F9FAF6",
    "editor.foreground": "#202622",
    "editorLineNumber.foreground": "#89958B",
    "editor.lineHighlightBackground": "#E9EEE6",
    "editorCursor.foreground": "#245744",
  },
});
monaco.editor.defineTheme("xpp-dark", {
  base: "vs-dark",
  inherit: true,
  rules: [
    { token: "keyword", foreground: "A6D6B7" },
    { token: "type", foreground: "E5C285" },
    { token: "string", foreground: "D9AE86" },
    { token: "comment", foreground: "829585" },
  ],
  colors: {
    "editor.background": "#19221E",
    "editor.foreground": "#E0E8DF",
    "editorLineNumber.foreground": "#76897B",
    "editor.lineHighlightBackground": "#26372B",
    "editorCursor.foreground": "#A6D6B7",
  },
});
type Props = {
  code: string;
  onChange: (s: string) => void;
  dark: boolean;
  fontSize: number;
  diagnostics?: Diagnostic[];
  line?: number;
  readOnly?: boolean;
  height?: string;
  onRun?: () => void;
  onCheck?: () => void;
};
export function CodeEditor({
  code,
  onChange,
  dark,
  fontSize,
  diagnostics = [],
  line,
  readOnly = false,
  height = "360px",
  onRun,
  onCheck,
}: Props) {
  const editor = useRef<monaco.editor.IStandaloneCodeEditor | null>(null);
  const dec = useRef<monaco.editor.IEditorDecorationsCollection | null>(null);
  const run = useRef(onRun),
    check = useRef(onCheck);
  run.current = onRun;
  check.current = onCheck;
  const mount: OnMount = (e) => {
    editor.current = e;
    dec.current = e.createDecorationsCollection();
    e.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.Enter, () =>
      run.current?.(),
    );
    e.addCommand(
      monaco.KeyMod.CtrlCmd | monaco.KeyMod.Shift | monaco.KeyCode.Enter,
      () => check.current?.(),
    );
  };
  useEffect(() => {
    const model = editor.current?.getModel();
    if (!model) return;
    monaco.editor.setModelMarkers(
      model,
      "xpp",
      diagnostics.map((d) => {
        const line = Math.min(
          model.getLineCount(),
          Math.max(1, d.line ?? d.span?.line ?? 1),
        );
        const col = Math.min(
          model.getLineMaxColumn(line),
          Math.max(1, d.column ?? d.span?.column ?? 1),
        );
        return {
          startLineNumber: line,
          endLineNumber: line,
          startColumn: col,
          endColumn: Math.min(col + 1, model.getLineMaxColumn(line)),
          message: d.message,
          severity: monaco.MarkerSeverity.Error,
        };
      }),
    );
  }, [diagnostics]);
  useEffect(() => {
    dec.current?.clear();
    if (line && editor.current) {
      dec.current?.set([
        {
          range: new monaco.Range(line, 1, line, 1),
          options: { isWholeLine: true, className: "trace-line" },
        },
      ]);
      editor.current.revealLineInCenterIfOutsideViewport(line);
    }
  }, [line]);
  return (
    <Editor
      height={height}
      language="xpp"
      theme={dark ? "xpp-dark" : "xpp-light"}
      value={code}
      onChange={(v) => onChange(v ?? "")}
      onMount={mount}
      options={{
        readOnly,
        minimap: { enabled: false },
        fontSize,
        fontFamily: '"JetBrains Mono", Consolas, monospace',
        automaticLayout: true,
        scrollBeyondLastLine: false,
        wordWrap: "on",
        padding: { top: 16, bottom: 16 },
        ariaLabel: "X++ source editor",
        tabSize: 4,
        renderLineHighlight: "line",
        accessibilitySupport: "auto",
      }}
      loading={<div className="loading">Loading editor…</div>}
    />
  );
}
