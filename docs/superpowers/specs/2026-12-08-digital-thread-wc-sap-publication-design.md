# Digital Thread Windchill-to-SAP Relationship Publication

## Intent

Make the existing Digital Thread investigation resolve the validated Windchill Part through the configured WC-to-SAP catalog rule, then publish the user-approved Part-to-Material assumption into that same investigation. This prepares the existing investigation for manual Copilot acceptance without replacing its source records or using the separate test fixture.

## Goals and non-goals

- Select `WC_SAP_PART_MATERIAL` from validated Windchill application and Part-kind metadata while preserving the canonical source entity ID. Do not treat every source representation as a Part.
- At fact-evidence resolution, accept a stored `source-representation` as the Part source only when the traversal carries the validated Windchill `part` kind; keep unrelated representations unresolved and report the business kind separately from the stored kind.
- Add one structured `REPRESENTS_SAME_PRODUCT` edge with basis `approved-project-assumption`, backed by accepted structured assumption evidence derived from the user's explicit approval.
- Keep that business assumption separate from Material candidate resolution, selected-target details, resolver method, dispositions, match fields, score, and policy version.
- Preserve the selected Material's blocked-stock value, plant, and unit as one owned observation. Use accepted structure or the existing SAP source record identity for ownership; do not infer ownership from a display label.
- Publish additively through the existing canonical assembly/publication event path, preserving unrelated entities and relationships, authorization checks, and snapshot binding.
- Keep unsupported Configit and Codebeamer transitions unresolved. Do not hard-code identifiers, question wording, or investigation-specific values in runtime behavior.
- Do not edit `snapshot.json`, republish the separate fixture, rerun unrelated source extraction, change provider timeouts, or submit acceptance questions.

## Approaches

1. **Selected: validated-kind planning plus additive canonical publication.** Use validated application/entity metadata to choose the catalog rule, then append only the approved evidence and relationship to the existing canonical and publish through the normal event path. This preserves current source data and does not invent an identifier mapping.
2. **Global storage-kind normalization.** Rejected because it would classify unrelated source representations as Parts and could enable unsupported traversal.
3. **Fresh source assembly or direct snapshot mutation.** Rejected because reassembly may change unrelated source records, while direct mutation bypasses validation, revision checks, and publication events.

## Constraints and acceptance

Focused tests must cover both supported Windchill storage kinds, unrelated representations, canonical source-ID preservation, additive same-investigation publication, accepted assumption evidence, structured target selection, Material-owned stock dimensions and exact zero, authorization/revision binding, and unresolved unsupported transitions. A direct fact-evidence validation must confirm the published envelope and stock observation before the runtime is handed back for manual testing.

## Implementation boundary

Make the smallest changes at the planner's validated-kind boundary, the matching fact-evidence adapter boundary, and canonical publication. Reuse existing catalog and ownership evidence paths; do not add another relationship pair or weaken endpoint validation. If existing accepted SAP provenance cannot establish stock ownership, stop rather than fabricate an ownership edge.
