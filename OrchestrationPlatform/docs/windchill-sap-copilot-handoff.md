# Windchill-SAP Copilot Handoff

**Updated:** 2026-12-04
**Status:** Windchill→SAP identity and stock paths are implemented, with live examples under 20 seconds. A new endpoint fix allows the active source-authoritative Windchill Part-revision record to participate in resolution; its focused unrestricted-stock regression passed. That latest change has not yet had a live Copilot replay or a full targeted validation run. Multi-plant, ambiguity, and the remaining pilot-rule cases are still open.

## End Goal

Answer focused cross-application questions that start with a Windchill Part and request SAP facts, such as blocked stock, by resolving the related SAP Material(s) and retrieving only their requested SAP facts. Preserve exact values, plants, freshness, citations, and the relationship path. Keep existing narrow single-application behavior, and measure the linked Windchill-to-SAP response below 20 seconds without adding a timeout or falling back to broad investigation retrieval.

## Handoff for the Teammate Building Other Application Relationships

The teammate's assignment is to establish the **source-side relationship foundations** for other application pairs. They should not need to implement Copilot/Lattice-specific retrieval or answer wiring. Once they provide a documented, testable relationship contract and source evidence, our work is to understand that contract and connect it to the existing Lattice path described below.

### What the teammate should deliver

For each application pair, provide:

1. **Entity and identifier semantics:** source systems, entity types, native IDs, identity fields, and whether IDs are equivalent, aliases, or distinct identifiers. Include real-shaped examples, not only labels.
2. **Relationship contract:** relation meaning, direction/cardinality, candidate generation and match methods, and how exact, fuzzy, ambiguous, conflicting, and no-match cases are represented. Do not silently choose one candidate when evidence supports several.
3. **Evidence and provenance:** the source record/passage for every asserted relationship or match, source authority, exact source values, and stable evidence/citation IDs. Keep source facts separate from derived candidates and inferred conclusions.
4. **Portable sample data:** a small accepted investigation/snapshot fixture (or equivalent contract fixture) containing linked, unlinked, ambiguous, and multiple-target examples, with every candidate and conflicting value retained.
5. **Repeatable tests and documentation:** tests for the cases above and a concise explanation of assumptions, limitations, and source-specific matching rules.

Treat this as a data/relationship contract rather than a Lattice graph design. Do not turn participation, co-occurrence, or source passages into graph edges unless the source explicitly asserts that relationship. Make pair-specific policy decisions explicit for review; do not assume the Windchill-SAP matching policy automatically applies to every other application pair.

### What our Lattice integration will own

After receiving the contract, we will:

1. Map its native entities, relationship candidates, evidence, and provenance into the accepted investigation snapshot without flattening or losing candidates.
2. Add/extend a query-scoped resolver and classify the question's relationship intent and requested fact fields.
3. Retrieve only the requested facts for the resolved target entity IDs; preserve all supported candidates, source passages, exact values, units, and dimensions.
4. Carry validated relationship evidence and citations through context compilation and answer validation; prevent unsupported relationships or facts from becoming claims.
5. Add focused Lattice integration tests, telemetry, and browser replays, including ambiguity/no-match and the under-20-second end-to-end target.

The teammate's handoff is ready for Lattice wiring when it includes the contract, source evidence/provenance, sample fixtures, and tests above. We should first review and understand that package; then wire it into Lattice rather than rebuilding the source-side relationship work.

## Copilot Before the Relationship Work

The captured baseline in the [test log](./windchill-sap-copilot-test-log.md) showed:

- Narrow SAP factual questions usually answered in about 5.5–7.7 seconds, consistent with the observed under-8-second narrow-query baseline.
- One unrestricted-stock answer returned `10` in 6.2 seconds with zero facts and zero source-evidence records. Fast responses were not always grounded.
- A stock-snapshot question timed out after 75.3 seconds after broad retrieval of 677 facts/passages and nine answer stages.
- A Part-to-Material question timed out after 120.5 seconds after broad retrieval of 736 facts/passages and nine answer stages. The investigation had no explicit accepted Part-to-Material mapping at that time.
- Other early Windchill-SAP questions returned generic abstentions because no relationship evidence reached the answer context.

These are historical observations, not current guarantees. Later linked blocked-stock and Part-identity samples both completed under 20 seconds; that does not establish a general latency guarantee across the pilot.

## Relationship Foundation and Approved Rules

The pilot is Windchill ↔ SAP only. Its five rules/paths are:

1. **Part–Material product identity:** A Windchill Part and related SAP Material are views of the same product; their native identifiers can differ.
2. **Shared `preferredProductId`:** An exact shared value can join corresponding product records.
3. **Part → SAP stock:** Resolve the related Material, then retrieve SAP-owned stock facts; preserve plants and stock dimensions.
4. **Change → SAP movement:** Follow Change Notice affected parts through the Part–Material path to SAP movements. An evidence-backed causal conclusion is allowed, but must be labeled as an inference.
5. **Material-type taxonomy:** Compare Windchill classification/composition with SAP material type only through an approved taxonomy mapping.

The human-readable [relationship guide](./windchill-sap-relationship-guide.md) and versioned [relationship catalog](../frontend/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog.json) contain the pilot rules. The catalog is the intended runtime authority; the guide itself is not loaded as a complete prompt.

### Current user-approved matching policy

The user approved fuzzy matching, then clarified that no score threshold, ranking, or candidate cap should be applied:

- Try exact identity keys and exact shared `preferredProductId` first, along with accepted relationship evidence.
- Fuzzy matching is an eligible fallback over available product identity fields after exact identity keys and accepted relationship evidence.
- Retain every fuzzy candidate, including low-scoring and competing candidates, and preserve each match method, compared value, score, and provenance.
- Do not filter by score, rank candidates, or cap candidate/fact results. Keep each candidate's SAP facts distinct.

The user also approved a direct Change Notice `number` → SAP `materialDocument` match in addition to the evidence-backed affected-parts inference path. The current edits align the resolver, catalog, and .NET catalog provider with these directions. The active investigation's sample values do not directly match; no sample values are hard-coded.

These are the current Windchill-SAP decisions. An earlier design note still contains no-fuzzy wording; where it conflicts, follow the later user-approved policy recorded here and in the current guide/catalog. Do not generalize a Windchill-SAP-specific matching rule to another application pair without agreeing that pair's identity semantics.

## Current State

### Implemented and reviewed

- The human-readable guide and executable five-rule catalog exist; catalog version is `windchill-sap-v2`.
- Tasks 2–4 are committed as `7f9551d` (catalog strategy), `4420a76` (resolver), and `783e569` (SAP fact retrieval/evidence transport).
- The query-scoped [resolver](../frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.ts) resolves exact identity and shared `preferredProductId` first, then retains all fuzzy candidates without score gates.
- The [fact-evidence service](../frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts) expands only resolved SAP canonical IDs and requested SAP field IDs, preserving the relationship proof.
- The latest focused run passed the catalog, resolver, and structured-fact-projection suites (47/47) and .NET catalog-provider tests (17/17). The default .NET test build first encountered the running API's locked output DLL; rerunning with `-p:BuildProjectReferences=false` passed. Existing package-source and unrelated analyzer/nullability warnings remain.
- Earlier review work added calibration gates; those gates have now been removed to follow the user's latest direction. The movement resolver also supports the direct Change Notice-number to SAP material-document mapping, while retaining the affected-part path.
- Focused resolver and structured-fact tests pass: 36/36. Targeted ESLint passes. The previously reported .NET context/application tests passed 158/158; no .NET code changed in the review fixes.

### Current uncommitted runtime change

- Final answer assembly now rejects model-generated impacts unless the claim and matching evidence/source provenance resolve to an accepted graph claim or a validated Windchill-SAP relationship mapping.
- This closes the observed case where the model emitted a movement relationship despite zero graph claims and an unresolved citation. Standalone SAP passages cannot become relationship proof.
- The narrow cross-application stock regression proves a bound Part-to-Material mapping and exact SAP fact reach the final answer together. `ImpactAnswerServiceTests` pass 104/104.
- The API was rebuilt and restarted with this change; `/health/ready` returns 200. Existing package-source and analyzer warnings remain.

### Current uncommitted resolver correction

- The active snapshot represents the Windchill Part as a source-authoritative `part-occurrence` and the SAP Material as a source-authoritative `source-representation`; the resolver had only accepted `part` and `material`. This prevented it from considering the actual identity evidence.
- The resolver now accepts the supported endpoint kinds, and the fact-evidence service forwards selected occurrence IDs resolved from the user's exact Part ID. A regression verifies linked SAP stock retrieval with the actual canonical kinds.
- The focused frontend regression set now passes 55/55 and targeted ESLint passes. The frontend build has not been run while the development server owns the shared `.next` directory.

### Stock-metric retrieval correction

- The first replay after expanding stock facts returned 2 facts from retrieval, but the .NET context compiler retained only 1: the SAP Material-number fact. Its relationship guard requires a mapping whose target entity ID equals the fact's source entity ID; the stock fact belongs to a separate `stock-metric` entity.
- The factual-evidence service now links a stock metric only when its source-native-ID material-number prefix exactly matches a source-authoritative Material-number fact. It emits a separate Part-to-stock-metric mapping carrying Material and stock evidence/citations, allowing the context compiler to bind the stock fact without relaxing its validation.
- A new regression covers the real shape: a Material and its stock metric are separate entities, and an unrelated metric is excluded. It failed before the mapping change and now passes.
- The follow-up browser replay answered that blocked stock is `0`, citing SAP `MAT7893` and `MAT7893:Blocked stock`. The Copilot UI reported 5.3 seconds; runtime retrieval took 192 ms, and compiled context contained 2 facts from SAP and Windchill. This demonstrates the under-20-second target for one linked query.
- The active snapshot's stock record identifies plant `1001`, but the successful context had 0 source-evidence passages and the response did not independently present the plant property as a structured fact. Multi-plant scoping, source-passage retrieval, unlinked Parts, and competing fuzzy Materials remain open verification cases.
- The linked response uses fuzzy fallback; no exact identity or shared `preferredProductId` match was demonstrated for this Part. Preserve unrelated dirty worktree changes; no commit was created.

### Direct Part-identity retrieval correction

- A live question asking which SAP Material matches the valid Windchill Part initially produced no workload category or fact fields. It fell back to broad graph retrieval, context compilation discarded the retrieved candidates, and the Copilot returned a generic safe-failure message in 2.5 seconds.
- The runtime workload classifier now treats cross-application “matches” wording as a relationship intent and requests `windchill.part.identity` plus `sap.material.material-number`. The matching focused .NET question-planning suite passes 37/37.
- A follow-up exposed that the factual-evidence service labelled a direct Part-to-Material mapping as `WC_SAP_PART_TO_STOCK`. The mapping now uses `WC_SAP_PART_MATERIAL` for identity requests. After that fix, the same question returned Material `MAT7893` with relationship/source citations in 7.3 seconds (7.09 seconds API). Logs show narrow retrieval in 135 ms and broad graph retrieval deferred as `NARROW_WORKLOAD_EVIDENCE_SUFFICIENT`.
- The intermediate failed replay after only the planner change took 28.8 seconds: a 13,286-token prompt caused a 21.1-second model call and the generated relationship claim was rejected. This records a real latency failure; the corrected replay completed under 20 seconds.
- A no-match question for an absent Part returned “No exact entity ID matched in this investigation” in 3.0 seconds before retrieval. It did not scan or include unrelated SAP facts.

### Current Part-revision endpoint correction

- The active investigation represents `OR:wt.part.WTPart:1717121` as a source-authoritative `change-task` entity with `recordKind=part-revision` and a cited `number=0000003874`. The SAP Material record is `MAT7893`; their native identifiers and `preferredProductId` values differ.
- The resolver and fact-evidence service previously accepted Windchill `part`/`part-occurrence` endpoints only, so they omitted this source Part-revision record. The resolver now accepts `change-task` only when its `recordKind` is `part-revision`, reusing the same predicate in fact-evidence retrieval.
- A focused regression covers this record shape, the Part-number→Material-number fuzzy candidate, and unrestricted stock `10 EA` at plant `1001`, including the separate Part→Material and Part→stock-metric evidence mappings. It failed before the endpoint fix and passed after it.
- **Not yet verified:** no live Copilot replay for this specific unrestricted-stock query has been recorded after the fix; the full structured-fact test file and targeted ESLint have not been rerun for this latest change. The previous 5.3s blocked-stock and 7.3s identity answers remain valid historical samples, but do not validate this new record shape.
- A browser validation question was approved but not submitted. Do not count the subsequent UI clicks/reloads as a Copilot replay. The immediately useful next replay is: “What is the unrestricted stock for the SAP Material connected to Windchill Part OR:wt.part.WTPart:1717121? Include plant and unit.” It passes only if the answer contains the exact values and the trace confirms the Part-revision→Material relationship evidence and citations reached synthesis.

## Plan Ahead

The working plan is [2026-12-02-windchill-sap-relationship-retrieval.md](./superpowers/plans/2026-12-02-windchill-sap-relationship-retrieval.md).

1. **Resume current WC→SAP verification:** Run the full structured-fact projection test file and targeted ESLint for the latest Part-revision fix, then submit the exact unrestricted-stock question above in the browser. Confirm relationship mapping, evidence/citations, `10 EA`, plant `1001`, and sub-20-second completion before adding a passing test-log row.
2. **Verify plant behavior live:** The all-plants request returned the only represented plant (`1001`) and its blocked stock (`0`) in 8.4 seconds. The active snapshot has no second plant; find or prepare a multi-plant accepted snapshot to verify multiple rows stay separate without aggregation or omission.
3. **Exercise ambiguity and no-match:** Replay fuzzy-only, competing-material, and no-related-material cases. Ensure every supported candidate and fact is retained, unrelated SAP facts are excluded, and unresolved cases are explained without broad retrieval.
4. **Verify the remaining WC-SAP rules:** Replay direct Change Notice-number/material-document matching, the affected-parts inference path, and taxonomy mapping requirements.
5. **Keep the [test log](./windchill-sap-copilot-test-log.md) factual:** Record every actual browser replay, answer quality, elapsed time, and terminal cause. Record code-level tests separately from live Copilot outcomes; do not count a failed UI interaction as a replay.
6. **For other app pairs:** Wait for the teammate's portable relationship contract, evidence, fixtures, and tests; review that package and then implement only the Lattice mapping, query-scoped retrieval, answer validation, and UI wiring needed to consume it.

## Acceptance Outcome

The pilot is ready when a Windchill Part question returns only the supported SAP facts for the resolved Material(s), with exact SAP values, distinct plant dimensions, citations, and transparent relationship evidence; unresolved or ambiguous links do not trigger broad retrieval or unsupported SAP claims; existing narrow single-app answers remain sound; and a real linked replay completes in under 20 seconds.

## Effort Estimate

The resolver, query-scoped SAP retrieval, and evidence transport are implemented. Remaining work is to verify the latest no-threshold/all-candidate behavior, exercise the direct Change Notice mapping against actual matching data, and measure a genuinely linked response against the under-20-second target.
