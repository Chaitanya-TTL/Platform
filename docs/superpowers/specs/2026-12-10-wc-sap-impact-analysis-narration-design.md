# WC→SAP Evidence-Grounded Impact Narration Design

## Intent

Improve broad WC→SAP impact answers by having the model explain the operational
significance of facts already retrieved and selected by deterministic composition.
The composer remains the authority for facts, source references, and citations.

## Goals

- Explain engineering change, inventory position, movement activity, accounting
  activity, and historical reconciliation when the composed evidence supports them.
- Synthesize related facts into concise cross-domain explanations; do not restate
  every fact or produce one-to-one paraphrases.
- Use only evidence already retrieved for the deterministic WC→SAP answer.
- Preserve the deterministic answer's fact values, evidence IDs, source IDs, and
  citations exactly; accept only the model-generated readable summary.
- Keep narrow deterministic routes and map/reduce behavior unchanged.

## Non-goals and constraints

- No new retrieval, relationship resolution, traversal, classification, or
  evidence-validation logic.
- No impact scoring, risk/confidence model, or inferred business outcomes.
- Do not let generated output replace or rewrite deterministic facts or citations.
- The model must not invent facts, relationships, risks, delays, shortages, or
  outcomes; every narrative statement must be supported by supplied evidence.

## Approaches

1. **Focused narration over composed evidence (selected):** make one model call
   after deterministic WC→SAP composition, using only the evidence selected for
   that answer and a task-specific prompt. Keep deterministic facts and citations
   unchanged, and use only the generated summary. This gives the model relevant
   source detail without reopening retrieval or map/reduce.
2. **General engineering-impact generation:** send the broader compiled context
   through the existing general answer path, then retain only its summary. This
   reuses more of the generic flow but risks less focused narration from unrelated
   context and is harder to isolate from other answer behavior.
3. **Narrate the deterministic summary text only:** smallest integration, but
   with less source detail for explaining why the values matter.

The user selected approach 1. If narration fails or returns invalid output, return
the existing deterministic summary with an explicit issue that narration was
unavailable; mark the result partial rather than silently presenting the fallback
as model analysis.

## Design

After the existing broad WC→SAP composer has built its answer, assemble a
request-bound model prompt from only the already-selected evidence. Ask the model
to explain what activity is occurring, which systems/domains are represented, and
why the evidence is operationally relevant. Instruct it to preserve the evidence's
meaning and exact values and not to infer unsupported relationships or outcomes.
The narration should connect related engineering, supply-chain, and financial
activity where supported, rather than repeat each value or field as a separate
sentence.

Use the existing model gateway and answer parser. The parsed readable narration
supplements the existing deterministic summary as a separate explanatory section;
it must not replace or shorten the deterministic engineering, inventory, movement,
accounting, or historical evidence sections. Its `Facts`, `Sources`, evidence IDs,
and citation IDs remain those produced by deterministic composition. Model-returned
structured fact, impact, or citation arrays are not adopted.

On provider failure or invalid model output, retain the deterministic summary and
evidence, add a specific narration-unavailable issue, and mark completeness
partial. Do not retry through map/reduce or perform additional retrieval.

No behavior changes for relationship-only, movement-only, accounting-only,
stock-only, or change-notice-only requests.

## Acceptance

- Broad WC→SAP tests show explanatory narrative using supplied change, inventory,
  movement, accounting, and reconciliation facts.
- The final summary retains the deterministic evidence sections and adds the
  model's explanation separately.
- The model is called once for this route; map/reduce and additional retrieval
  are not called.
- Deterministic fact values, evidence/source references, and citations are
  unchanged in the final answer.
- Model failure and invalid output return the deterministic evidence summary with
  an explicit issue and partial completeness.
- Narrow deterministic routes retain their existing behavior.
