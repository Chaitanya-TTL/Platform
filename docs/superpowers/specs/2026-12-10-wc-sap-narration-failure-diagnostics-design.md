# WC→SAP Narration Failure Diagnostics Design

## Intent

Make a failed WC→SAP narration understandable from both the returned answer and
the correlated server trace, without changing deterministic evidence or exposing
provider internals to the answer recipient.

## Current behavior

`ImpactAnswerService` classifies narration failures with a `reasonCode` and emits
an `impact.narration.unavailable` trace event. The returned `ValidationIssue`
uses the generic `wc-sap-narration-unavailable` code and message, so the UI
cannot identify the failed stage. The runtime mapper already includes issue
messages in answer text; no new API or UI contract is needed.

## Goals and constraints

- Keep `wc-sap-narration-unavailable` and partial-answer behavior unchanged.
- Show the stable, non-sensitive narration failure category in the returned
  issue message.
- Ensure correlated structured traces report the category and safe technical
  details such as exception type and HTTP status when available.
- Do not expose raw provider messages, prompts, model output, or evidence in the
  answer.
- Preserve the deterministic summary, facts, sources, citations, retrieval, and
  map/reduce behavior exactly.

## Approaches

1. **Safe reason in the answer and correlated server trace (selected):** add
   the existing reason code to the unavailable issue message, and make the
   structured failure trace consistently include that code and bounded
   technical metadata. This gives the user a visible category while retaining
   deeper diagnostics server-side.
2. **Server trace only:** retain a generic answer and improve logs. This avoids
   response changes but leaves the user unable to tell why narration failed.
3. **New diagnostic response object:** add structured diagnostic fields to the
   API and carry them through the frontend. This is more explicit, but expands
   the contract when the existing issue message already reaches the UI.

## Design

Use the existing branch-specific reason codes for context, prompt assembly,
prompt budget, provider timeout/failure, response correlation, and invalid
model output. Include the reason code in the existing narration-unavailable
issue message while keeping its issue code unchanged. Keep one correlated
`impact.narration.unavailable` trace event per failure; include exception type
and HTTP status only where safely available. Do not add arbitrary exception
messages or raw provider payloads to the user-visible answer.

Add focused tests proving that representative failure branches retain the
deterministic answer, report the correct reason in the issue message, and emit
correlated trace diagnostics. Verify that success behavior and deterministic
facts/citations remain unchanged.

## Non-goals

- No new retrieval, relationship resolution, composition, narration prompting,
  or answer-generation behavior.
- No change to deterministic fact values, citations, completeness, or the
  generic issue code.
- No frontend contract change or additional diagnostic endpoint.
