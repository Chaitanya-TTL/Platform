# Cross-System Relationship Validation Design

## Intent

Verify whether Windchill-SAP, Windchill-Configit, and Windchill-Codebeamer relationships support reverse lookup, and whether the copilot can answer cross-system questions through evidence-backed multi-hop paths. Preserve existing pipeline behavior unless tests establish a specific gap.

## Goals

- Add one explicit, definition-scoped crosswalk: governed `operationally-represented-as` is accepted as evidence for the WC-SAP ontology definition `represents-same-product`. Keep the ontology label and governed relationship type distinct in their respective contracts.
- Add focused tests to confirm whether the pair-specific fact-scope resolvers support reverse queries from SAP, Configit, and Codebeamer to Windchill.
- Add graph tests for inverse and two-edge paths through Windchill, requiring evidence for each edge and preventing an inferred direct relationship between the outer systems.
- Keep resolver scopes unchanged; report any additional production behavior gap separately.

## Non-Goals

- No generic transitive closure or treating typed relationships as equality.
- No broad resolver, retrieval-scope, or transitive-closure changes.
- No live model/API calls or source-system writes.

## Approaches

1. **Validation-first with one explicit alias (selected):** Add the user-approved WC-SAP type crosswalk, add inverse and evidence-backed path tests, and leave all resolver scopes unchanged. This fixes the demonstrated ontology-adapter mismatch without expanding relationships or retrieval.
2. **Implement reverse and multi-hop behavior immediately:** Broader production change before establishing which supported mappings and source evidence are available. Higher regression risk.
3. **Infer all pair relationships transitively:** Rejected because relationships such as `configured-by` and `specified-by` have distinct meanings and do not imply identity or a direct outer-system link.

## Current Evidence

- The governed WC-SAP fixture uses `operationally-represented-as`, while the ontology definition uses `represents-same-product`; the ontology evidence adapter currently requires an exact type match.
- The Configit and Codebeamer factual resolvers return candidate scope with no matched relationship. The ontology graph can traverse inverse and multi-hop paths only after relationships are resolved from evidence.
- The three focused resolver suites passed. Both ontology-resolution tests fail because only two of three governed links resolve, and the impact-path suite has one failure because the fixture produces no impact path.

## Validation and Acceptance

- Accept `operationally-represented-as` only as a governed-type alias for the `WC_PART_TO_SAP_MATERIAL` ontology definition; keep the ontology's output type `represents-same-product`.
- Reverse lookup tests return only Windchill records supported by an explicit resolved relationship; candidate scope alone is insufficient.
- A two-hop path is available only when both relationship instances are independently evidenced. Removing either edge removes the path.
- A path through Windchill is not reported as a direct relationship or equality between the outer systems unless a separate direct relationship is evidenced.
- No pair-specific fact-scope resolver behavior changes in this work.
- Run the focused relationship resolver, ontology-resolution, and impact-path test set.
