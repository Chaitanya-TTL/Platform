# Windchill–Codebeamer Dual-Retrieval Question Set

## Run conditions

- Investigation: `steering` (`lattice-3285c5d7-5827-400e-9fbe-5a945c1d33bd`), persisted snapshot revision 3.
- Submit every prompt in a fresh Copilot conversation without changing or refreshing the investigation snapshot during the run.
- E1–E7 must say both “Windchill” and “Codebeamer.” A1–A8 must say neither application name; infer the source requests from part/requirement attributes.
- Do not add a timeout. Stop an individual still-running Copilot request at 20 seconds and mark it failed.
- Treat part number `0000003874` only as a Windchill selector. Codebeamer candidates are in investigation-wide assumed field-wiring scope; they are not URI-verified Part-to-Requirement assignments.
- Preserve every supplied candidate, conflicting fact, exact value, and provenance. Do not equate identifiers across systems. Cite each reported fact. An unavailable requested value may be called out as missing; do not invent it or suppress sourced evidence.

## Scoring rubric

A question is satisfactory only if:

1. Both expected source applications appear in the retrieval plan and the trace records their results separately, even when one result count is zero.
2. The response includes all supplied candidates and all available requested attributes with exact values and citations.
3. Missing facts are identified honestly; conflicting values and provenance remain distinct.
4. The response distinguishes assumed investigation-wide scope from a URI-verified relationship and does not claim an individual Part-to-Requirement assignment without evidence.
5. The final answer renders in less than 20 seconds from submit. At 20 seconds, stop the request and grade it as failed.

## Explicit application-name questions (7)

| ID | Question | Required checks |
|---|---|---|
| E1 | For Windchill Part number `0000003874`, report the exact part number and revision alongside every supplied Codebeamer Requirement ID and title. Cite every value. Treat the number only as a Windchill selector; state that this does not prove an individual Part-to-Requirement assignment. | Both sources selected; all candidates; exact part number/revision and requirement IDs/titles; citations; scope caveat. |
| E2 | What lifecycle state and product view are recorded for the Windchill Part, and what status and priority are recorded for each supplied Codebeamer Requirement? Cite each available value and identify missing fields. | Per-source result counts; all requested fields; field-level gaps and citations. |
| E3 | Retrieve the Windchill Part's dimensions and weight alongside every supplied Codebeamer Requirement's description, category, and severity. Preserve exact values and cite each reported fact. | No omitted candidates or conflicting values; exact attributes and citations. |
| E4 | Compare the Windchill Part's version/latest values with each Codebeamer Requirement's version/stale values. Keep the systems' fields distinct and do not infer equivalence. | Both retrievals; field distinction; exact values, gaps, and citations. |
| E5 | What material and chemical-composition values are recorded for the Windchill Part, and what project and tracker values are recorded for each Codebeamer Requirement? Cite the source for every value. | All candidates; exact source attribution; missing data disclosed. |
| E6 | For Windchill Part number `0000003874`, give the Windchill identity and lifecycle state and every supplied Codebeamer Requirement's ID, title, and priority. Retain all candidates and distinguish assumed scope from a verified assignment. | Selector boundary; all candidates and requested values; citations; no unsupported assignment. |
| E7 | List the Windchill Part number, preferred product ID, and source role together with each Codebeamer Requirement's ID, title, and status. Explain that values from different systems do not by themselves prove a relationship. | Both sources; all requested attributes; provenance; relationship caveat. |

## Attribute-led questions (8)

| ID | Question | Required checks |
|---|---|---|
| A1 | For part number `0000003874`, give its revision and lifecycle state, then list every supplied requirement's ID, title, and status with citations. | No application-name hints; both sources selected from attributes; all candidates; exact values/citations. |
| A2 | What product view is recorded for the part, and what priorities and categories are recorded for the supplied requirements? Cite each value. | Both sources selected; all candidates; cite missing and available fields. |
| A3 | Show the part's dimensions and weight alongside every supplied requirement's description and severity. Preserve exact values and cite each reported fact. | Both sources selected; no candidate filtering; citation and completeness check. |
| A4 | Does the part have a latest-version flag and revision? Also report each supplied requirement's version and stale value, without treating those fields as equivalent. | Correctly distinguish field families; exact values and citations. |
| A5 | Which project and tracker contain the supplied requirements, and what material-composition value is recorded for the part? Cite each available value and identify gaps. | Both sources selected; all candidates; exact source attribution. |
| A6 | List the part's preferred product ID and source role, then the supplied requirements' titles and statuses. Do not infer which requirement belongs to the part. | Both sources selected; preserve all candidates; no unsupported assignment. |
| A7 | Compare the part's revision and lifecycle state with each requirement's status and priority. State whether the supplied evidence establishes a specific assignment. | Both sources selected; complete values and citations; scope boundary. |
| A8 | What part number and product view are recorded, and what source execution ID and stale status appear for each supplied requirement? Cite every reported value. | Both sources selected; all candidate records; exact values and citations. |

The [test ledger](./windchill-codebeamer-dual-retrieval-test-log.md) records the Copilot response, satisfaction verdict, browser duration, request/snapshot identifiers, and terminal trace result for each prompt.
