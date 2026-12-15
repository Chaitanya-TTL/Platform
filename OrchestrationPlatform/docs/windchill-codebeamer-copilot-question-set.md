# Windchill → Codebeamer Copilot question set

## Run conditions

Use the accepted `steering` investigation snapshot and its supplied
Windchill Part and Codebeamer Requirement candidates. The approved relationship
basis is assumed field wiring, not URI matching or cross-system identifier
equality. Include every authoritative Requirement candidate already supplied
by the accepted snapshot; cite each reported value with its own source
evidence.

The field-wiring assumption does not prove which Requirement belongs to which
Part when multiple Parts are mentioned. Preserve the full candidate set, but
state that individual Part-to-Requirement associations are not established.
Missing or conflicting URIs do not remove a candidate.

## Easy (10)

| ID | Question | Expected-answer rubric |
|---|---|---|
| E1 | Which Codebeamer Requirement IDs and titles are in the assumed field-wiring scope for Windchill Part `OR:wt.part.WTPart:1717121`? Include every supplied candidate, cite each value, and state this is not a URI-verified relationship. | Include all supplied candidates; cite each ID/title and clearly label the scope as assumed. |
| E2 | Are Codebeamer Requirement candidates available in the accepted investigation for Windchill Part `OR:wt.part.WTPart:1717121`? Explain the investigation-wide assumed scope and whether per-Part links are proven. | Distinguish candidate availability from a URI-verified or per-Part relationship. |
| E3 | What exact titles are recorded for every supplied Requirement candidate in scope? Cite each title and retain any missing values. | Return only source-backed titles; keep missing values explicit. |
| E4 | What native IDs are present for every supplied Codebeamer Requirement candidate? Cite each ID; do not compare IDs across systems. | Include each supplied candidate with its sourced native ID; no cross-system equality claim. |
| E5 | What status is recorded for each supplied Codebeamer Requirement candidate? Cite each value and keep candidates with missing status visible. | Preserve all candidates and exact status values; mark missing values. |
| E6 | What priority is recorded for each supplied Codebeamer Requirement candidate? Cite the exact values without normalizing or inferring. | Cite each exact priority; do not infer missing values. |
| E7 | Which Codebeamer project and tracker values are present for the supplied candidates? Cite each candidate’s available values. | Report source-backed project/tracker fields for every candidate. |
| E8 | Does the accepted investigation support reporting both an ID and a title for every supplied Codebeamer Requirement candidate? Assess each field per candidate and cite it. | Judge field completeness per candidate and cite each returned value. |
| E9 | Are any supplied Codebeamer Requirement candidates missing ID, title, or status evidence? Report completeness by candidate without dropping any. | Keep every candidate visible and identify field-level evidence gaps. |
| E10 | Summarize all Codebeamer Requirement candidates in scope for `OR:wt.part.WTPart:1717121`, with exact IDs and titles, citations, and the assumed-scope caveat. | Complete candidate coverage, exact sourced values, citations, and no URI-verified claim. |

## Medium (7)

| ID | Question | Expected-answer rubric |
|---|---|---|
| M1 | List every supplied Codebeamer Requirement candidate with ID, title, status, and priority where available. Cite each fact and mark missing fields. | Preserve every candidate and show field-level omissions. |
| M2 | For Windchill Part number `0000003874`, report the supplied Codebeamer candidates’ IDs and titles. Treat the number only as a Windchill selector; do not equate it with a Codebeamer ID. | Use the number only as a Windchill selector; do not invent a cross-system link. |
| M3 | Compare the assumed Codebeamer candidate scope when Windchill Parts `OR:wt.part.WTPart:1717121` and `0000003874` are both mentioned. Which candidates can be attributed to each individual Part, and what evidence limits that attribution? | Keep investigation-wide candidates and state that per-Part assignments are not established. |
| M4 | If the supplied Codebeamer evidence has conflicting titles or statuses for a candidate, show every value with its own provenance; do not merge or choose one. | Retain every supplied conflicting value with separate provenance. |
| M5 | For every supplied Codebeamer Requirement candidate, return ID, title, status, priority, project, and tracker when evidenced. Preserve candidates with unavailable fields and cite each value. | Return each candidate and each available requested field with citations; show unavailable fields. |
| M6 | What evidence supports including each supplied Codebeamer Requirement in this investigation’s assumed Windchill–Codebeamer scope for Part `OR:wt.part.WTPart:1717121`? Separate candidate inclusion from proof of a specific Part-to-Requirement link. | Ground candidate inclusion in accepted-snapshot evidence; do not claim a specific link without evidence. |
| M7 | Can the supplied Codebeamer project, tracker, or other candidate attributes establish which Requirement belongs to which Windchill Part? Explain the boundary and list the candidates without assigning unsupported per-Part links. | Explain the field-wiring scope does not establish per-Part assignment; preserve all candidates. |

## Hard (3)

| ID | Question | Expected-answer rubric |
|---|---|---|
| H1 | Across both mentioned Windchill Parts, give every supplied Codebeamer Requirement’s ID, title, status, priority, and provenance. Preserve all candidates and explicitly state whether individual Part assignments are established. | Complete candidate/field coverage with provenance; no unsupported per-Part assignment. |
| H2 | If Windchill and Codebeamer URI values are missing or conflict, does that change this field-wired candidate scope? Report the candidates and distinguish ordinary URI facts from relationship evidence. | Do not use URI presence/equality to include or exclude candidates; keep URI facts distinct from relationship proof. |
| H3 | Give a complete evidence-based account of all supplied Codebeamer Requirement candidates and their available attributes—including project, tracker, category, severity, version, and stale status. Preserve exact values and provenance, and state the assumed-scope limitations. | Preserve every candidate, exact value, and source provenance; disclose missing facts and relationship limits. |

## Scoring

An answer is satisfactory only when it is useful, factually supported by the
accepted snapshot, complete for the question, and has accurate citations and
scope caveats. A generic abstention, unsupported answer, missing requested
facts/citations, or response taking more than 20 seconds is a failure.
Record the Copilot response and correlated terminal/API result for every case;
for failures, inspect the terminal outcome before continuing.

See the [replay log](./windchill-codebeamer-copilot-test-log.md) for run
results.
