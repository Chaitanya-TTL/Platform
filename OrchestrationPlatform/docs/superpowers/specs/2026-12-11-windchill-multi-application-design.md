# Windchill Multi-Application Answer Design

## Intent

Allow one Windchill-anchored question to return requested facts from Codebeamer, Configit, and SAP, without changing the established Windchill-to-one-application pipelines.

## Goals

- Plan and retain requested fields independently for Windchill, Codebeamer, Configit, and SAP on the all-application route.
- Select the existing application-pair contexts independently and compose their answer sections without one application overwriting another.
- Preserve exact facts, citations, provenance, source separation, warnings, and the answer-v2 schema.
- Target an end-to-end response under 20 seconds through measurement and route-local optimization, not by adding a timeout.
- Demonstrate that existing Windchill-to-Codebeamer, Windchill-to-Configit, and Windchill-to-SAP requests retain their current behavior.

## Non-goals

- Changing field planning, intent detection, context selection, or summaries for existing single-pair requests.
- Replacing or refactoring the pair-specific relationship rules.
- Inferring cross-application relationships, merging distinct records, or relaxing current evidence requirements.
- Running each pair pipeline as a separate duplicate retrieval workflow.

## Constraints and anti-goals

- Scope the new behavior to a request whose normalized application set includes Windchill, Codebeamer, Configit, and SAP and has a Windchill part/native-ID anchor.
- Keep all other requests on their current path. Do not broaden fields or application scope on pair requests as a side effect.
- Preserve existing user-visible answer shapes and factual safeguards.
- If the all-application route exceeds the latency target, optimize only work unique to that route; do not skip applications or evidence to meet the target.

## Approaches considered

1. **Dedicated gated all-application route — selected.** Apply additive field planning and composable answer summaries only when all four applications and a Windchill anchor are selected. This adds a narrow route and dedicated tests while minimizing regression risk.
2. **Global additive resolver.** Union application fields for every multi-application request. This is simpler shared logic, but can change the existing pair pipelines' field sets, context selection, and latency.
3. **Run pair pipelines independently and merge.** This isolates pair logic, but duplicates retrieval and synthesis work and increases latency and merge complexity.

## Design

The route gate is evaluated from the normalized requested applications and Windchill identifier scope. On a match, planning builds the union of explicitly requested fields across the four applications and adds only identity fields required to retrieve the selected pair contexts. It does not let a Codebeamer or Configit intent predicate replace the application filter.

The existing Codebeamer, Configit, and SAP context builders remain the source of their respective evidence. The all-application answer path composes their summaries and carries forward structured facts, citations, warnings, and source evidence. It must not turn participation or source passages into relationships or imply a direct assignment without supporting evidence.

Requests that do not match the gate continue through the existing planner and summary logic unchanged.

## Verification

- Add resolver/planner tests proving that the all-application route retains each requested application's fields and required Windchill identity fields.
- Add negative gate tests proving that each existing pair request stays on the legacy path.
- Add regressions for existing Windchill-to-Codebeamer, Windchill-to-Configit, and Windchill-to-SAP selection and answer behavior.
- Add an all-application composition test with facts and citations from all three target applications; verify source separation, answer-v2 shape, missing-data caveats, and no invented relationships.
- Replay self-contained part-number and native-ID questions. Capture correlation IDs and per-stage/per-application timings; measure the all-application route against the under-20-second target without a timeout.

## Remaining implementation choices

Use the repository's existing planner and test helpers. Before implementation, inspect and preserve the current uncommitted changes in the affected runtime and test files. If current pair regressions fail before the change, record that baseline rather than broadening this work to fix unrelated failures.
