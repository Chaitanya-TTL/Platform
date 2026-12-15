"use client";

import { useEffect, useState } from "react";
import type { CSSProperties } from "react";
import styles from "./LatticeLoader.module.css";

type GridSize = 3 | 4;
type LoaderStatus = "working" | "done" | "error";
type PatternDefinition = {
  cells: readonly (number | null)[];
  loop?: number;
  scale?: number;
  lit?: number;
};

const PATTERNS: Record<string, Partial<Record<GridSize, PatternDefinition>>> = {
  arrow: { 3: { cells: [1, 2, 3, 0, 1, 2, 1, 2, 3], loop: 7.2 } },
  dots: { 3: { cells: [0, 1, 2, 0, 1, 2, 0, 1, 2], loop: 3, scale: 2.4 } },
  ripple: { 3: { cells: [2, 1, 2, 1, 0, 1, 2, 1, 2], loop: 4.8, scale: 1.5 } },
  spiral: { 3: { cells: [0, 1, 2, 7, 8, 3, 6, 5, 4], loop: 9, scale: 1.2, lit: 0.35 } },
  orbit: {
    3: { cells: [0, 1, 2, 7, null, 3, 6, 5, 4], loop: 8, scale: 1.2 },
    4: { cells: [0, 1, 2, 3, 11, null, null, 4, 10, null, null, 5, 9, 8, 7, 6], loop: 6, scale: 1.2, lit: 0.45 },
  },
  snake: {
    3: { cells: [0, 1, 2, 5, 4, 3, 6, 7, 8], loop: 9, lit: 0.35 },
    4: { cells: [0, 1, 2, 3, 7, 6, 5, 4, 8, 9, 10, 11, 15, 14, 13, 12], loop: 16, lit: 0.25 },
  },
  sweep: { 4: { cells: [0, 1, 2, 3, 1, 2, 3, 4, 2, 3, 4, 5, 3, 4, 5, 6], loop: 5, lit: 0.45 } },
  spin: { 4: { cells: [0, 0, 1, 1, 0, 0, 1, 1, 3, 3, 2, 2, 3, 3, 2, 2], loop: 4, scale: 1.6, lit: 0.35 } },
  rain: { 4: { cells: [0, 2, 1, 3, 1, 3, 2, 4, 2, 4, 3, 5, 3, 5, 4, 6], loop: 4, scale: 1.2, lit: 0.35 } },
  pulse: { 4: { cells: [2, 1, 1, 2, 1, 0, 0, 1, 1, 0, 0, 1, 2, 1, 1, 2], loop: 2.4, scale: 2.5, lit: 0.45 } },
};

const DEFAULT_PATTERN: Record<GridSize, string> = { 3: "orbit", 4: "sweep" };
const MARKS: Record<GridSize, Record<Exclude<LoaderStatus, "working">, readonly number[]>> = {
  3: { done: [2, 3, 5, 7], error: [0, 2, 4, 6, 8] },
  4: { done: [7, 8, 10, 13], error: [0, 3, 5, 6, 9, 10, 12, 15] },
};

function resolvePattern(pattern: string | PatternDefinition, grid: GridSize): Required<PatternDefinition> {
  if (typeof pattern === "string") {
    const selected = PATTERNS[pattern]?.[grid] ?? PATTERNS[DEFAULT_PATTERN[grid]]?.[grid];
    if (!selected) throw new Error(`Missing default loader pattern for ${grid}x${grid} grid`);
    return { cells: selected.cells, loop: selected.loop ?? 1, scale: selected.scale ?? 1, lit: selected.lit ?? 0.62 };
  }

  const cells = Array.from({ length: grid * grid }, (_, index) => pattern.cells[index] ?? null);
  const max = Math.max(0, ...cells.filter((value): value is number => value !== null));
  return {
    cells,
    loop: pattern.loop ?? max + 4.2,
    scale: pattern.scale ?? 1,
    lit: pattern.lit ?? 0.62,
  };
}

function formatDuration(deciseconds: number): string {
  return deciseconds < 600
    ? `${(deciseconds / 10).toFixed(1)}s`
    : `${Math.floor(deciseconds / 600)}m ${((deciseconds % 600) / 10).toFixed(1)}s`;
}

function spokenDuration(deciseconds: number): string {
  return deciseconds < 600
    ? `${(deciseconds / 10).toFixed(1)} seconds`
    : `${Math.floor(deciseconds / 600)} minutes ${((deciseconds % 600) / 10).toFixed(1)} seconds`;
}

export interface LatticeLoaderProps {
  label?: string;
  doneLabel?: string;
  errorLabel?: string;
  status?: LoaderStatus;
  pattern?: string | PatternDefinition;
  grid?: GridSize;
  shape?: "square" | "round";
  color?: string;
  doneColor?: string;
  errorColor?: string;
  cellSize?: number;
  gap?: number;
  fontSize?: number;
  step?: number;
  idleOpacity?: number;
  glow?: boolean;
  glowColor?: string;
  showTimer?: boolean;
  elapsed?: number;
  className?: string;
  style?: CSSProperties;
}

export default function LatticeLoader({
  label = "Thinking",
  doneLabel = "Done in",
  errorLabel = "Failed after",
  status = "working",
  pattern = "orbit",
  grid = 3,
  shape = "round",
  color = "currentColor",
  doneColor = "#22c55e",
  errorColor = "#ef4444",
  cellSize = 6,
  gap = 2,
  fontSize = 14,
  step = 90,
  idleOpacity = 0.15,
  glow = false,
  glowColor = "",
  showTimer = true,
  elapsed,
  className = "",
  style,
}: LatticeLoaderProps) {
  const patternDefinition = resolvePattern(pattern, grid);
  const mark = status === "working" ? "done" : status;
  const cycle = Math.round(patternDefinition.loop * step * patternDefinition.scale);
  const [clock, setClock] = useState(() => ({
    status,
    deciseconds: Math.round((elapsed ?? 0) * 10),
  }));
  const elapsedDeciseconds = elapsed !== undefined
    ? Math.round(elapsed * 10)
    : status === "working" && clock.status !== "working"
      ? 0
      : clock.deciseconds;

  useEffect(() => {
    if (elapsed !== undefined || status !== "working") return;

    const startedAt = performance.now();
    const interval = window.setInterval(() => {
      setClock({
        status: "working",
        deciseconds: Math.floor((performance.now() - startedAt) / 100),
      });
    }, 100);
    return () => window.clearInterval(interval);
  }, [elapsed, status]);

  const announce = status === "working"
    ? `${label}, in progress`
    : `${status === "done" ? doneLabel : errorLabel}${showTimer ? ` ${spokenDuration(elapsedDeciseconds)}` : ""}`;
  const loaderStyle = {
    "--ll-n": grid,
    "--ll-cell": `${cellSize}px`,
    "--ll-gap": `${gap}px`,
    "--ll-font": `${fontSize}px`,
    "--ll-color": color,
    "--ll-mark": status === "error" ? errorColor : doneColor,
    "--ll-idle": idleOpacity,
    "--ll-glow": glowColor || color,
    "--ll-mark-glow": glowColor || (status === "error" ? errorColor : doneColor),
    "--ll-cycle": `${cycle}ms`,
    ...style,
  } as CSSProperties;

  return (
    <span
      role="status"
      className={`${styles.loader}${className ? ` ${className}` : ""}`}
      data-status={status}
      data-shape={shape}
      data-glow={glow ? "" : undefined}
      style={loaderStyle}
    >
      <span className={styles.grid} aria-hidden="true">
        <span className={`${styles.layer} ${styles.run}`}>
          {patternDefinition.cells.map((unit, index) => (
            <span
              key={index}
              className={styles.cell}
              data-hole={unit === null ? "" : undefined}
              data-lit={patternDefinition.lit !== 0.62 ? Math.round(patternDefinition.lit * 100) : undefined}
              style={unit === null ? undefined : { animationDelay: `${Math.round(unit * step * patternDefinition.scale)}ms` }}
            />
          ))}
        </span>
        <span className={`${styles.layer} ${styles.mark}`}>
          {patternDefinition.cells.map((_, index) => (
            <span
              key={index}
              className={styles.cell}
              data-on={status !== "working" && MARKS[grid][mark].includes(index) ? "" : undefined}
            />
          ))}
        </span>
      </span>
      <span className={styles.label} aria-hidden="true">
        <span className={styles.text} data-active={status === "working" ? "" : undefined}>{label}</span>
        <span className={styles.text} data-active={status === "done" ? "" : undefined}>{doneLabel}</span>
        <span className={styles.text} data-active={status === "error" ? "" : undefined}>{errorLabel}</span>
      </span>
      {showTimer ? (
        <span className={styles.timer} aria-hidden="true">
          {formatDuration(elapsedDeciseconds)}
        </span>
      ) : null}
      <span className={styles.sr}>{announce}</span>
    </span>
  );
}
