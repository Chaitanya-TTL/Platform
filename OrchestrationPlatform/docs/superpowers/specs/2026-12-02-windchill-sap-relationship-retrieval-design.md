# Windchill-to-SAP Relationship Retrieval Design

**Status:** Approved design; the user's 2026-12-03 direction supersedes calibrated fuzzy matching: exact-first, then retain every fuzzy candidate without thresholds, ranking, or caps. Direct Change Notice-number to SAP material-document matching is also approved.

## Intent

Answer focused two-application questions that start from a Windchill Part ID and request an SAP fact, such as blocked stock, by resolving the specific related SAP Material record before retrieving the requested SAP evidence. Seed the relationship catalog with five rules/paths from the supplied PDF while preserving their different evidence strengths and permitted uses.

The pilot is limited to Windchill ↔ SAP. Configit and Codebeamer relationships are out of scope.

## Goals

- Resolve a Windchill Part to every SAP Material record supported by the authorized relationship evidence.
- Retrieve only the requested SAP facts for those resolved materials, preserving source values, plant dimensions, freshness, and citations.
- Preserve the relationship path and its authority/provenance separately from the SAP fact evidence.
- Treat the Windchill Part ID and SAP Material ID as the same enterprise product identity, even when their system-native values differ; use available identity fields and shared `preferredProductId` values to resolve corresponding records.
- Allow fuzzy matching over available product identity fields when exact keys or accepted relationship evidence do not resolve a Part-to-Material link; retain all candidates without score thresholds, ranking, or caps.
- Preserve the existing narrow single-application behavior and answer schema.
- Fail explicitly when the relationship is unavailable or unsupported rather than broadening retrieval; preserve all supported and fuzzy candidate targets rather than selecting one by score.
- Target under 20 seconds for the focused two-application pilot; retain the existing observed under-8-second narrow-query baseline. Neither target is considered met until measured.

## Non-goals

- Linking Configit, Codebeamer, or other applications.
- Reworking broad investigation-wide summaries or the map/reduce pipeline.
- Inferring SAP stock, plant, accounting, or movement facts from Windchill fields.
- Filtering, ranking, or capping fuzzy candidates by their scores.
- Changing source-system data or adding transactional actions.
- Replacing the factual-field registry, which describes field semantics rather than record-to-record links.

## Current State and Evidence

- `factual-field-registry.v1.json` defines Windchill and SAP fields, including Windchill Part identity/number, SAP Material number, and SAP blocked stock. It does not contain instance-level Part-to-Material pairs.
- The v2 domain guidance already describes cross-application product identity, but prompt instructions do not supply a target SAP record to the retriever.
- `SourceControlledPromptCatalog` loads a fixed set of three prompt sections. A new Markdown file will not be used automatically, and prompt text alone will not create a deterministic record join.
- `ScopePlanner` builds fact, source-evidence, and application-context plans from the resolved subject's canonical ID and requested applications. The fact-evidence service filters facts by those linked IDs, source applications, and field IDs; it does not traverse a Windchill-to-SAP relationship.
- The repository's existing `docs/relationships.md` and universal relationship rules do not contain the five finalized Windchill-SAP rules with their approved statuses and retrieval semantics. They are not the source of truth for this pilot and must not be used to define these rules.
- The existing `resolveCrossSourceRelationships` helper does not implement this pilot's rule: it looks for identical normalized identifiers in the same identifier family, requires a requirement endpoint, and is not wired into the runtime retrieval path.
- The supplied `SAP_Windchill_Field_Relationship_Mapping_Review_v3 1.pdf` establishes the project Part-to-Material identity assumption and describes the path from the related SAP Material to SAP stock. System-native identifier values can differ while representing the same product. The pilot uses shared `preferredProductId` values as a relationship key and preserves one-to-many results.
- The user first approved high-confidence fuzzy matching and later explicitly removed score thresholds, ranking, and candidate caps. The current resolver retains all fuzzy candidates when exact keys and accepted relationship evidence do not resolve the link.

The PDF establishes the relationship assumption but does not enumerate every record pair. Resolve exact identity fields, a shared `preferredProductId`, and accepted relationship evidence first; if these do not resolve the link, retain every fuzzy candidate over available product identity fields. Scores are descriptive only. If the available investigation data contains no matching candidate, report that gap rather than substituting an unrelated material.

## Pilot Sources of Truth

- Create a dedicated human-readable guide at `OrchestrationPlatform/docs/windchill-sap-relationship-guide.md`.
- Create a versioned executable catalog at `OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog.ts`. It is the runtime authority for the five pilot rules, field IDs, relationship direction, cardinality, evidence status, allowed use, and PDF provenance.
- Keep the guide and catalog aligned; the guide explains the rules, while runtime decisions are made from the catalog, identity fields, and accepted relationship evidence.
- Do not edit or use `docs/relationships.md` as the source for this pilot. Existing unrelated relationship behavior remains unchanged.

## Approaches Considered

1. **Prompt-only relationship guide.** Add the PDF's prose as another system-prompt section. This is quick and may improve explanation, but it does not resolve a specific target SAP record, can enlarge every prompt, and risks treating an assumption as instance-level evidence.
2. **Dedicated relationship guide plus executable relationship catalog and query-time resolver — selected.** Create the pilot guide and catalog as the authoritative sources for these five rules, resolve corresponding SAP records using exact identity fields and accepted relationship evidence first, then retain all fuzzy candidates before fact retrieval, and provide only the relevant relationship and its evidence to synthesis. Do not copy the rules into the existing relationship bible or load the full PDF into every prompt.

## Proposed Design

### Relationship rule and query-scoped resolution evidence

Maintain two separate concepts:

1. Versioned relationship rules describing Windchill/SAP identity, context, retrieval paths, and approved taxonomy mappings.
2. A request-scoped resolution record identifying which SAP Material entity or entities correspond to the requested Windchill Part in the active accepted snapshot. It carries canonical entity IDs, the matching method and score when applicable, and evidence/provenance. Do not persist a synthetic graph edge or treat application participation alone as a relationship.

The first rule and the shared `preferredProductId` rule may establish the related SAP Material target for SAP fact retrieval:

| Rule | Windchill side | SAP side/path | Evidence and permitted use |
|---|---|---|---|
| `RELATED_PRODUCT_RECORD` | Part ID / Part number | Material ID / `materialNumber` | The Part and Material are identity-equivalent views of the same product; system-native values may differ. Use available identity fields and support one-to-many results. |
| Shared product context | `preferredProductId` | `preferredProductId` | A shared value is a join key for related product records; retain every matching record. |
| Part to SAP stock | Part ID / Part number | Related Material → SAP stock records, including blocked, physical, unrestricted, quality-inspection, restricted-use, returns, and transfer stock | Retrieval path. SAP is authoritative for stock values; preserve plant and other stock dimensions. |
| Change to SAP movement | Change Notice `number` → SAP `materialDocument`; also `affectedParts` → Part | Direct material-document match; also related Material → SAP material movements | Retain direct matching records. The affected-part/product-identity path may support a causal inference when movement evidence aligns; label it as an inference. SAP supplies movement facts. |
| Material-type taxonomy | Part product view / material composition | SAP material type | Use only through an approved taxonomy mapping. This is classification context, not literal field-value equality. Both sides' attributes are present in the factual-field registry. |

Each catalog entry should capture a stable rule ID/version, relationship kind, source and target applications/entity kinds/field IDs, direction and inverse meaning where applicable, evidence level, cardinality where applicable, allowed use, limitations, and provenance (the supplied PDF title and revision). For `RELATED_PRODUCT_RECORD`, retain `project-assumption` as the rule-level evidence status and never upgrade it to source-verified by inference. Resolve specific SAP records using exact identity fields, shared `preferredProductId`, accepted relationship evidence, or all fuzzy candidates over available product identity fields.

Use exact shared `preferredProductId` values to resolve related records and preserve all matching records. Apply matching in this order: exact identity/key matches, accepted relationship evidence, then fuzzy matching as a fallback. Preserve every fuzzy candidate and its score as descriptive relationship evidence; do not apply a threshold, rank, or cap candidates. Retrieve requested SAP facts for every retained candidate and keep their identities and provenance distinct. Preserve all targets when accepted evidence establishes a valid one-to-many relationship.
The physical-unit comparison is excluded from v1 because the factual-field registry has no Windchill unit field. It may be added after the exact source field and its semantics are established.

### Query-time retrieval path

1. Parse the request into an exact Windchill Part identifier, target application `sap`, and requested field(s), such as `sap.stock.blocked`.
2. Resolve the Part ID to an authorized Windchill entity within the active investigation and accepted snapshot.
3. Use the relationship catalog and a query-scoped resolver over source-authoritative entities and projected facts from the accepted snapshot. Resolve corresponding SAP entities using exact identity/key matches and accepted relationship evidence first, then retain every fuzzy candidate over available product identity fields. Do not treat co-presence or application participation as a match. Validate investigation, snapshot, authorization, relationship status, and target application.
4. The resolver returns both the SAP canonical entity ID needed by fact retrieval and the native SAP Material number used in the answer. If the edge source provides only a Material number, resolve that exact SAP identifier to an authorized SAP entity in the same snapshot before requesting facts. Do not pass a native Material number as a canonical linked entity ID unless the service contract explicitly defines it that way.
5. If there are multiple supported SAP Materials and the edge source marks them as valid under the relationship rule, retain all of them. Do not rank or drop them. Keep SAP plant and other dimensions distinct; do not aggregate across plants unless the question explicitly requests an aggregation and a defined rule supports it.
6. Build the fact-evidence request for the resolved SAP entity IDs and requested SAP field IDs. Preserve snapshot and authorization bindings.
7. Return the request-scoped relationship resolution/path and its source references alongside the SAP facts from factual retrieval. The C# runtime merges these into the existing evidence context, including on the narrow-first path, so synthesis sees both without requiring a second broad graph retrieval. The answer must distinguish project-assumed relationship evidence from SAP source-authoritative values and cite both.

### Failure behavior

- No corresponding SAP record in the available identity fields, `preferredProductId` values, accepted relationship evidence, or fuzzy candidates: explain that the SAP Material could not be resolved; do not substitute unrelated investigation-wide SAP facts.
- Multiple or low-scoring fuzzy candidates: retain and report all candidates and their respective SAP facts; do not silently select, rank, or suppress candidates.
- Conflicting or cardinality-invalid relationship entries: fail closed and report the conflict. Do not choose one edge silently.
- Multiple valid materials: return the supported results separately with their material IDs and plants, retaining the path for each.
- Missing SAP fact: report the field as unavailable for that linked Material; do not infer it from Windchill.

### Snapshot, authorization, and freshness

- Resolve the relationship edge and retrieve SAP facts from the same accepted investigation snapshot. Reject mismatched investigation, source version, ontology version, authorization decision, request ID, or trace ID using the existing service-binding patterns.
- Do not add a relationship cache in the pilot. This keeps edge and fact freshness aligned and avoids introducing cache invalidation before the source and lifecycle semantics are known.
- Preserve the source-reported relationship status. The PDF-based product identity remains a project assumption; clearly label causal conclusions as inferences when they are not explicitly asserted by a source.

### Prompt use

The human-readable guide documents semantics and governance. The runtime catalog and resolver control retrieval. Synthesis receives the small, query-relevant rule and resolved relationship evidence; it does not receive the full PDF as a substitute for retrieval. Existing answer-v2 field shapes remain unchanged.

The answer uses the existing answer-v2 narrative, facts, source-evidence, and warnings fields. It identifies the Windchill Part, related SAP Material(s), and the relationship authority, and cites both the relationship evidence and the SAP-owned fact. No schema expansion is part of this pilot.

## Acceptance Criteria

- A fixed Windchill Part → SAP blocked-stock question returns only SAP stock facts linked to the requested Part, with exact values, material identifiers, plants, freshness, and SAP citations.
- The response carries the relationship path and clearly labels the PDF-based project assumption; it does not present that assumption as source-verified evidence.
- The five seed entries retain their distinct rule kinds and allowed uses. `RELATED_PRODUCT_RECORD` and shared `preferredProductId` values can resolve related SAP Material records.
- Exact keys take precedence; when exact evidence is unavailable, retain every fuzzy candidate and retrieve requested facts for all retained Materials without score thresholds, ranking, or caps.
- Part and Material IDs are treated as the same product identity; use available identity fields even when their system-native values differ.
- Change Notice-to-movement causality may be inferred from the connected affected-part, product-identity, and SAP movement evidence path, and must be presented as an inference.
- One-to-many links return every supported Material result without arbitrary caps or cross-plant aggregation.
- No-link, multi-candidate, conflict, and missing-stock cases are explicit and do not trigger broad fallback retrieval; every fuzzy candidate is retained without score-based filtering.
- Relationship edges and SAP facts are bound to the same authorized investigation snapshot; no stale edge/fact combination is accepted.
- Existing narrow Windchill-only and SAP-only factual questions retain their behavior and latency baseline.
- The focused cross-application request is measured against the under-20-second target after implementation; no performance claim is made from the design alone.

## Scope and Implementation Decisions

- Start with Windchill ↔ SAP only, using the five seed rules/paths above.
- Use the dedicated guide and versioned executable catalog as the source of truth for the five rules; derive their semantics and provenance from the supplied PDF.
- Do not edit or use `docs/relationships.md` to define or resolve the pilot rules.
- Keep any `assumed`, `mapped`, `verified`, or `candidate` distinction explicit from rule through answer synthesis.
- Resolve SAP Materials from the accepted snapshot using exact Part/Material identity fields, shared `preferredProductId`, accepted relationship evidence, and all fuzzy candidates as a fallback. Preserve match method/score, canonical SAP entity IDs, and native Material numbers separately; if no candidate exists in the snapshot, report the gap rather than selecting an unrelated Material.
- Use the existing investigation snapshot, authorization binding, and answer-v2 schema. Do not add caching or new relationship-status inference in the pilot.
- Return relation evidence and SAP facts with the same investigation, snapshot, ontology/catalog version, authorization decision, request ID, and trace ID. Merge relation evidence into the existing C# evidence context before compilation.
- Do not edit the existing v2 domain-guidance or impact-task files as part of this design approval.
- Do not load the full guide/PDF into prompts. The resolver and catalog control retrieval; synthesis receives only the relationship evidence relevant to the question.
- No production code is implemented by this document.
