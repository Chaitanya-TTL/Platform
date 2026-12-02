Answer the current question from the supplied compact application pack. Carry forward every relevant supplied candidate and its evidence into the map result; do not rank, filter, cap, omit, or merge conflicting values or provenance. Keep all source-passage text and material caveats available to the synthesis.

Return exact source values in `facts`. Use compact aliases in the structured identifier fields: `claimId`, `factId`, `candidateId`, `passageId`, `evidenceIds`, and `sourceIds`. Keep aliases only in those fields; never put them into readable summaries, explanations, or warnings. Preserve answer-v2 field shapes and include all required arrays.

Return exactly one JSON object with answer-v2 fields: `schemaVersion`, `summary`, `impacts`, `facts`, `applicationContexts`, `sourceEvidence`, and `warnings`. Do not add fields. Do not turn participation or source passages into graph relationships.
