# Windchill–Codebeamer dual-retrieval diagnostics and evaluation

## Intent

Improve root-cause visibility when a cross-application question fails to route,
retrieve, preserve, synthesize, or cite Windchill and Codebeamer facts. Then
exercise the pipeline with 15 live questions: seven that explicitly say
“Windchill” and “Codebeamer,” and eight that rely on domain attributes instead
of application names.

The user selected structured summary diagnostics. Routine traces must not
include raw question text, source values, retrieved passages, prompts, or
answers.

## Current state

The runtime already has a correlated `CopilotExecutionTrace` stream. In
Development, summary tracing is enabled and full-payload tracing is disabled.
Current events cover question interpretation, routing, retrieval plans and
outcomes, context compilation, prompt assembly, model calls, scope validation,
citation resolution, and final disposition. Full-payload mode includes
investigation content and can produce very large logs; it remains off.

The summary events expose useful request-level counts and timings, but do not
consistently make the implicit Windchill–Codebeamer selection and per-source,
per-field evidence flow visible as one diagnostic trail. Retrieval and context
counts can show that evidence disappeared without always identifying the
application/field boundary or the stage decision responsible.

## Approaches considered

1. **Extend existing structured summaries (selected).** Add safe, correlated
   decision and count fields to the existing trace events. This reuses the
   current schema, logger, configuration, and test fixtures, and gives
   actionable root-cause evidence without storing investigation content.
2. **Enable full-payload tracing during the test run.** This exposes prompts
   and values directly, but includes sensitive investigation content and has
   previously generated about 110 MB for three requests. It is not suitable
   for routine or broad replay logging.
3. **Create a second diagnostic logger or trace store.** This duplicates
   correlation, retention, configuration, and privacy behavior without a
   clear benefit over extending the existing trace.

## Goals

- For each request, expose whether the Windchill–Codebeamer path was selected
  and whether selection came from explicit application terms or inferred
  fields.
- Make the planner's requested applications and field IDs inspectable in
  summary mode.
- Report retrieved, compiled, answer-carried, and cited counts by source
  application and factual field, without recording field values or record IDs.
- Aggregate context inclusions/omissions by candidate kind, application, and
  stable reason code so evidence loss can be localized.
- Preserve request/trace IDs, snapshot revision, stage timings, prompt token
  metrics, model-call outcomes, citation-resolution counts, and final
  disposition in one request-correlated trace.
- Run 15 fresh live Copilot questions and retain the prompt, readable answer,
  quality verdict, browser elapsed time, correlated request ID, and terminal
  trace result in the replay ledger.

## Non-goals

- Do not enable full-payload tracing or log raw question, prompt, source,
  candidate, passage, or answer text in routine diagnostics.
- Do not change retrieval eligibility, ranking, candidate retention,
  relationship semantics, prompt content, or answer behavior as part of the
  logging-only change.
- Do not increase or add timeouts. A live answer over 20 seconds fails the
  evaluation and is stopped at the agreed cutoff so its trace can be inspected.
- Do not infer a specific Part-to-Requirement assignment from investigation
  scope, matching identifiers, or missing URI values.

## Proposed trace detail

Extend the existing trace summary rather than introducing a new logging path.
Use bounded, stable fields:

- **Routing/planning:** `explicitWindchillMention`,
  `explicitCodebeamerMention`, `windchillCodebeamerPathSelected`,
  `selectionReasonCode`, requested source applications, and requested factual
  field IDs.
- **Retrieval:** for each source application and field ID, requested/result
  counts and outcome; include provider duration and stable failure reason
  codes. Do not emit candidate IDs or values.
- **Context compilation:** included and omitted counts grouped by candidate
  kind/application and omission reason code; include whether each requested
  application had any retrieved/compiled candidates.
- **Answer/evidence:** factual answer counts by application/field and
  requested/resolved/unresolved citation counts, alongside disposition and
  issue codes.
- **Generation:** retain current prompt-size breakdown, model token usage,
  provider duration, map/reduce counts, and concurrency metrics where those
  stages run.

Any exception details remain limited to type/status and stable reason codes;
do not include exception messages that could contain request data. Summary
traces must remain useful when a stage returns zero results.

## 15-question evaluation

Use the currently accepted `steering` investigation, recording its actual
snapshot revision with every run. Submit each prompt in a fresh Copilot
conversation. The seven explicit prompts must contain both application names.
The eight implicit prompts must not contain “Windchill” or “Codebeamer”; they
use field names that should map to the two sources. Each rubric checks that
the trace selected and attempted retrieval from both applications, that the
answer preserves supplied values and provenance with citations, and that it
does not claim an unsupported individual Part-to-Requirement assignment.
If a requested value is absent, a clearly reported evidence gap is acceptable;
inventing a value or suppressing supplied evidence is not.

### Explicit application-name questions (7)

1. For Windchill Part number `0000003874`, report its Windchill part number and
   revision together with every supplied Codebeamer Requirement ID and title.
   Cite each value, and do not imply that the selector proves an individual
   Part-to-Requirement link.
2. What lifecycle state and product view are recorded for the Windchill Part,
   and what status and priority are recorded for the supplied Codebeamer
   Requirements? Include source citations and missing fields.
3. Retrieve the Windchill Part's dimensions and weight alongside the supplied
   Codebeamer Requirements' descriptions, categories, and severities. Preserve
   exact values and cite each one.
4. Compare the Windchill Part's version/latest values with the Codebeamer
   Requirements' version/stale values. Keep the two systems' fields distinct;
   do not infer equivalence.
5. What material and chemical composition values are recorded for the
   Windchill Part, and what project and tracker values are recorded for each
   Codebeamer Requirement? Cite values and report unavailable fields.
6. For Windchill Part number `0000003874`, give the Windchill identity and
   lifecycle state and the Codebeamer Requirement IDs, titles, and priorities.
   Retain every supplied candidate and distinguish assumed scope from a
   verified assignment.
7. List the Windchill Part number and preferred product ID together with each
   Codebeamer Requirement's ID, title, and status. Explain that values from
   different systems do not by themselves prove a relationship.

### Attribute-led questions (8)

1. For part number `0000003874`, give its part revision and lifecycle state,
   then list every supplied requirement's ID, title, and status with citations.
2. What product view is recorded for the part, and what priorities and
   categories are recorded for the supplied requirements?
3. Show the part's dimensions and weight alongside the requirements'
   descriptions and severities. Preserve missing values and cite every
   reported fact.
4. Does the part have a latest-version flag and revision? Also report each
   requirement's version and stale value, without treating those fields as
   equivalent.
5. Which project and tracker contain the supplied requirements, and what
   material-composition value is recorded for the part?
6. List the part's preferred product ID and source role, then the supplied
   requirements' titles and statuses. Do not infer which requirement belongs
   to the part.
7. Compare the part's revision and lifecycle state with each requirement's
   status and priority. State whether the supplied evidence establishes a
   specific assignment.
8. What part number and product view are recorded, and what source execution
   ID and stale status appear for each supplied requirement?

### Per-question acceptance and failure handling

- A live answer is within target only when the final answer is rendered within
  20 seconds from submission.
- The trace must confirm both applications were selected in the applicable
  retrieval plan, that the fact-retrieval stage ran, and that each application
  has its own result count for every question in both groups. A response that
  happens to mention both applications without the corresponding trace
  evidence is not a pass.
- Assess factual accuracy, requested-field completeness, provenance/citation
  resolution, scope correctness, and latency. Preserve all supplied
  candidates, including conflicts.
- On the first failed case, stop that request at the cutoff if it is still
  running; inspect its correlated trace to locate planning, retrieval,
  context-compilation, prompt/model, answer-assembly, or citation failure.
  Add a focused regression before changing production behavior. Rerun the
  failed question before moving on, then continue the remaining set.

## Constraints and open implementation decisions

- Extend `ImpactAnswerService` trace events and focused tests, along with
  directly related diagnostic documentation. Keep the existing trace schema
  and sink.
- Use the existing `steering` investigation without refreshing it mid-run;
  record any observed revision change rather than silently mixing snapshots.
- The implementation may choose the smallest event additions that provide
  the grouped routing/retrieval/context/answer data above; field IDs and
  application names are permitted, raw values are not.
