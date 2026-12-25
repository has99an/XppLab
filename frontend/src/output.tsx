import type { Execution } from "./api";
import { ChevronLeft, ChevronRight, RotateCcw, Terminal } from "lucide-react";
export function Output({
  execution,
  step,
  setStep,
}: {
  execution: Execution | null;
  step: number;
  setStep: (n: number) => void;
}) {
  const frames = execution?.trace ?? [],
    frame = frames[step];
  return (
    <section className="output" aria-live="polite">
      <div className="pane-title">
        <Terminal size={15} /> Output{" "}
        {execution && (
          <span className="muted">
            {execution.steps} steps · {execution.durationMs} ms
          </span>
        )}
      </div>
      {!execution ? (
        <p className="muted">Run your code to see the result.</p>
      ) : (
        <>
          {execution.diagnostics.length > 0 && (
            <ul className="diagnostics">
              {execution.diagnostics.map((d, i) => (
                <li key={i}>
                  <strong>{d.code}</strong> · {d.line ?? d.span?.line ?? 1}:
                  {d.column ?? d.span?.column ?? 1} — {d.message}
                </li>
              ))}
            </ul>
          )}
          <pre className="console">
            {execution.output.length
              ? execution.output.join("\n")
              : "No output."}
          </pre>
        </>
      )}
      {frame && (
        <div className="trace-panel">
          <div className="row spread">
            <strong>Execution trace</strong>
            <small>
              Step {step + 1} / {frames.length}
            </small>
          </div>
          <p className="mono">
            Line {frame.line} · {frame.statement}
          </p>
          <dl className="variables">
            {Object.entries(frame.variables).map(([k, v]) => (
              <div key={k}>
                <dt>{k}</dt>
                <dd>{v}</dd>
              </div>
            ))}
          </dl>
          <div className="row">
            <button onClick={() => setStep(0)} aria-label="Restart trace">
              <RotateCcw size={15} />
            </button>
            <button
              disabled={step === 0}
              onClick={() => setStep(step - 1)}
              aria-label="Previous step"
            >
              <ChevronLeft size={16} />
            </button>
            <input
              aria-label="Trace step"
              type="range"
              min={0}
              max={frames.length - 1}
              value={step}
              onChange={(e) => setStep(+e.target.value)}
            />
            <button
              disabled={step >= frames.length - 1}
              onClick={() => setStep(step + 1)}
              aria-label="Next step"
            >
              <ChevronRight size={16} />
            </button>
          </div>
        </div>
      )}
    </section>
  );
}
