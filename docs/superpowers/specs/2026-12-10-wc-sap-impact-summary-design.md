# WC→SAP Impact Summary Composition Design

## Intent

Broad Windchill Part impact questions should describe the existing engineering and
supply-chain impacts using the deterministic WC→SAP evidence already supported by
the runtime. Today, broad requests continue into map/reduce synthesis, while
questions mentioning change activity can return from the change-only route before
SAP resolution and retrieval.

## Goals

- For broad impact questions about a Windchill Part, resolve the existing SAP
  Material relationship and compose a single deterministic answer from the
  existing change, stock, movement, accounting, and history evidence.
- Summarize only available values, retain source evidence/citations, and avoid
  model synthesis for this answer path.
- Include engineering change, inventory position, movement totals, accounting
  counts/impacts, and history/reconciliation metrics when those facts are present.
- Preserve existing behavior for narrow relationship, stock, movement,
  accounting, and change-only questions.

## Non-goals and constraints

- No new relationships, applications, graph traversal, entity discovery,
  relationship validation/re-resolution, trust or confidence stages, ranking, or
  fallback relationship discovery.
- No new retrieval service or data source. Reuse the current bounded Windchill
  change-fact retrieval and the existing WC→SAP fact traversal for registered
  SAP fields.
- Do not alter narrow-question routing or its deterministic answer formats.
- Do not invent missing values or dump all movement/accounting records into a
  broad summary.

## Approaches

1. **Fully deterministic composition (selected):** gather the output of the
   existing bounded change and WC→SAP fact routes, then format a concise,
   sectioned impact summary directly from those facts. This ensures the requested
   evidence cannot be omitted by the answer model.
2. **Deterministic retrieval followed by model synthesis:** provide the same
   sections to a single synthesis call. This allows more narrative variation,
   but the model can still omit required values and preserves the current
   failure mode.

The user selected the first approach because broad impact answers must reliably
include the retrieved deterministic results.

## Design

Recognize broad impact composition only for a broad impact question with a
Windchill Part subject; leave existing narrow routes unchanged. Do not let the
change-only early-return path consume a combined broad impact question. Reuse its
current bounded Windchill change-field request to obtain the existing Change
Notice/Task facts, then continue through the existing configured Part→SAP
relationship traversal and its registered SAP fact retrieval. Compose the
answer before the generic map/reduce synthesis path.

Build stable sections from retrieved facts only:

- Engineering Change: notice number, status, description, and connected task.
- Inventory Position: available stock metrics, value, plant, and units.
- Movement Activity: movement count/documents and net quantity/value deltas.
- Accounting Activity: document/line counts and concise available financial
  impacts, including production-order or major G/L impacts when present.
- Historical Impact: existing movement/accounting counts, net deltas, and
  reconstruction/reconciliation metrics.

Use the existing relationship result and fact evidence; do not perform another
relationship resolution. Preserve citations for facts included in the answer.
If a section has no retrieved facts, omit that section rather than synthesizing
or fabricating it. If no impact facts are available, return a deterministic
no-evidence/partial result for this broad route rather than falling through to
map/reduce synthesis.

## Acceptance

Tests must prove that broad questions such as “What supply-chain impacts exist
for WTPart:1717121?” and “What change activity, inventory activity, and
accounting activity are associated with this part?” use deterministic retrieved
evidence and do not call the model. The answer must contain Change Notice `00042`,
SAP Material `MAT7893`, movement count, accounting-document count, inventory
value, and available reconciliation metrics. Narrow routes must retain their
existing result behavior.
