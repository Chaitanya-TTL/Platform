# Windchill multi-application Copilot replay log

## Run metadata

- Date: 2026-12-10
- Investigation: `lattice-3285c5d7-5827-400e-9fbe-5a945c1d33bd`
  (`steering`, revision 3)
- Browser: shared VS Code browser at
  `http://localhost:3000/lattice?investigation=lattice-3285c5d7-5827-400e-9fbe-5a945c1d33bd`
- Readiness: frontend and API Swagger endpoints returned HTTP 200 before replay.
- Replay method: each of the five prompts was submitted in a separate new Copilot conversation.
- Goal: verify whether one Windchill Part selector returns correctly scoped, cited facts from Codebeamer, Configit, and SAP.
- Latency: per-question elapsed times were not captured reliably. These results do not establish the under-20-second target.

## Five-question replay

| Case | Question | Copilot response | Quality and evidence |
|---|---|---|---|
| Q1 — Part-number baseline | For Windchill Part `0000003874`, give one citation-backed fact from each of Codebeamer, Configit, and SAP: a Codebeamer requirement ID and status, a Configit candidate’s rule expression and enabled value, and the SAP material number with stock by plant and unit. Keep records separate and say what evidence supports each relationship. | “Supplied Codebeamer Requirement candidates:” | **Fail.** No candidate values, Configit or SAP facts, relationship explanation, or cited evidence were returned. The UI showed “No cited evidence available.” |
| Q2 — Native-ID equivalent | For Windchill native ID `OR:wt.part.WTPart:1717121` (Part number `0000003874`), provide the same Codebeamer, Configit, and SAP facts. Don’t assume candidate records are directly assigned to the Part; cite each value and distinguish confirmed links from candidate scope. | “The request could not be completed safely.” | **Fail.** No requested facts or cited evidence. |
| Q3 — Attribute-led routing | For item `OR:wt.part.WTPart:1717121`, what requirement state, rule expression/on-off value, and available stock by plant/unit are recorded? Label each source record and cite the exact values; don’t merge records just because they share the Part. | “For item `OR:wt.part.WTPart:1717121`, the recorded details are as follows: Requirement State: Requirement ID `CRS-1190` with title `SR-001 Steering Material` (from Codebeamer). Rule Expression/On-Off Value: Not available in the current dataset. Available Stock by Plant/Unit: Not available in the current dataset.” | **Fail / partial.** It returned a Codebeamer ID and title, but not the requested requirement state, Configit rule data, or SAP stock. The Answer Support panel contained Codebeamer facts for candidates `CRS-1190`, `CRS-1191`, `CRS-1192`, and `CRS-1194`; no Configit or SAP facts were shown. |
| Q4 — Relationship boundary | Which Codebeamer requirements, Configit candidates, and SAP materials are in scope for `OR:wt.part.WTPart:1717121`? For each, show its identifier and the relationship evidence; mark any field-wired or assumed scope instead of presenting it as a proven assignment. | “The request could not be completed safely.” | **Fail.** No identifiers, relationship evidence, or cited evidence. |
| Q5 — Coverage and conflicts | For Windchill Part `0000003874`, report all available Codebeamer requirement titles/statuses, Configit expressions/enabled values, and SAP stock records by plant/unit. Preserve conflicting values, identify missing fields, and cite each value without combining separate records. | “Supplied Codebeamer Requirement candidates:” | **Fail.** No candidate values, Configit or SAP facts, coverage gaps, or cited evidence. The UI showed “No cited evidence available.” |

## Results

- **Satisfactory combined responses: 0/5.** No prompt returned the requested facts from all three target applications with citations.
- Q1 and Q5 stopped at a Codebeamer-candidate heading. Q2 and Q4 returned the generic safety response. Q3 returned only partial Codebeamer identity/title facts and incorrectly treated the requested requirement state as an ID/title.
- Configit and SAP were omitted or reported unavailable in all five answers, though every prompt requested their facts by application name or attribute. The native-ID prompts did not produce evidence-backed results.
- No question passed the completeness, source-separation, relationship-boundary, and citation requirements. Per-question latency was not captured, so no under-20-second conclusion is made.
- These are observed replay failures, not a diagnosis of the underlying cause. No code changes were made during this replay.

## Root-cause analysis and proposed remediation

### Confirmed planner defect

`FactFieldNeedResolver.ResolveFieldIds` computes Windchill–Codebeamer and Windchill–Configit intent separately, but filters each matched field with a nested conditional: Codebeamer wins whenever its predicate is true; otherwise Configit wins; only when neither predicate is true does the general requested-application filter apply. This makes the pair scopes mutually exclusive for a multi-application question and discards fields from the other requested systems. See [`FactFieldNeedResolver.cs`](../Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs#L109).

That selection propagates downstream: the Codebeamer context builder requires Codebeamer identity fields, the Configit builder requires Configit field IDs, and SAP relationship context selection requires SAP fact fields. If the planner drops those field IDs, those contexts cannot supply the missing evidence. The Codebeamer predicate also classifies any text containing “part” and “requirement” within its matching window as a Codebeamer relationship question, without requiring the word Codebeamer; a native ID contains the token `part`, so this can capture attribute-led requests such as Q3. See [`FactFieldNeedResolver.cs`](../Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs#L725).

This matches the observed pattern: Q1/Q5 return the Codebeamer summary helper’s exact fallback heading with no candidate values, while Q3’s evidence panel contains Codebeamer facts only. The replay does not include per-request trace IDs or selected-field telemetry, so the exact internal disposition of Q2/Q4 cannot be established from the ledger alone.

### Additional integration defect

After synthesis, `ImpactAnswerService` assigns a Codebeamer-specific summary and then, if Configit scope is selected, replaces it with a Configit-specific summary. These are last-writer-wins updates rather than combined sections, so fixing field selection alone could still hide Codebeamer/SAP prose whenever Configit is selected. See [`ImpactAnswerService.cs`](../Lattice.AI.Runtime/Application/ImpactAnswerService.cs#L3931) and [`ImpactAnswerService.cs`](../Lattice.AI.Runtime/Application/ImpactAnswerService.cs#L3957).

### Other test limitation

Q2 says “provide the same ... facts” but was deliberately sent in a fresh conversation, so it does not name those fields and cannot rely on Q1’s history. Treat its generic safety response as an invalid/underspecified probe, not proof of a native-ID resolver defect. Q1 and Q5 use a Part number and still fail, so native-ID handling alone cannot explain the replay. The existing all-application answer test uses synthetic facts without a Windchill selector or pair-specific resolutions; it does not cover this composition path ([`ImpactAnswerServiceTests.cs`](../Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs#L1525)).

### Recommended remediation

1. Make field planning additive: resolve requested fields per application, preserve the explicit application filter, and add each applicable pair’s required identity fields independently. A Codebeamer predicate must not suppress Configit or SAP fields.
2. Narrow Codebeamer relationship detection so `part + requirement` alone does not select that pair; require Codebeamer-specific intent or an unambiguous Codebeamer field.
3. Compose pair-specific answer sections instead of replacing `Summary`; keep structured facts and source citations from every selected application in the final answer.
4. Add focused regressions for Q1/Q3/Q5 field unions and for a complete Windchill-anchored answer with Codebeamer, Configit, and SAP facts/citations. Also verify the Codebeamer, Configit, and SAP contexts are all selected, and that no direct assignment is invented.
5. Re-run with self-contained prompts and log request/trace IDs, selected application/field IDs, per-application fact and citation counts, relationship states, and browser elapsed time. Replace Q2’s “same facts” with the full field list before scoring it.

## Follow-up: additive evidence selection and SAP stock summary

### Live replay after additive multi-application fact selection

- Request ID: `133c9b5a-5c3c-498d-97ba-0a1989d1823a`
- Trace ID: `c1a2adaa1969ce4ba236b887c5a76580`
- Elapsed time: **9.84 seconds**
- Result: Answered with 24 Codebeamer facts, 23 Configit facts, and 18 SAP facts. No Windchill fact was returned.
- Quality: Codebeamer candidates, Configit rule expressions/statuses, and SAP material/plant/unit facts were present. The answer retained the relationship caveat and listed SAP facts separately rather than asserting a direct cross-application assignment.
- Limitation: this replay predates the SAP summary-grouping change below. It displayed repeated plant and unit values rather than grouping them under each stock record, so it is not evidence that the final grouped summary has been live-verified.

### Confirmed SAP summary defect and local verification

- Root cause: SAP summary generation was gated on the *entire* synthesized summary being blank. The all-application path already adds Codebeamer/Configit content, making the summary non-empty and suppressing SAP's deterministic source-fact section even when SAP facts are available.
- Fix: the all-application path now composes SAP facts regardless of whether other application summaries exist. SAP stock facts are grouped by source entity and labeled from the stock record's source-native ID; source facts remain separately identified and do not imply a cross-application relationship.
- Regression: `AnswerAsync_ComposesAllApplicationSummariesAndPreservesCitedFacts` now asserts the non-empty synthesis case includes `Blocked stock: Plant 1001, Unit EA` and reports the missing stock value without duplicate missing labels.
- Verification: runtime build succeeded; focused regression passed (1/1). Broader `ImpactAnswerServiceTests` run: 124 passed, 2 failed. Failures: `AnswerAsync_PreservesCombinedWindchillAndCodebeamerAnswerWhenAssignmentIsNegated` and `AnswerAsync_ReportsRouteDecisionForAttributeLedQuestion`. The latter was already recorded as an unattributed post-change failure in the SDD progress notes; the former's attribution is unconfirmed. Neither was modified here.
- Live verification remains pending: the existing `Orchestration.API` process (PID 75264) holds its output assemblies open, and the `browser-use` CLI is unavailable in this shell. I did not stop/restart the shared API or use Computer Use, to avoid disrupting the existing app/browser session. The 9.84-second result above therefore remains the latest live latency evidence, but predates this summary-only fix.

### Final live replay after SAP grouping and per-record missing-field handling

- Request ID: `050f4cd4-bdbb-4216-a99f-5f71203263af`
- Trace ID: `f8d9dfbc2b04136c893ef3d0e5886646`
- Elapsed time: **5.45 seconds** by API trace timestamps (about **7.3 seconds** around the browser interaction).
- Result: 65 facts across 56 sources; all 56 requested citations resolved. Counts by application: Codebeamer 24, Configit 23, SAP 18, Windchill 0.
- Quality: Codebeamer, Configit, and SAP facts were present. SAP stock was grouped by source record, with `Plant 1001, Unit not supplied` shown for the record missing a unit. The answer retained the no-direct-assignment caveat and cited-evidence support.
- Latency: this replay is below the 20-second target. It is one live result, not a latency distribution or a guarantee for every broad question.

### Pair-answer regression attribution

- Re-ran `AnswerAsync_PreservesCombinedWindchillAndCodebeamerAnswerWhenAssignmentIsNegated`; it fails because the result contains the Codebeamer fallback heading instead of the synthesized summary.
- The preserved baseline snapshot contains the same test and the same pair-route summary-replacement branch, which replaces the synthesized summary with `BuildCodebeamerCandidateSummary` when the requested Windchill field is considered missing. The fallback helper is also unchanged in the inspected region. This is a pre-existing pair-path behavior by source comparison, not a regression from the all-application SAP fix.
- The baseline snapshot contains source files but no project files, so an isolated executable baseline test was not available. The pair pipeline was intentionally left unchanged to honor the scope boundary.
- `AnswerAsync_ReportsRouteDecisionForAttributeLedQuestion` remains the previously documented dirty-baseline mismatch. The broader answer-test run was 124 passed and 2 failed; these two failures are not claimed as resolved.
