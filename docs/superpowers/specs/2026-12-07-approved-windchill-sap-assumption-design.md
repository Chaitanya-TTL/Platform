# Approved Windchill-to-SAP Relationship Test Investigation

## Intent

Publish a fresh local test investigation containing the user-approved Windchill Part-to-SAP Material relationship so the existing Copilot relationship and owned-stock path can be manually tested. The approved pair is Windchill Part `OR:wt.part.WTPart:1717121` to SAP Material `MAT7893`, with canonical type `REPRESENTS_SAME_PRODUCT` and basis `approved-project-assumption`.

## Goals and non-goals

- Persist the approved relationship and its policy evidence in the canonical snapshot through the normal investigation publication flow.
- Represent the approval as explicit structured evidence scoped to this exact source-target pair; it must not become a rule that connects arbitrary Windchill Parts to SAP Materials.
- Keep the business relationship basis separate from Material record-resolution method and candidate details.
- Resolve the selected target by canonical entity identity using the existing relationship-record resolver; never infer it from labels, shared membership, stock, or names.
- Preserve SAP Material ownership of plant `1001` blocked stock `0 EA`, with fact evidence associated to the selected Material and its stock child.
- Preserve authorization checks and snapshot-revision binding; the request-time result envelope remains bound to the active authorization decision and snapshot.
- Do not alter source Windchill or SAP records, add a relationship pair or universal resolver, change provider timeout, edit snapshots directly, or submit the manual acceptance questions.

## Approaches

1. **Selected: accepted project-assumption evidence through canonical publication.** Represent the approved edge and evidence as structured canonical data, feed it through the normal assembly/publication path, and let the existing resolver consume its exact source and target canonical IDs. This preserves the project assumption without pretending a source-system equality mapping exists.
2. **Direct snapshot mutation.** Rejected because it bypasses normal validation, revision checks, and publication events.
3. **Source-field matching or a new resolver.** Rejected because the identifiers are intentionally different and the user explicitly approved this relationship without a source mapping.

## Constraints and acceptance

The existing catalog rule remains the only relationship pair. The canonical relationship must retain `REPRESENTS_SAME_PRODUCT` and `approved-project-assumption`; record resolution must retain its method, selected target, candidates, and policy version. The published investigation must have an accepted current revision and evidence references. A fresh authorized fact-evidence request must produce the relationship envelope with that investigation ID, revision, and current authorization decision, and must preserve the selected Material-to-stock ownership association.

## Implementation boundary

Use the existing investigation event, canonical assembly, and publication flow. Only make the narrowest changes needed to persist and consume the exact approved source-target assumption as structured evidence; do not broaden relationship resolution or modify the source records.
