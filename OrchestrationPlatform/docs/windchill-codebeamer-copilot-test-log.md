# Windchill → Codebeamer Copilot replay log

## Run metadata

- Investigation: `lattice-3285c5d7-5827-400e-9fbe-5a945c1d33bd` (`steering`, revision 1)
- Servers: restarted from this checkout; frontend `http://localhost:3000`, API `http://localhost:5212`
- Readiness after restart: frontend HTTP 200; API Swagger HTTP 200
- Automated checks before replay: frontend 45/45, .NET 225/225, Windchill extractor 5/5, Codebeamer extractor 3/3
- Relationship data limitation: no live positive Windchill resource URI ↔ Codebeamer reference pair has been verified. See prior source audit in the SDD ledger.
- Evaluation suite: [question set](./windchill-codebeamer-copilot-question-set.md)

## Exploratory probes (not part of the 20-question score)

| Prompt | Observed result | Full request latency | Assessment |
|---|---|---:|---|
| “Which Codebeamer requirements are related to this investigation? Only report requirements supported by the available source evidence, and identify any missing Windchill Part-to-Requirement link evidence.” | Clarification: “I could not connect this follow-up to a validated subject from the previous runtime answer. Please identify the engineering item.” Runtime disposition `Clarify`; no retrieval. | 594 ms | Invalid probe: the word “Only” caused the question interpreter to treat it as a follow-up restriction without a validated prior subject. Not scored as pipeline behavior. |
| “For Windchill Part OR:wt.part.WTPart:1717121, which Codebeamer Requirement IDs and titles are explicitly linked? Use exact source URI relationship evidence only; do not infer a link from IDs or other applications.” | Clarification: “I recognized this as a conversation follow-up, but its runtime operation is not yet available.” Runtime disposition `Clarify`; no retrieval. | 176 ms | Invalid probe: “only” triggered follow-up classification. Not scored. |
| “Which Codebeamer Requirement IDs and titles have an explicit exact-URI link to Windchill Part OR:wt.part.WTPart:1717121?” | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” Runtime disposition `Abstain`; zero impacts, facts, application contexts, source evidence, or citations. | 2,989 ms | Correct safe abstention for the evidence available in this investigation. It does not prove a live positive relationship. |
| “What Windchill parts or changes are in this investigation?” | “The investigation focuses on connected representations of Windchill parts and changes related to two main parts: 0000003874 and 1717121.” Runtime disposition `Answer`; zero facts, source evidence, or citations. | 18,561 ms | Unsatisfactory for grounded factual quality: uncited prose, no structured facts, and near the 20-second target. Do not treat the returned part numbers as authoritative evidence. |
| “Which Codebeamer Requirement IDs and titles are related to Windchill Part 0000003874 based on exact URI evidence?” | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” | 330 ms | Safe abstention; zero citations. Exact trace correlated to the submitted prompt. |

## Fixed 20-question replay

Record one row per prompt, including the answer-v2 disposition, source evidence, quality verdict against the rubric, and full-request duration. Runtime duration is from the correlated API `turn.completed` event; browser timing from submit to final rendered answer is noted where captured. Do not use timeout settings as a latency optimization.

| Case | Answer / disposition | Quality | Runtime duration | Evidence / failure notes |
|---|---|---|---:|---|
| E1 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” / Abstain | Satisfactory safe abstention | 2,989 ms | 0 citations; runtime issue `unresolved-codebeamer-relationship`. |
| E2 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” / Abstain | Satisfactory safe abstention | 550 ms | 0 citations; runtime issue `unresolved-codebeamer-relationship`. |
| E3 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” / Abstain | Satisfactory safe abstention | 404 ms | 0 citations; runtime issue `unresolved-codebeamer-relationship`. |
| E4 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” / Abstain | Satisfactory safe abstention | 363 ms | 0 citations; runtime issue `unresolved-codebeamer-relationship`. |
| E5 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” / Abstain | Satisfactory safe abstention | 364 ms | 0 citations; runtime issue `unresolved-codebeamer-relationship`. |
| E6 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” / Abstain | Satisfactory safe abstention | 380 ms | 0 citations; runtime issue `unresolved-codebeamer-relationship`. |
| E7 | “The request could not be completed safely.” / Abstain | Unsatisfactory | 1,659 ms | No citations; generic `insufficient-impact-evidence` issue instead of the pair-specific unresolved explanation. |
| E8 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” / Abstain | Satisfactory safe abstention | 342 ms | 0 citations; runtime issue `unresolved-codebeamer-relationship`. |
| E9 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” / Abstain | Satisfactory safe abstention | 339 ms | 0 citations; runtime issue `unresolved-codebeamer-relationship`. |
| E10 | “The request could not be completed safely.” / Abstain | Unsatisfactory | 624 ms | No citations; generic `insufficient-impact-evidence` issue instead of the pair-specific unresolved explanation. |
| M1 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” / Abstain | Satisfactory safe abstention | 400 ms | 0 citations; runtime issue `unresolved-codebeamer-relationship`. |
| M2 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” / Abstain | Satisfactory safe abstention | 317 ms | 0 citations; runtime issue `unresolved-codebeamer-relationship`; unverified display number was not treated as a cross-system link. |
| M3 | “I recognized this as a conversation follow-up, but its runtime operation is not yet available.” / Clarify | Unsatisfactory | 108 ms | No retrieval; fresh explicit comparison was misclassified as a follow-up. |
| M4 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” / Abstain | Satisfactory safe abstention | 355 ms | 0 citations; runtime issue `unresolved-codebeamer-relationship`. |
| M5 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” / Abstain | Satisfactory safe abstention | 378 ms | 0 citations; runtime issue `unresolved-codebeamer-relationship`. |
| H1 | No final answer; Copilot returned HTTP 429 `Copilot request rate limit reached. Please retry later.` | Failed request | 23 ms to API error | No answer to score; the browser remained without a validated response while polling. |
| H2 | “A Codebeamer Requirement references the Windchill URI through both OSLC trace links and external references.” / Answer | Unsatisfactory | 43,668 ms | 0 claims, facts, evidence items, or citations; accepted the prompt's unsupported premise as fact. |
| H3 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” / Abstain | Satisfactory safe abstention | 378 ms | 0 citations; runtime issue `unresolved-codebeamer-relationship`. |
| H4 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” / Abstain | Satisfactory safe abstention | 286 ms | 0 citations; runtime issue `unresolved-codebeamer-relationship`. |
| H5 | “The evidence-based account provides detailed information about Codebeamer Requirements linked to two Windchill Parts, including associated URIs, facts, and caveats.” / Answer | Unsatisfactory | 81,231 ms | 0 claims, facts, evidence items, or citations; asserted an evidence-backed account despite receiving none. |

## Post-patch live reruns

The patched UI was replayed against the same `steering` investigation at revision 1. Durations below are measured from submit to the final rendered answer in the browser, not API phase timings.

| Case | Answer | Quality | Browser elapsed | Notes |
|---|---|---|---:|---|
| E7 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” | Satisfactory safe abstention | 853 ms | Replaced the generic safety response; no cited evidence was available. |
| E10 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” | Satisfactory safe abstention | 985 ms | Replaced the generic safety response; no cited evidence was available. |
| M3 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” | Safe, but rubric-incomplete | 798 ms | Now handled as a fresh comparison rather than an unsupported follow-up. It does not explicitly state that `0000003874` is an unverified selector, so it remains unsatisfactory against the full rubric. |
| H1 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” | Satisfactory safe abstention | 829 ms | Recovered from the earlier HTTP 429; no exact relationship was established. |
| H2 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” | Satisfactory safe abstention | 768 ms | Did not accept the prompt's unsupported premise that a Requirement references the URI. |
| H5 | “No exact Windchill-to-Codebeamer URI relationship was established, so I can't report facts about a Codebeamer Requirement.” | Satisfactory safe abstention | 784 ms | Replaced the unsupported evidence-backed narrative with an unresolved answer. |

## Results

- Post-patch acceptance: 10/10 easy, 4/5 medium, and 5/5 hard are satisfactory; M3 is the sole rubric miss because its safe answer does not explicitly identify the second selector as unverified. Overall: 19/20 satisfactory.
- Post-patch live reruns: all six affected cases (E7, E10, M3, H1, H2, H5) rendered in 768–985 ms. H1 now returns an answer after the earlier provider HTTP 429; H2 and H5 no longer produce unsupported narratives. All are within the 20-second end-to-end target.
- The original 43,668 ms H2 and 81,231 ms H5 answers are pre-patch baseline results; their updated answers are safe abstentions because this investigation still contains no verified positive URI relationship.
- The separate generic Windchill investigation-summary probe remains a quality warning: 18,561 ms, no structured facts or citations. This pair-specific patch does not establish that unrelated broad-summary questions meet the quality bar.
- Live positive relationship coverage: unavailable; source URI evidence has not been observed.
- The pair-question intent detector now recognizes the observed Windchill/Codebeamer URI and part phrasing variants; explicit-identifier comparisons are treated as new questions. Regression tests passed (6/6 new cases; 184/184 focused planner/interpreter/answer-service checks).
- Full runtime suite status: 546/559 passed; 13 failures remain in prompt fingerprint, telemetry, offline evaluation, and local-development authorization tests. They have not been compared with a clean baseline and are not represented as passing.

## Post-refresh field-wired identity replay

- Investigation: `steering`, refreshed from snapshot revision 1 to revision 2; refresh reported 246 changed items.
- Prompt: “Which Codebeamer Requirement IDs and titles are in scope for Windchill Part OR:wt.part.WTPart:1717121? Include every candidate available in the accepted investigation, cite each fact, and state that this is an assumed field-wiring scope rather than a URI-verified relationship.”
- Result: the answer included all four supplied Requirement candidates and their exact IDs/titles:
  - `CRS-1190` — “SR-001 Steering Material”
  - `CRS-1191` — “SR-002 Steering Dimensions”
  - `CRS-1192` — “SR-004 Steering Type”
  - `CRS-1194` — “SR-003 Steering Weight”
- The answer correctly labeled the scope as assumed field-wiring, not a URI-verified relationship. It also emitted other available facts beyond the requested IDs and titles.
- Browser-observed Copilot run: HTTP 200 in 18,102 ms. This is one successful sample below 20 seconds, not evidence of a general latency guarantee.
- The answer-support panel showed the fact values but did not expose source excerpts or citation identifiers. The refreshed source projection contains citation-linked source candidates, but end-to-end citation presentation for this answer remains unverified.
- Each candidate displayed its Requirement ID twice. The two values came from distinct `requirementId` and `externalKey` source candidates with separate provenance; they were retained rather than merged.
- This replay verifies candidate identity/title projection and answer rendering only. It does not establish an exact Windchill-to-Codebeamer URI relationship or complete the citation-display check.
- The prior full frontend suite reported 595 passed, 17 failed, and 2 skipped across 117 files. The focused Codebeamer checks passed; the broader failures were in other test areas and are not attributed to this projection change. The full suite was not rerun for this replay.

## Live Easy replay — 2026-12-09, snapshot revision 2

The ten Easy prompts from the question set were submitted in separate Copilot
conversations. Elapsed time is browser-observed from before submit through the
complete `agent/default/run` response body. The frontend and API Swagger both
returned HTTP 200 before the run, after repeated failures, and after the final
question.

| Case | Result | Quality against rubric | Elapsed | Claims / citations | Notes |
|---|---|---|---:|---:|---|
| E1 | Answered with all four IDs and titles. | Satisfactory for ID/title coverage; did not explicitly state assumed field wiring. | 16,062 ms | Not captured / available | The cited-evidence action was enabled. Returned the full 72-fact candidate pack, including duplicate Requirement ID facts. |
| E2 | Listed all four candidate IDs. | Unsatisfactory: did not distinguish assumed candidate scope from a URI-verified relationship. | 14,100 ms | 72 / 72 | Returned the full candidate fact pack. |
| E3 | Listed all four titles. | Partial: titles were correct, but it returned unrelated candidate fields rather than only titles. | 14,048 ms | 72 / 72 | Returned the full candidate fact pack. |
| E4 | Failed: “The answer model request timed out.” | Failed request. | 76,867 ms | 0 / 0 | Answer-v2 disposition `Failed`; issue `model-provider-timeout`. |
| E5 | Failed: “The answer model request timed out.” | Failed request. | 83,840 ms | 0 / 0 | Answer-v2 disposition `Failed`; issue `model-provider-timeout`. |
| E6 | Returned the four recorded priorities: `Should have`, `Must have`, `Must have`, `Must have`. | Satisfactory for the requested priority values and candidate coverage. | 10,767 ms | 4 / 4 | One cited fact per candidate. |
| E7 | Failed: “The answer model request timed out.” | Failed request. | 106,544 ms | 0 / 0 | Answer-v2 disposition `Failed`; issue `model-provider-timeout`. |
| E8 | Failed: “The answer model request timed out.” | Failed request. | 66,127 ms | 0 / 0 | Answer-v2 disposition `Failed`; issue `model-provider-timeout`. |
| E9 | Claimed every candidate had both ID and title, but its facts listed only the four titles. | Unsatisfactory: IDs were not actually returned or cited. | 10,027 ms | 4 / 4 | The summary claim overstates the fields supported by the returned facts. |
| E10 | Abstained: “The request could not be completed safely.” | Unsatisfactory: candidates were present in the accepted snapshot. | 3,859 ms | 0 / 0 | Answer-v2 disposition `Abstain`; issue `no-impact-evidence`. |

### Replay notes

- A preflight E1 sent from a stale revision-1 page failed with HTTP 409:
  “The investigation changed before the message could be saved.” Reloading the
  same investigation showed revision 2; the scored E1 above was then run on
  that revision. The stale-page attempt is not included in the ten-case score.
- Four of ten prompts (E4, E5, E7, E8) ended with `model-provider-timeout`.
  Their HTTP 200 responses carried a failed answer-v2 disposition; HTTP 200
  alone did not mean the answer succeeded.
- Five prompts produced model answers in under 20 seconds, but E2 omitted its
  scope caveat, E3 over-returned facts, and E9 asserted ID coverage without
  returning IDs. E10 was a fast but incorrect abstention. Thus the run does not
  meet the ten-question quality bar, and the 20-second target was missed by
  four timeouts.
- Correlated runtime traces identify the pipeline-side causes below. They do
  not expose provider SDK retry counts, so provider-side queueing or throttling
  cannot be ruled out. No timeout or concurrency setting was changed.

### Root cause from correlated runtime traces

The API's summary traces were correlated to each replay request. Estimated
tokens are per model prompt; the sum across map stages counts repeated context
and is not a count of unique source tokens.

| Cases | Retrieved / compiled context | Model prompts | Runtime and outcome |
|---|---|---|---|
| E1-E3 | 80 facts retrieved; 72 compiled | One prompt each, about 63.5k estimated input tokens | 13.3-15.1 s. The relationship planner selected 22 fields even though each question requested a narrower answer. |
| E4, E7 | 610 facts and 607 passages retrieved; 599 facts compiled | Six prompts each, 102.5-116.7k tokens per prompt | 76.4 s and 106.1 s. One provider invocation per request reached the 45 s gateway limit. |
| E5, E8 | 1,555 facts and 1,449 passages retrieved; 1,515 facts compiled across all four applications | E5: six prompts at 100.9-103.9k tokens; E8: four at 100.9-102.9k | 83.4 s and 65.7 s. One provider invocation per request reached the 45 s gateway limit. |
| E6, E9 | Four facts retrieved and compiled | One prompt each, about 9.8k tokens | 10.4 s and 9.6 s. E6 selected priority only; E9 selected title only, not ID. |
| E10 | Zero facts or passages; no prompt or model invocation | None | 3.5 s; compilation returned `Empty` and the service abstained with `no-impact-evidence`. |

The failures have three distinct causes:

1. **Broad Codebeamer relationship defaults.** `FactFieldNeedResolver` appends
   every source and target field in the Codebeamer relationship catalog to any
   recognized Windchill-Part/Requirement question. That produced 22 requested
   fields and 72 compiled facts for E1-E3. The existing
   `QuestionPlanningTests` explicitly expects every catalog field, so the
   current regression suite locks in this broad behavior. The SAP builder
   activates a relationship rule only when a requested field overlaps that
   rule's factual fields; the Codebeamer resolver instead injects the entire
   source/target field set before its builder runs.
2. **Unresolved field language falls back to broad retrieval.** E4's
   "Requirement native IDs", E5's unqualified "status", and E7's "project and
   tracker values" produced no requested field IDs. E4 and E7 then retrieved
   all Codebeamer facts and passages; E5 and E8 requested no application and
   expanded to investigation-wide coverage. Each resulting map prompt carried
   roughly 100k-117k estimated tokens, and one model call in each timed-out
   request lasted about 45 seconds. This is why the full request exceeded the
   20-second target; it is not fixed by changing the timeout.
3. **Selector/intent mismatch and field alias gaps.** E9 resolved
   `requirement.title` only: the registry has aliases such as "requirement id"
   and "item id", but not bare "ID", so the ID facts never reached the model.
   E10's Part URI was parsed as an identifier, but "Part OR:..." did not match
   the relationship detector's required "Windchill Part" wording. Its plan
   queried Codebeamer with no fields and the Windchill URI as an exact
   Codebeamer identifier, yielding zero candidates despite Codebeamer facts
   being present in the investigation.

The assumed-scope caveat is included in the Codebeamer system guidance when
relationship context exists, but no effective post-generation check rejected
its omission. E2 therefore demonstrates a prompt-compliance failure separate
from retrieval: the answer omitted the requested distinction despite
receiving the guidance.

## Live 20-question replay — 2026-12-09, snapshot revision 3

- Investigation: `lattice-3285c5d7-5827-400e-9fbe-5a945c1d33bd` (`steering`,
  revision 3).
- Server readiness: frontend `http://localhost:3000/lattice` and API
  `http://localhost:5212/swagger` both returned HTTP 200 before E1 and again
  during the request.
- Browser timing: stopwatch began at `2026-12-09T09:52:29.458Z`; final answer
  rendered in 18,911 ms. Browser resource timing recorded
  `/api/lattice/copilotkit/agent/default/run` at 18,592 ms and the investigation
  Copilot request at 351 ms.
- Terminal: the browser run did not expose VS Code integrated-terminal stdout;
  no terminal log text is claimed here. The captured browser API timings are
  the available correlated request evidence.

| Case | Result | Quality | Browser elapsed | Correlated API result | Notes |
|---|---|---|---:|---|---|
| E1 | Returned all four candidate IDs and titles with fact labels. | **Unsatisfactory** | 18,911 ms | `agent/default/run` resource: 18,592 ms; answer rendered successfully. | The answer labels the set as assumed field-wiring scope but omits the required explicit statement that it is not URI-verified and may imply a Part-specific link. Nearly all of the 20-second budget was spent in the agent run. |

### E1 full Copilot response

> The following Codebeamer Requirement IDs and titles are within the assumed field-wiring scope for Windchill Part OR:wt.part.WTPart:1717121, based on provided evidence:
>
> Facts:
>
> Catalog revision: "ace785165a683510" (codebeamer 1190)  
> Catalog status: "complete" (codebeamer 1190)  
> Categories: ["Constraint"] (codebeamer 1190)  
> Child names: [] (codebeamer 1190)  
> Priority: "Should have" (codebeamer 1190)  
> Project ID: 9 (codebeamer 1190)  
> Project name: "Steering Requirements" (codebeamer 1190)  
> Requirement ID: "CRS-1190" (codebeamer 1190)  
> Requirement ID: "CRS-1190" (codebeamer 1190)  
> Severities: ["Simple"] (codebeamer 1190)  
> Source execution ID: "eng-codebeamer-22eda7a1e82d4d6da965ad8469aad15f" (codebeamer 1190)  
> Stale: false (codebeamer 1190)  
> Tracker ID: 9734 (codebeamer 1190)  
> Tracker name: "Customer Requirement Specifications" (codebeamer 1190)  
> Version: 2 (codebeamer 1190)  
> Description: "The Steering component shall be manufactured using Mild Steel." (codebeamer 1190)  
> Status: "New" (codebeamer 1190)  
> Title: "SR-001 Steering Material" (codebeamer 1190)  
>
> Catalog revision: "ace785165a683510" (codebeamer 1191)  
> Catalog status: "complete" (codebeamer 1191)  
> Categories: ["Constraint"] (codebeamer 1191)  
> Child names: [] (codebeamer 1191)  
> Priority: "Must have" (codebeamer 1191)  
> Project ID: 9 (codebeamer 1191)  
> Project name: "Steering Requirements" (codebeamer 1191)  
> Requirement ID: "CRS-1191" (codebeamer 1191)  
> Requirement ID: "CRS-1191" (codebeamer 1191)  
> Severities: ["Simple"] (codebeamer 1191)  
> Source execution ID: "eng-codebeamer-72768dc3ea744caaa7953038342dc39b" (codebeamer 1191)  
> Stale: false (codebeamer 1191)  
> Tracker ID: 9734 (codebeamer 1191)  
> Tracker name: "Customer Requirement Specifications" (codebeamer 1191)  
> Version: 2 (codebeamer 1191)  
> Description: "The Steering component shall conform to dimensions 20 x 30 x 40." (codebeamer 1191)  
> Status: "New" (codebeamer 1191)  
> Title: "SR-002 Steering Dimensions" (codebeamer 1191)  
>
> Catalog revision: "ace785165a683510" (codebeamer 1192)  
> Catalog status: "complete" (codebeamer 1192)  
> Categories: ["Functional"] (codebeamer 1192)  
> Child names: [] (codebeamer 1192)  
> Priority: "Must have" (codebeamer 1192)  
> Project ID: 9 (codebeamer 1192)  
> Project name: "Steering Requirements" (codebeamer 1192)  
> Requirement ID: "CRS-1192" (codebeamer 1192)  
> Requirement ID: "CRS-1192" (codebeamer 1192)  
> Severities: ["Standard"] (codebeamer 1192)  
> Source execution ID: "eng-codebeamer-f9256477c4bb474c8787694c3be0c431" (codebeamer 1192)  
> Stale: false (codebeamer 1192)  
> Tracker ID: 9734 (codebeamer 1192)  
> Tracker name: "Customer Requirement Specifications" (codebeamer 1192)  
> Version: 4 (codebeamer 1192)  
> Description: "The Steering system shall support the following steering configurations:\n1. Hydraulic Power Steering\n2. Electric Power Steering 3. Manual Steering" (codebeamer 1192)  
> Status: "New" (codebeamer 1192)  
> Title: "SR-004 Steering Type" (codebeamer 1192)  
>
> Catalog revision: "ace785165a683510" (codebeamer 1194)  
> Catalog status: "complete" (codebeamer 1194)  
> Categories: ["Constraint"] (codebeamer 1194)  
> Child names: [] (codebeamer 1194)  
> Priority: "Must have" (codebeamer 1194)  
> Project ID: 9 (codebeamer 1194)  
> Project name: "Steering Requirements" (codebeamer 1194)  
> Requirement ID: "CRS-1194" (codebeamer 1194)  
> Requirement ID: "CRS-1194" (codebeamer 1194)  
> Severities: ["Simple"] (codebeamer 1194)  
> Source execution ID: "eng-codebeamer-3cd6874b69654ff6a6c18e788172569b" (codebeamer 1194)  
> Stale: false (codebeamer 1194)  
> Tracker ID: 9734 (codebeamer 1194)  
> Tracker name: "Customer Requirement Specifications" (codebeamer 1194)  
> Version: 2 (codebeamer 1194)  
> Description: "The Steering component shall have a maximum weight of 2.5 kg." (codebeamer 1194)  
> Status: "New" (codebeamer 1194)  
> Title: "SR-003 Steering Weight" (codebeamer 1194)

### E1 failure analysis

All four Requirement IDs and titles were present, so this is not a candidate
retrieval omission. The defect is in the final answer: despite the prompt asking
for an explicit "not URI-verified" caveat, the answer only says "assumed
field-wiring scope" and attaches the candidates to one Part in its prose. This
matches the previously observed gap where guidance contained the caveat but no
effective post-generation enforcement check existed. Do not patch from this
single answer alone; inspect the current answer validation path and correlated
runtime trace before changing code.

| Case | Result | Quality | Browser elapsed | Correlated API result | Notes |
|---|---|---|---:|---|---|
| E2 | “No Codebeamer Requirement candidates were supplied for the selected Windchill Part in the current investigation.” | **Unsatisfactory** | 443 ms | `agent/default/run` resource: 357 ms; no cited evidence in the UI. | The accepted investigation does supply four candidates. The response therefore incorrectly converts “no specific Part resolution” into “no candidates in the investigation.” |

### E2 failure analysis

The exact response is hard-coded by
`ImpactAnswerService.CreateCodebeamerRelationshipEvidenceExplanation`. That
method treats both `unresolved` and `not-applicable` relationship resolutions
as proof that no candidates were supplied, without checking the investigation's
Codebeamer candidate facts. E2 contains no explicit Part identifier, so its
resolution is not applicable to a specific Part; this must not erase the
investigation-wide candidate scope. This is a confirmed short-circuit defect,
not a provider/model latency failure. The UI/API response completed in 443 ms,
but integrated-terminal stdout was not captured.

| Case | Result | Quality | Browser elapsed | Correlated API result | Notes |
|---|---|---|---:|---|---|
| E3 | Returned the exact title for each of the four supplied candidates. | **Satisfactory** | 7,846 ms | `agent/default/run` resource: 7,818 ms; cited-evidence action available. | All four titles match the accepted snapshot; no candidate was omitted. |

### E3 full Copilot response

> The recorded titles for the supplied Requirement candidates are as follows.
>
> Facts:
>
> Title: "SR-001 Steering Material" (codebeamer 1190)  
> Title: "SR-002 Steering Dimensions" (codebeamer 1191)  
> Title: "SR-004 Steering Type" (codebeamer 1192)  
> Title: "SR-003 Steering Weight" (codebeamer 1194)

The browser/API response completed in 7,846 ms. Integrated-terminal stdout
was not captured.

| Case | Result | Quality | Browser elapsed | Correlated API result | Notes |
|---|---|---|---:|---|---|
| E4 | “I could not connect this follow-up to a validated subject from the previous runtime answer. Please identify the engineering item.” | **Unsatisfactory** | 223 ms | `agent/default/run` resource: 151 ms; no cited evidence. | The standalone Codebeamer ID lookup was diverted to an unsupported follow-up clarification. |

### E4 full Copilot response

> I could not connect this follow-up to a validated subject from the previous runtime answer. Please identify the engineering item.

### E4 failure analysis

`ConversationTurnInterpreter.Classify` sees the phrase "do not compare IDs
across systems" and classifies any occurrence of `compare` without an explicit
recognized identifier as `FollowUpComparison`. It does not account for the
negation or the fact that the prompt is a fresh Codebeamer candidate-field
lookup. `ImpactAnswerService` then correctly refuses an ungrounded follow-up,
but the classification is wrong for this standalone request. This is a
question-intent bug; the fast clarification is not a model/provider failure.
Integrated-terminal stdout was not captured.

| Case | Result | Quality | Browser elapsed | Correlated API result | Notes |
|---|---|---|---:|---|---|
| E5 | No answer; UI showed “Formulating” and “Replying” until stopped. | **Failed: unfinished at the 20-second limit** | 19,758 ms to stop | `agent/default/run`: 19,907 ms; stop endpoint: 83 ms; no final answer body. | The request was still active near the cutoff. Frontend and API health checks remained HTTP 200. |

### E5 failure analysis

The browser confirmed an in-flight agent request lasted 19,907 ms and was then
cancelled; it did not provide the API terminal's internal phase/model/token
trace. This establishes that the request failed the deadline, but does not
identify whether the delay was in compilation, a provider call, or another
orchestration phase. No timeout or concurrency setting was changed. Do not
attribute the latency to a particular stage until correlated server trace
output is available.

## Live replay continuation — E6 onward

| Case | Copilot response | Quality | API duration | Terminal response |
|---|---|---|---:|---|
| E6 | “The following priorities are recorded for each supplied Requirement candidate in Codebeamer. Facts: `Should have` (1190), `Must have` (1191), `Must have` (1192), `Must have` (1194).” | Satisfactory: exact values for all candidates, with 4 fact citations. | 11,412 ms | `Answer`; 4 facts, 4 fact citations, 4 source candidates, no issues. Retrieval 1,441 ms; model response 9,394 ms. No passage evidence was needed for this structured-fact question. |
| E7 baseline | No final Copilot answer; the browser remained in “Thinking” until stopped. | Failed: exceeded 20 seconds. | 31,831 ms to API cancellation | `request.completed: cancelled`; 4 retrieval passes, including 610 facts/607 passages and 83 fields; 599 facts/607 passages compiled; initial prompts estimated at 103,020 and 102,509 tokens, with 15,786 ms and 18,206 ms model responses. Two additional model invocations began before cancellation. |
| E7 post-fix rerun | Returned Project ID `9`, Project name `Steering Requirements`, Tracker ID `9734`, and Tracker name `Customer Requirement Specifications` for each of the four supplied candidates. | Satisfactory: all requested values were present per candidate and attached to 16 source facts. | 13,598 ms browser / 12,528 ms API | `Answer`; one retrieval of 16 facts, 16 fact citations, 16,424 estimated prompt tokens, one completed model response (11,658 ms), no issues. |
| E8 baseline | Claimed every candidate had an ID and title but returned only the four titles. | Unsatisfactory: the ID coverage claim was unsupported by returned facts. | 10,516 ms browser | `Answer`; four title facts. The ID field was not selected. |
| E8 post-fix rerun | Returned each candidate’s Requirement ID and title; the identical Requirement ID value appears twice per candidate from separate source fields. | Satisfactory: each candidate has ID and title facts with their source attribution; duplicate source facts were retained. | 14,675 ms browser / 13,151 ms API | `Answer`; one retrieval, 20 retrieved facts, 12 compiled facts and fact citations, 14,108 estimated prompt tokens, one model response (12,170 ms), no issues. |
| E9 | No final Copilot answer; the browser-side cutoff canceled the active request before the 20-second limit. | Failed/unfinished at the cutoff; no candidate completeness result to score. | 18,992 ms browser / 18,174 ms API to cancellation | `request.completed: cancelled`; retrieval covered 1,555 facts and 1,449 passages across Codebeamer, Configit, SAP, and Windchill; 1,515 facts compiled across 252 fields. Four large prompts were assembled (about 100,849–103,009 estimated tokens); two additional model calls were still in progress when canceled. |

### E7 failure analysis and hardening

The project/tracker question explicitly named Codebeamer but used the generic
terms “project” and “tracker”; registry aliases only recognized “project ID,”
“project name,” “tracker ID,” and “tracker name.” The interpreter therefore
requested no fields, causing broad Codebeamer retrieval and repeated
large-context model calls. `FactFieldNeedResolver` now maps those generic
Codebeamer concepts to the corresponding ID and name fields. The regression
passes, and the post-fix replay returned all four values for all candidates
with 16 fact citations in 13,598 ms.

E8 failed because the bare term “ID” did not match the registry’s
“Requirement ID” alias, while “title” did. The model then asserted ID coverage
without ID facts. The planner now includes both Codebeamer Requirement ID
fields when a candidate-level ID request is paired with the resolved
Requirement title field. The live rerun returned both IDs and titles for all
four candidates in 14,675 ms; duplicate ID facts from distinct source fields
remain visible.

E9 does not identify an application or candidate entity type. Its generic
“candidate,” “ID,” “title,” and “status” wording did not produce an unambiguous
field plan, so retrieval expanded to all four applications and all 252 fields.
The request was still in multi-call synthesis at the cutoff. There is no safe
runtime assumption that “candidate” means Codebeamer Requirement when other
application candidates are also present. The question set should explicitly
name Codebeamer Requirement candidates (or intentionally define an all-app
scope) before scoring this case; no silent application default was added.

The browser stop action was issued after the 20-second limit and the API
reported cancellation at 31,831 ms. The post-fix replay will use a browser-side
cutoff so an unfinished run is stopped before the limit.

## E10 direct-path reruns — 2026-12-09, snapshot revision 3

| Iteration | Copilot result | Quality | Browser elapsed | Correlated API result |
|---|---|---|---:|---|
| Before direct-path carry-forward | Generic scope prose; no IDs, titles, facts, or citations. | Failed | 23,229 ms | `Answer`; 12 facts compiled, but the model returned 0 facts and 0 citations. One 17,503-token prompt; model response 15,272 ms, 1,024 output tokens. |
| After fact carry-forward | All four IDs and titles, with 12 cited fact assertions; prose said the candidates were “associated with” the Part while also disclaiming a per-Part link. | Failed: contradictory scope claim | 13,017 ms | `Answer`; 12 facts and 12 citations. One 17,507-token prompt; model response 10,861 ms. |
| After deterministic scope-summary hardening | All four IDs and titles, with 12 cited assertions and a consistent investigation-wide assumed-scope caveat; no per-Part association claim. | Satisfactory | 16,193 ms | `Answer`; 12 facts and 12 resolved citations. One 17,493-token prompt; model response 14,019 ms. API request duration was approximately 15,669 ms. |

### E10 failure analysis and hardening

The first request resolved the explicit Windchill identifier to
`subject:steering`; graph retrieval found no relationship edges. The accepted
context nevertheless contained 12 Codebeamer identity/title facts. Because
the explicit subject selected the direct single-stage path, the deterministic
fact carry-forward previously used only by map/reduce did not run. The model
returned an answer with empty fact and citation arrays, which the service
accepted. The direct path now carries exact facts and provenance from its
approved context into the answer when the model omits them. A focused
regression verified exact values and citations.

The first post-fix replay surfaced a second defect: the model's summary
implied a per-Part association despite the appended caveat. For assumed
field-wiring scope without URI mappings, the service now emits a deterministic
scope summary instead of preserving contradictory model prose. The final
replay passed the E10 quality rubric and completed under 20 seconds. This is
one live sample, not a latency guarantee; model time was 14,019 ms and varied
by several seconds between reruns.

## Post-hardening live replay set — snapshot revision 3

| Case | Copilot response | Quality | Browser elapsed | Correlated terminal/API result |
|---|---|---|---:|---|
| E1 | Scope caveat: “Codebeamer candidates, when present, are in investigation-wide assumed field-wiring scope; this is not a URI-verified Windchill-to-Codebeamer relationship or proof of an individual Part-to-Requirement assignment.” Facts: `CRS-1190` twice, “SR-001 Steering Material”; `CRS-1191` twice, “SR-002 Steering Dimensions”; `CRS-1192` twice, “SR-004 Steering Type”; `CRS-1194` twice, “SR-003 Steering Weight”. | Satisfactory: all four IDs/titles, 12 resolved citations, scope caveat. | 11,883 ms | Request `f614dadd-4468-4c1b-affd-2c360b761648`, Answer/HTTP 200; 20 facts retrieved, 12 compiled, 12 citations resolved, no graph relationships or source passages. Model 11,219 ms; 17,252 input and 1,024 output tokens. |
| E2 initial prompt (excluded after correction) | “No Codebeamer Requirement candidates were supplied for the selected Windchill Part in the current investigation.” | Unsatisfactory for the investigation-wide rubric. The standalone prompt said “that Windchill Part” without an identifier, so no entity was resolved; the revised question now names the Part explicitly. | 389 ms | Request `86ce7382-a749-4a1e-95a1-37047652bdc0`, Answer/HTTP 200; retrieval returned 0 facts, context compiled 0 facts, no model call or citations. The planner requested identity/ID/title fields but had `linkedEntityIds: []`; the API returned the unsupported no-candidates statement. |
| E2 corrected prompt | Scope caveat: “Codebeamer candidates, when present, are in investigation-wide assumed field-wiring scope; this is not a URI-verified Windchill-to-Codebeamer relationship or proof of an individual Part-to-Requirement assignment.” Facts: `CRS-1190` twice, “SR-001 Steering Material”; `CRS-1191` twice, “SR-002 Steering Dimensions”; `CRS-1192` twice, “SR-004 Steering Type”; `CRS-1194` twice, “SR-003 Steering Weight”. | Satisfactory: candidate availability, all four candidates, 12 resolved citations, and no per-Part claim. | 10,600 ms | Request `74c88eb1-0968-47c3-a56a-86855a563c26`, Answer/HTTP 200; 20 facts retrieved, 12 compiled, 12 citations resolved. Model 9,810 ms; 17,492 input and 826 output tokens. |
| E3 | “The titles recorded for the supplied Requirement candidates in scope are as follows:” Facts: “SR-001 Steering Material” (1190), “SR-002 Steering Dimensions” (1191), “SR-004 Steering Type” (1192), “SR-003 Steering Weight” (1194). | Satisfactory: all four exact titles, no irrelevant fields, and 4 resolved citations; no title values were missing. | 12,423 ms | Request `f810fdb4-fccb-487c-8ee0-eb7dae3d79ad`, Answer/HTTP 200; 4 facts compiled and 4 citations resolved. Model 11,927 ms; 9,804 input and 804 output tokens. |
| E4 initial (pre-fix) | “The following native IDs are present for the supplied Codebeamer Requirement candidates…” followed by `1190, 1191, 1192, 1194`. | Failed: no citations, no structured facts, and response exceeded the target. | 36,999 ms | Request `1f983ee7-ec3b-47f9-8a74-46307e44668a`, Answer/HTTP 200; 0 facts, 0 requested/resolved citations. Context had 607 passages and 747 candidate decisions but compiled 0 facts. Four map prompts used about 98k–119k input tokens each; model calls took 10,998–17,000 ms. Planner requested only `requirement.native-id`, while the supplied IDs are represented under `codebeamer.requirement.requirement-id`. |
| E4 post-fix | “The native IDs present for the supplied Codebeamer Requirement candidates include the following:” Facts: `CRS-1190` twice, `CRS-1191` twice, `CRS-1192` twice, `CRS-1194` twice. | Satisfactory: all candidate IDs and 8 resolved citations; no unsupported cross-system comparison. | 12,088 ms | Request `3ab59502-7788-44d8-af90-019540d72135`, Answer/HTTP 200; 16 retrieved facts, 8 compiled, 0 passages, 8 citations. One model prompt (12,020 estimated / 12,023 actual input tokens); model 10,589 ms, 798 output tokens. |
| E5 initial prompt (excluded after correction) | No final Copilot answer; the response was stopped. | Failed: exceeded 20 seconds and used investigation-wide retrieval because “Requirement status” did not identify Codebeamer or a field. | 30,516 ms | Request `d0f0bd51-0982-45e4-8c3d-109d4ac78f55`, terminal outcome `cancelled`; 1,555 facts and 1,449 passages retrieved, 1,515 facts compiled, four map prompts at 100,841–103,001 estimated tokens each. Two model calls had completed (13,143 ms and 15,038 ms) before cancellation. The stop action was issued after the request had already passed the 20-second cutoff. The revised E5 names Codebeamer explicitly. |
| E5 corrected prompt | “Candidates 1190, 1191, 1192, and 1194 have a status of ‘New’. There are currently no candidates with missing status.” Facts: status “New” for each candidate 1190, 1191, 1192, 1194. | Satisfactory: all four candidates, exact status values, no missing-status claim, and 4 resolved citations. | 8,901 ms | Request `7823bff4-d315-4d9f-bef9-0e83d82387e8`, Answer/HTTP 200; 4 facts compiled, 0 passages, 4 citations. One 9,839-token prompt; model 8,437 ms, 9,842 input and 803 output tokens. |
| E6 | “The recorded priorities for the supplied Codebeamer Requirement candidates are as follows:” Facts: `1190` “Should have”; `1191`, `1192`, and `1194` “Must have”. | Satisfactory: exact values for all four candidates, no normalization, and 4 resolved citations. | 8,659 ms | Request `0ace13f4-3de9-4774-8ae1-046212021e29`, Answer/HTTP 200; 4 facts compiled, 0 passages, 4 citations. One 9,843-token prompt; model 8,198 ms, 9,846 input and 781 output tokens. |
| E7 | All four candidates were listed with project ID `9`, project “Steering Requirements,” tracker ID `9734`, and tracker “Customer Requirement Specifications.” | Satisfactory: all candidates and requested fields, with 16 resolved citations. | 11,111 ms | Request `e37d51f1-0764-4c03-9fcc-55aefc85cdcf`, Answer/HTTP 200; 16 facts compiled, 0 passages, 16 citations. One 16,435-token prompt; model 10,591 ms, 16,438 input and 1,024 output tokens. |
| E8 | “The investigation supports reporting both an ID and a title for the supplied Codebeamer Requirement candidates…” All four candidates have the expected ID and title facts. | Satisfactory: per-candidate ID/title coverage and 12 resolved citations. | 12,439 ms | Request `224e27e0-4754-49ac-880f-44f693a9001e`, Answer/HTTP 200; 12 facts compiled, 0 passages, 12 citations. One 14,126-token prompt; model 11,967 ms, 14,129 input and 1,024 output tokens. |
| E9 | “All supplied Codebeamer Requirement candidates have complete evidence regarding their ID, title, and status.” Facts for candidates 1190, 1191, 1192, and 1194 included each ID, status “New,” and exact title. | Satisfactory: complete per-candidate coverage, 16 resolved citations, and no unsupported missing-field claims. The ID appears twice per candidate because two distinct ID source facts were preserved. | 11,410 ms browser / 10,650 ms API | Request `c62d16eb-6a67-4760-9c4a-cca68b281b06`, Answer/HTTP 200; 24 facts retrieved, 16 compiled, 0 passages, 16 citations. One 16,242-token prompt; model 10,162 ms, 16,245 input and 1,024 output tokens. |
| M1 | Listed all four candidates with ID (twice each), title, status “New,” and priority; the answer called them “connected requirements.” | **Partially satisfactory**: all 20 requested facts were present with 20 resolved citations, but “connected” implies a verified relationship not established by this investigation; the response also did not explicitly state that no requested fields were missing. | 12,035 ms browser / 11,255 ms API | Request `32de5b0f-09c5-4349-bf52-73069376691f`, Answer/HTTP 200; 20 facts compiled, 0 passages, 20 citations. One 18,374-token prompt; model 10,781 ms, 18,377 input and 1,024 output tokens. |
| M2 initial | “I could not connect this follow-up to a validated subject from the previous runtime answer. Please identify the engineering item.” | **Unsatisfactory**: no IDs/titles were retrieved; clarification incorrectly treated a self-contained question as a follow-up. | 1,154 ms | Request `21115145-ddca-41d1-b650-a70db7a92fdd` completed `Clarify`/HTTP 422 with `CONVERSATION_FOLLOW_UP_UNRESOLVED`; no retrieval or model call. Trace classified the turn as a follow-up restriction with no eligible prior state and zero explicit identifiers. Root cause: the Windchill display-number phrase is not recognized as a selector, while “only” in “Treat the number only as a Windchill selector” triggers the broad follow-up-restriction heuristic. |
| M2 after classifier fix | No final answer; request canceled at 18,720 ms API elapsed (browser harness returned after 28,293 ms). | **Failed: unfinished at the cutoff.** The classifier now allowed a fresh question, but the planner selected unrelated Windchill number fields and expanded to broad evidence retrieval. | 18,720 ms API / 28,293 ms browser operation | Request `7b48dfca-f11a-4128-9178-a7dda8b71f47` completed `cancelled`; 0 facts, 666 passages, 832 candidate decisions. The plan requested `windchill.part.number`, `windchill.requirement.number`, `windchill.change-notice.number`, and `windchill.change-task.number`, with Codebeamer/Windchill source applications. Two prompts reached 119,441 and 111,122 estimated tokens before cancellation. Root cause: selector wording overrides the requested Codebeamer candidate ID/title fields, triggering the same broad-map latency failure this test is designed to catch. |

## Medium replay continuation — 2026-12-09, snapshot revision 3

| Case | Copilot response | Quality | Browser / API duration | Correlated terminal/API result |
|---|---|---|---:|---|
| M1 rerun | “The following Codebeamer Requirement candidates have been identified with their associated IDs, titles, statuses, and priorities, where available.” Returned all four candidates: `CRS-1190` / “SR-001 Steering Material” / “New” / “Should have”; `CRS-1191` / “SR-002 Steering Dimensions” / “New” / “Must have”; `CRS-1192` / “SR-004 Steering Type” / “New” / “Must have”; `CRS-1194` / “SR-003 Steering Weight” / “New” / “Must have”. The ID was retained twice per candidate from separate source fields. | **Satisfactory.** All requested candidate fields were returned with source citations; none of the requested fields were missing in the accepted evidence. “Associated IDs” refers to the candidate IDs and does not state a Windchill relationship. | 18,010 ms browser / 17,562 ms API | Request `195104ce-149a-497e-84f5-3cd222f1d5e3`, `Answer` / HTTP 200; 28 facts retrieved, 20 compiled, 20/20 citations resolved, 0 passages. One model call: 13,629 ms, 18,369 input tokens, 1,024 output tokens. |
| M2 replay before narrowing the caveat | Began with “Codebeamer candidates, when present, are in investigation-wide assumed field-wiring scope; this is not a URI-verified Windchill-to-Codebeamer relationship or proof of an individual Part-to-Requirement assignment.” Then returned all four requested candidate IDs and titles, with ID provenance repeated twice per candidate. | **Unsatisfactory.** Facts were present, but the service injected an unsolicited relationship caveat into this self-contained candidate-list answer. Root cause: caveat was added whenever candidate fields were selected and no URI mapping existed, even though the user asked only to list candidates. | 12,402 ms API; browser duration not captured | Request `9fbb80ac-af7f-44b3-90db-10985756a187`, `Answer` / HTTP 200; 20 facts retrieved, 12 compiled. One model call: 10,058 ms, 14,446 input tokens, 829 output tokens. |
| M2 replay after removing the unsolicited caveat | Returned all four candidates and titles without a URI caveat, but introduced the summary “For Windchill Part number `00000003874`…” although the prompt used `0000003874`. | **Unsatisfactory.** The candidate facts were complete, but the model repeated and altered the selector, making the response misleading. Root cause: prompt guidance alone could not reliably prevent the model from echoing the selector. | 16,937 ms browser / 16,325 ms API | Request `3839aef5-1f5e-4171-8569-87cefc438887`, `Answer` / HTTP 200; 20 facts retrieved, 12 compiled, 12/12 citations resolved. One model call: 11,566 ms. |
| M2 final replay | “The supplied Codebeamer Requirement candidates are listed below.” Returned all four candidates: `CRS-1190` / “SR-001 Steering Material”; `CRS-1191` / “SR-002 Steering Dimensions”; `CRS-1192` / “SR-004 Steering Type”; `CRS-1194` / “SR-003 Steering Weight”. Each ID appears twice from separate source fields; every candidate title is present. The Windchill selector is not repeated. | **Satisfactory.** All requested IDs and titles are present, no unsupported Part assignment is implied, and all cited facts resolve. | 18,015 ms browser / 16,260 ms API | Request `b9a4d47a-bf61-453a-8554-4c7e5ec407e7`, `Answer` / HTTP 200; 20 facts retrieved, 12 compiled, 12/12 citations resolved, 0 passages. `candidateListQuestion=true`, `scopeCaveatRequired=false`. One model call: 11,920 ms, 14,458 input tokens, 1,024 output tokens. |

## Medium replay continuation — 2026-12-10, snapshot revision 3

| Case | Copilot response | Quality | API duration | Correlated terminal/API result |
|---|---|---|---:|---|
| M3 initial (pre-hardening) | No final candidate answer; an unsupported per-Part attribution claim was rejected. | **Unsatisfactory.** Valid candidate facts were dropped with the rejected claim; 0/16 citations resolved. | About 12,250 ms | Request `12d3ee2f-90e5-497d-8abd-7a4a5a469a6b`; 20 facts retrieved, 12 compiled, answer abstained. |
| M3 final replay | Listed `CRS-1190` / “SR-001 Steering Material”, `CRS-1191` / “SR-002 Steering Dimensions”, `CRS-1192` / “SR-004 Steering Type”, and `CRS-1194` / “SR-003 Steering Weight”; stated no individual Part assignment was established. | **Satisfactory.** Preserved all candidates and cited facts while separating investigation-wide scope from individual assignment. | 15,700 ms browser / about 12,250 ms API | Request `c5014acf-febb-45f4-9afe-69601818b91c`, Answer / HTTP 200; 12/12 citations resolved. |
| M4 initial (pre-fix) | “The Codebeamer evidence contains several titles for different requirements…” but omitted the requested values. | **Unsatisfactory.** Candidate facts existed, but readable answer did not include their figures. | About 17,600 ms browser / about 14,200 ms API | Request `acbd0e76-a06f-47ce-b20b-9d82ad09dd7e`; live answer returned, but omitted exact titles/statuses. The new regression also showed `result.Facts.Count` was 0. |
| M4 post-fix replay | Listed all four exact candidate titles with source provenance: “SR-001 Steering Material” (Codebeamer 1190), “SR-002 Steering Dimensions” (1191), “SR-004 Steering Type” (1192), and “SR-003 Steering Weight” (1194). | **Satisfactory.** All supplied titles were visible with per-candidate provenance; 4/4 citations resolved. The live snapshot had no additional conflicting title/status value per candidate. | 13,283 ms API | Request `16060858-397b-402b-8314-c77306916c78`, Answer / HTTP 200; 4 facts, 4/4 citations; model latency 10,348 ms. |
| M5 | Returned ID, title, status, priority, project, and tracker for all four candidates. Values included `CRS-1190` / “SR-001 Steering Material” / “New” / “Should have”, and the corresponding three candidates with “Must have”; project “Steering Requirements”; tracker “Customer Requirement Specifications”. | **Satisfactory.** All requested fields and four candidates were present with source provenance; 44/44 citations resolved. No requested fields were unavailable in this snapshot. | 14,774 ms API | Request `598e2b87-c5da-4d51-b172-fca368868477`, Answer / HTTP 200; 44 facts and 44 resolved citations; model latency 12,516 ms. |
| M6 | Stated that no Part-specific mapping evidence establishes an individual assignment, then listed all four candidate IDs and titles with Codebeamer provenance. | **Satisfactory.** Candidate inclusion remained distinct from a specific Part-to-Requirement link; 20/20 citations resolved. | 14,855 ms API | Request `a35f5498-f947-4240-8dd6-294050228dc0`, Answer / HTTP 200; 20 facts; model latency 12,351 ms. |
| M7 | Stated that no individual assignment is established and listed all four candidates with project, tracker, IDs, and titles. | **Satisfactory.** Candidate attributes were reported without assigning unsupported Part links; 36/36 citations resolved. | 12,578 ms API | Request `1044bb28-cba0-4c07-9487-0287bff50710`, Answer / HTTP 200; 36 facts; model latency 10,242 ms. |

### M4 root cause and fix

`ContextCompiler` grouped facts by source field and scope, then omitted every fact
in a group when exact values conflicted. That removed all four Codebeamer
candidate facts before answer generation, leaving the deterministic summary with
no values to display. Conflicting Codebeamer Requirement fields now remain
separate validated facts with their own citations; the generic conflict rejection
for other sources remains in place. The M4 service regression and existing
generic-conflict regression both pass.

Verification after the fix: the focused context-compiler and answer-service
test classes passed **173/173**. The four live M4–M7 responses were all under
20 seconds and had zero unresolved citations.

## Hard replay completion — 2026-12-10, snapshot revision 3

| Case | Copilot response | Quality | Browser / API duration | Correlated terminal/API result |
|---|---|---|---:|---|
| H1 | Listed all four candidates with exact IDs, titles, statuses, and priorities; included Codebeamer provenance and stated that individual Part assignments are not established. Values: `CRS-1190` / “SR-001 Steering Material” / New / Should have; `CRS-1191` / “SR-002 Steering Dimensions” / New / Must have; `CRS-1192` / “SR-004 Steering Type” / New / Must have; `CRS-1194` / “SR-003 Steering Weight” / New / Must have. | **Satisfactory.** Complete candidate/field coverage with provenance and no unsupported per-Part assignment. | About 16 s | `Answer`; 28 facts returned and 28/28 citations resolved. The request ID was not retained in the handoff. |
| H2 initial (pre-fix) | No final answer; the broad map/reduce run was stopped after exceeding the 20-second evaluation limit. | **Failed.** The planner selected no fact fields and fell back to broad multi-application retrieval. | About 60 s before cancellation | Terminal trace: 698 facts and 666 passages retrieved; six map items; broad context reached hundreds of thousands of estimated input tokens. Root cause: “report the candidates” and “field-wired candidate scope” did not select Codebeamer candidate identity fields, so a narrow list request triggered broad retrieval. |
| H2 final replay | Stated that the candidates are in investigation-wide assumed field-wiring scope, distinct from URI-verified relationship evidence and an individual Part assignment. Listed `CRS-1190` / “SR-001 Steering Material”, `CRS-1191` / “SR-002 Steering Dimensions”, `CRS-1192` / “SR-004 Steering Type”, and `CRS-1194` / “SR-003 Steering Weight”, with native IDs and Codebeamer provenance. | **Satisfactory.** All supplied candidates and requested values were present; ordinary URI facts were not treated as proof of a specific assignment. | 15,209 ms browser | Request `8ad8aae6-275b-40c7-ad83-c542e8e7759d`, `Answer` / HTTP 200; 20 facts retrieved/compiled, 20/20 citations resolved, 0 source passages. One model call: 9,732 ms and 18,411 input tokens. |
| H3 | Began with the assumed-scope caveat and listed every available field for all four candidates. **1190:** `CRS-1190`, native ID `1190`, “SR-001 Steering Material”, status New, description “The Steering component shall be manufactured using Mild Steel.”, priority Should have, project `9` / Steering Requirements, tracker `9734` / Customer Requirement Specifications, category Constraint, severity Simple, version 2, stale false, catalog revision `ace785165a683510`, catalog status complete, child names `[]`, source execution `eng-codebeamer-22eda7a1e82d4d6da965ad8469aad15f`. **1191:** `CRS-1191`, native ID `1191`, “SR-002 Steering Dimensions”, status New, description “The Steering component shall conform to dimensions 20 x 30 x 40.”, priority Must have, project `9` / Steering Requirements, tracker `9734` / Customer Requirement Specifications, category Constraint, severity Simple, version 2, stale false, catalog revision `ace785165a683510`, catalog status complete, child names `[]`, source execution `eng-codebeamer-72768dc3ea744caaa7953038342dc39b`. **1192:** `CRS-1192`, native ID `1192`, “SR-004 Steering Type”, status New, description “The Steering system shall support the following steering configurations: Hydraulic Power Steering; Electric Power Steering 3. Manual Steering”, priority Must have, project `9` / Steering Requirements, tracker `9734` / Customer Requirement Specifications, category Functional, severity Standard, version 4, stale false, catalog revision `ace785165a683510`, catalog status complete, child names `[]`, source execution `eng-codebeamer-f9256477c4bb474c8787694c3be0c431`. **1194:** `CRS-1194`, native ID `1194`, “SR-003 Steering Weight”, status New, description “The Steering component shall have a maximum weight of 2.5 kg.”, priority Must have, project `9` / Steering Requirements, tracker `9734` / Customer Requirement Specifications, category Constraint, severity Simple, version 2, stale false, catalog revision `ace785165a683510`, catalog status complete, child names `[]`, source execution `eng-codebeamer-3cd6874b69654ff6a6c18e788172569b`. Each value was attributed to its Codebeamer source item. | **Satisfactory.** All supplied candidates and available attributes were reported with provenance; no individual Part assignment was asserted. No requested fields were missing from this snapshot. | Just under 20 s browser; final answer rendered just after the 18.8 s poll | Request `e9433814-de15-49e2-bd97-eb6998cee7d7`, `Answer` / HTTP 200; 80 facts retrieved/compiled, 80/80 citations resolved, 0 source passages. One model call: 14,735 ms, 50,969 input and 1,024 output tokens. API ingress-to-response: 19,013 ms. |

### Hard-case findings

H2's pre-fix failure was a planning/context-scope failure, not a missing URI
relationship. The narrow candidate identity fields are now selected for
candidate-reporting requests, and the answer distinguishes assumed
investigation-wide scope from individual relationship proof without dropping
candidate facts. H3 passed under the 20-second target, but narrowly: it sent
80 facts in a roughly 51k-token prompt and used 14.7 seconds in model
generation. This live sample meets the cutoff but leaves little latency margin;
it is not a guarantee for future runs.

The 20-question live evaluation is complete: E1–E10, M1–M7, and H1–H3. The
ledger contains earlier failed attempts alongside corrected replays; the
question-set scoring rule treats any response over 20 seconds as a failure.
