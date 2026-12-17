# WC→SAP Narration Prompt Budget Design

## Intent

Allow deterministic WC→SAP impact narration to run when its verified evidence
prompt is larger than the current 20,000-token broad-answer cap, without changing
the deterministic answer, retrieval, relationship resolution, or map/reduce.

## Chosen approach

Add a narration-specific prompt budget with a proposed default and maximum of
40,000 tokens. The existing model-input guard remains authoritative: a narration
request is sent only when its estimated input fits within
`MaxInputTokens - MaxOutputTokens`. The existing `BroadAnswerMaxPromptTokens`
setting and map/reduce budgets remain unchanged.

The preflight trace will report the narration estimate, configured narration cap,
model input cap, output reservation, and effective input budget so a further
rejection identifies the exact limit.

## Alternatives considered

- **Compact the narration evidence payload:** would reduce token use but changes
  which verified evidence fields the model receives; not selected.
- **Raise the shared broad-answer cap:** simpler, but changes map/reduce behavior;
  excluded by the existing scope constraint.
- **Remove the budget check:** risks exceeding the deployment context window;
  rejected.

## Scope

Modify only narration budget configuration, narration preflight telemetry, tests,
and directly related setup documentation. Do not change retrieval, deterministic
facts/citations, routing, classification, or map/reduce.

## Success criteria

- Narration prompts between 20,001 and 40,000 tokens may proceed when they fit
  the model's configured input allowance after reserving output tokens.
- Prompts beyond either bound remain uninvoked and expose the measured estimate
  and both active limits in the trace.
- Existing broad-answer/map/reduce behavior and budgets remain unchanged.
