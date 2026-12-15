# Query-Scoped Broad Retrieval Design

## Intent

Reduce context and model time for explicit-topic, cross-application questions while retaining every source-backed fact, passage, caveat, and citation associated with the resolved topic. The Steering replay showed that an unresolved topic falls back to the full investigation: 1,547 facts and 490 application-participation records became 14 map calls, most near 126K input tokens; a map call timed out and the UI failed after 3m54s.

## Approaches

1. **Increase concurrency or split prompts more finely.** Rejected: the measured workload still contains about 1.4M input tokens, and prior concurrency-4 runs had provider failures/timeouts. Neither change establishes a sub-20-second result.
2. **Always cap or rank candidates.** Rejected: this can hide conflicting values, provenance, or relevant source text.
3. **Scope explicit-topic requests through exact source-evidence matches (recommended and selected).** Extract a topic only for supported explicit-topic, multi-application questions; reuse the protected source-evidence route’s exhaustive concept matching; scope facts and participation to every canonical entity linked to matching records. Apply no top-K or count cap.

## Goals and non-goals

- Keep narrow-question behavior and the provider model, deployment, timeout, retry policy, and default concurrency unchanged.
- For an explicit topic and requested applications, retain all matching source passages and all facts/participation linked to their canonical entity IDs, with existing provenance and citation resolution.
- Exclude unrelated investigation records only when the protected source-evidence route confirms a concept match and returns linked canonical entity IDs.
- Leave exhaustive requests such as “Summarize everything captured in this investigation” investigation-wide; do not claim that such requests meet 20 seconds without further evidence.
- Do not add a ranking cutoff, partial-answer behavior, runtime answer-rejection gate, or silent fallback.

## Design

1. Extend workload planning to extract a topic for the supported cross-application representation form (for example, “How is Steering represented across SAP, Configit, Windchill, and Codebeamer?”). Do not assign a topic to exhaustive-investigation requests.
2. Keep the existing protected source-evidence query, application constraints, authorization checks, and exact concept matching. Add query diagnostics that distinguish “concept matched and scoped” from “no match; existing broad fallback used,” including a match count but no source text or identifiers.
3. Only when concept filtering was applied, and the returned passages contain canonical entity IDs, use the union of those IDs to scope fact and application-context retrieval. Preserve every matching passage and every returned record linked to those IDs. If no concept match or no linked IDs exist, retain the existing investigation-wide retrieval behavior and report that scope outcome.
4. Add payload-free telemetry for whether concept scope was applied and the counts of matching passages, linked entities, and retrieved facts/participation. Preserve request, authorization, snapshot, and citation bindings.
5. Verify the fixed cross-application replay in the browser, then measure elapsed time and evidence/citation coverage. A miss remains a miss; the 20-second target is not claimed unless the measured replay passes.

## Acceptance tests

- The supported cross-application representation question extracts only its explicit topic; exhaustive-summary and unrelated questions do not gain an inferred topic.
- The protected source-evidence route returns every concept match and marks the result scoped; when there are no matches it preserves the current broad fallback and marks it unscoped.
- Runtime retrieval scopes facts and application participation to the complete union of canonical IDs from a confirmed concept-filtered result, while preserving all matched passage text and references.
- No-match, missing-ID, narrow-question, authorization, snapshot-binding, and citation-resolution behavior remains unchanged.
- The same four-application Steering replay completes in under 20 seconds with no provider failures/timeouts and with its matched evidence/citations preserved. Otherwise record the measured gap.

## Constraint amendment

This design supersedes the earlier “do not change retrieval eligibility” constraint only for explicit-topic, multi-application questions with confirmed exact concept matches. All prior no-cap, no-evidence-loss-within-the-resolved-topic, authorization, provenance, and provider constraints remain in force. The user selected this direction after reviewing the live failure evidence.
