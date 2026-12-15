# WC→SAP Narration Grounding Design

## Intent

Keep the LLM's separate “Impact Interpretation” useful without letting source
metadata be mistaken for business activity, and make the answer partial when an
activity explicitly requested by the user has no corresponding facts.

## Chosen approach

Create a narration-only projection of the already selected deterministic facts.
Pass business labels, exact values, units, currencies, relevant business
dimensions, and observation dates; omit evidence/citation IDs, authorization
data, transformation traces, and provider/provenance metadata. Keep the full
deterministic facts and citations unchanged in the returned answer.

For combined change-activity questions, select Windchill notice and task facts
only through the selected part's accepted relationship path: the part (or its
represented occurrence) is affected by the notice, and the notice implements
the task. Do not let unrelated snapshot notices or tasks affect the section.

Update the narration prompt to limit statements to activity represented by the
projected facts. Metadata such as fallback source/status is not accounting,
engineering, or operational activity. If the question explicitly requests an
activity that has no facts in the composed sections, the interpretation should
say that the supplied evidence does not contain it.

Set answer completeness to partial when a requested activity section is absent.
Keep the existing narration path for partial answers as well as complete ones.
The narration should preserve known evidence gaps and linkage uncertainty, and
must not turn missing evidence into a claim that the activity does not exist.
Do not inspect, validate, reject, or rewrite generated model prose; do not add
another model call.

## Alternatives considered

- **Strengthen the existing prompt only:** too weak by itself; the current prompt
  already prohibits unsupported claims and the model still produced them.
- **Add evidence-linked output validation:** could block or reject model prose,
  but the user explicitly does not want extra narration checks; not selected.
- **Bypass narration for incomplete answers:** not selected; the user prefers
  the readable model-generated interpretation, with the existing grounding
  prompt and explicit caveats retained.
- **Use a narration-only business-fact projection and clearer prompt:** selected
  for complete answers because it removes metadata that could be misread while
  preserving deterministic facts and avoiding output validation.

## Scope and constraints

- Scope only Windchill change facts to the selected part's accepted relationship
  path; do not change SAP relationship resolution, deterministic business fact
  values or citations, routing, classification, or map/reduce.
- Apply the compact projection only to the WC→SAP narration model request.
- Use the already composed sections and explicitly named requested activities to
  determine partial completeness; do not add a new model-based classifier.
- Do not add a model-output validator, claim checker, or secondary model call.

## Success criteria

- For inventory-only evidence and a question requesting change, inventory, and
  accounting activity, narration discusses only supported inventory facts and
  identifies change/accounting evidence as absent from the supplied evidence.
- The result is `partial` for the missing requested activities.
- The deterministic summary, facts, sources, and citations remain unchanged.
- For partial answers, narration remains enabled and preserves known evidence
  gaps and linkage uncertainty without claiming unsupported activity links.
- No output validation or additional model call is introduced.
