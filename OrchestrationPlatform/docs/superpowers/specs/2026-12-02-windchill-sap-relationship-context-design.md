# Windchill-SAP Relationship Context Block Design

**Status:** Approved by user  
**Supersedes:** The graph-rewrite and relationship-expansion implementation direction in `2026-12-02-windchill-sap-relationship-retrieval-design.md`. The five-rule catalog and guide remain in scope.

## Intent

Make the five Windchill-SAP relationship rules, approved as project assumptions, available to answer generation alongside the existing Lattice factual attributes, so cross-application questions can use the rule semantics and source values in one answer context. Treat Windchill Part and SAP Material identifiers as identity-equivalent product views, and use shared `preferredProductId` values as a join key. Keep the existing Lattice graph relationships out of this pilot; they are not the source of truth for the five rules.

The user selected an additive, rule-selected context block and deterministic record linking. Part/Material identity fields and exact shared `preferredProductId` values establish the corresponding product records; preserve all matches.

## Current State

- The Lattice investigation contains application attributes, but its graph relationship and cross-application mapping collections do not provide Windchill-to-SAP links. Those graph-derived relationships are explicitly excluded from this pilot.
- The runtime compiles factual evidence into a `ContextPackage`, then assembles direct, map, and reduce model requests. `ApplicationAnswerPackBuilder` and the compact-pack serializer shape map inputs; `PromptAssembler` serializes model context.
- The C# prompt catalog embeds fixed prompt sections. A Markdown guide is not automatically included in model requests.
- The dedicated guide and executable catalog already describe the five rules and their limits.
- In the supplied Lattice JSON, relevant Windchill and SAP attributes are present, but there are no cross-application mapping records. Exact overlaps between Windchill `number` and SAP `materialNumber`, and between their `preferredProductId` values, are absent in this snapshot.

## Goals

- Add a separate relationship-context block only when a request matches one or more of the five catalog rules.
- Make the relevant rule metadata and all corresponding factual evidence available together to the applicable answer stage.
- Preserve exact source values, all supported facts, material and plant dimensions, freshness, provenance, and citations. Do not rank, cap, aggregate, merge conflicting values, or drop related evidence.
- Preserve answer-v2 fields and existing narrow single-application behavior.
- Keep the general graph/ontology relationship pipeline and its stored relationship data unchanged.
- Keep the focused two-application response below 20 seconds as a measured acceptance target, not a timeout.

## Non-goals

- Rebuild or amend Lattice graph relationships, ontology evaluation, stored graph snapshots, or graph versioning.
- Use graph edges from the supplied Lattice JSON as the relationship source for these five rules.
- Redesign broad retrieval, existing fact retrieval, or the map/reduce strategy beyond adding the relationship block to existing model requests.
- Infer a Part-to-Material link from fuzzy similarity, co-presence, or model judgment. Identity fields and exact shared `preferredProductId` values are approved join keys.
- Load the full PDF or the entire guide into every prompt.
- Modify unrelated prompt files or change the answer-v2 schema.

## Approaches Considered

1. **Prompt-only relationship block:** Add the guide/rules to synthesis and rely on the model to infer how records correspond. It requires little code but cannot reliably identify a SAP Material when identifiers differ and the data contains no record-level mapping.
2. **Additive rule-selected context block — selected:** Select matching catalog rules from the request and supply their structured semantics with the relevant existing facts in a separate block. This fits the requested scope and leaves the graph/retrieval pipeline intact. A particular Part-to-Material answer remains unavailable unless deterministic mapping evidence is present in the factual data.
3. **Full graph integration:** Change ontology, graph reuse, retrieval expansion, and evidence transport. This is broader than requested and relies on the relationship data the user has asked us not to use.

## Design

### Rule selection and block contents

Add a small relationship-context builder at the existing answer-context assembly boundary. It selects rules from the question's resolved applications and requested factual-field IDs, using the versioned catalog rather than keyword-only matching. Include the approved rule semantics as relationship guidance, while preserving each rule's distinct evidence status and limitations.

The block contains:

- catalog version and selected stable rule IDs;
- relationship kind, direction, source/target fields, path, cardinality, evidence status, permitted use, limitations, and PDF provenance;
- all relevant factual records already present in the compiled context, with their original values, application/entity identifiers, dimensions, freshness, evidence references, and citations;
- a record-resolution state distinguishing a deterministic mapping from unresolved or ambiguous data.

For a resolved mapping, include every fact for the selected rule's source and target fields attached to the explicitly mapped entities, including all applicable SAP stock or movement rows and their dimensions. Exclude unrelated application facts. Preserve source order; do not rank mappings or deduplicate conflicting records.

The guide remains the human-readable explanation of the rules. Runtime guidance is produced from the selected catalog entries so only query-relevant semantics are sent; do not append the complete guide or PDF to every request.

### Integration

Keep the ordinary request flow and the Lattice relationship arrays unchanged. Add the separate block to the existing direct-answer and map/reduce model contexts. In map/reduce, carry the block and its required source/target factual evidence through each relevant partition and the final synthesis; existing partitioning may split payloads but must not discard evidence.

The catalog remains the rule authority. The implementation must provide one versioned catalog contract to both the TypeScript catalog and C# answer runtime rather than maintaining divergent rule copies. The exact serialization/loading mechanism is a planning decision after this design is approved.

Treat catalog rule metadata as trusted application guidance and all Lattice attributes as untrusted factual evidence. Do not present a rule-level project assumption as source-verified instance evidence.

### Record resolution and failure behavior

Use deterministic Part/Material identity fields, exact shared `preferredProductId` values, or other accepted relationship evidence to resolve product records. Do not use the excluded graph relationships, fuzzy matching, co-presence alone, or LLM judgment to create a record link.

When no corresponding SAP product record is available through the approved identity fields or relationship evidence, mark the relationship unresolved and do not claim SAP stock or movement values for that Part. Surface unresolved or ambiguous status through the existing answer-v2 `warnings` array and a clear summary; do not change the answer-v2 schema. When multiple supported records exist, preserve all of them and their separate SAP facts and dimensions in source order. Conflicting evidence remains visible as unresolved/ambiguous; never silently choose one.

The five rule semantics remain distinct:

- Part-to-Material is a project-level product-identity assumption; use the available identity fields to resolve corresponding records.
- Shared `preferredProductId` values are join-eligible.
- SAP stock values are SAP-owned and retain plant and other dimensions.
- Change Notice-to-movement causality may be inferred from the affected-part/product-identity path and SAP movement evidence; label the result as an inference.
- Material-type comparison requires an approved taxonomy mapping.

## Acceptance Criteria

- A matching two-application question receives a separate relationship block containing the selected rule metadata and every relevant fact available to the existing context.
- A non-matching or narrow single-application question retains its current prompt and answer behavior.
- No graph relationship is used or modified to create the block's Part-to-Material link.
- Without deterministic record-level mapping evidence, the response explicitly reports that the requested SAP record cannot be resolved and makes no SAP fact claim for that Part.
- With deterministic evidence, all supported Material targets and all SAP stock/movement rows, plant dimensions, exact values, freshness, provenance, and citations reach synthesis without relationship-specific caps or lossy merging.
- The answer retains the answer-v2 output shape.
- Focused contract tests use synthetic records for resolved, unresolved, ambiguous, and multiple-mapping cases. A live under-20-second replay is measured only with a representative dataset containing deterministic mapping evidence.
- The under-20-second target is not claimed until a linked end-to-end request is measured. The supplied JSON currently has no linked Windchill-SAP example, so such a replay requires a dataset containing deterministic mapping evidence.

## Open Implementation Detail

The TypeScript catalog is currently separate from the C# prompt runtime. The implementation plan must choose a single versioned transport for the catalog without duplicating rule semantics. The implementation must use the approved Part/Material identity fields and shared `preferredProductId` values to resolve corresponding records; when neither the identity fields nor other relationship evidence identifies a SAP record, that record's stock and movement results remain unresolved.
