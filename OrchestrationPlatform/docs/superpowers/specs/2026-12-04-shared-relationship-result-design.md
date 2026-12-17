# Shared Relationship Result Envelope Design

## Intent

Add the first reusable relationship-result contract for the existing
Windchill-Part-to-SAP-Material flow. Its purpose is to keep the business
relationship, Material record-selection evidence, structural stock traversal,
fact provenance, and completeness distinguishable as the current result moves
from the TypeScript factual-evidence service into the .NET runtime.

## Goals and non-goals

- Use `REPRESENTS_SAME_PRODUCT` as the only canonical relationship ID.
- Treat `REPRESENTS_SAME_PRODUCT_AS`, if encountered on input, as a deprecated
  alias and normalize it at the boundary.
- Apply `approved-project-assumption` only to the business relationship;
  preserve record-resolution method, match fields, score, candidate
  dispositions, and policy version separately.
- Reuse existing resolver, traversal, factual-evidence, authorization,
  snapshot, dimensions, evidence, and citation structures by composition or
  references. Keep selected facts associated with their owning Material and
  stock-metric child.
- Preserve existing retrieval and context behavior while adapting the
  TypeScript result into a reusable contract that the .NET pipeline can retain.
- Add low-cardinality telemetry for envelope construction and document this
  incremental slice.

This does not add another resolver, broaden retrieval, or implement a universal
resolver, other relationship pairs, impact paths, or cross-impact analysis.

## Approaches

1. **Construct in TypeScript and preserve through .NET (selected).** The
   factual-evidence service already has the Windchill-SAP resolver result,
   accepted snapshot graph edges, and retrieved facts together. Compose the
   envelope there, then adapt it at the existing .NET boundary while retaining
   legacy traversal access for current runtime consumers. This preserves
   candidate and provenance details without re-resolving.
2. **Construct only in .NET.** This avoids a TypeScript wire-contract change,
   but the current .NET traversal omits some candidate disposition and
   resolution-policy detail; reconstructing those would lose or invent
   resolver evidence.

## Constraints and implementation calls

- Keep the current resolver ordering, target selection, fact filtering,
  field-owner routing, authorization, snapshot binding, and citation handling.
- Represent missing facts distinctly from exact zero values. Derive
  completeness from matched/returned targets and facts; do not imply that
  unresolved business relationships were disproven.
- Do not add candidate or entity caps. If a current technical bound is found,
  report partial completeness with totals and continuation state.
- The TypeScript envelope should reference existing fact evidence rather than
  copy values and provenance into a second payload. The .NET adapter should
  preserve the envelope and maintain current traversal consumers.
- Add focused resolver/adapter tests, including alias normalization,
  ambiguity, zero versus absent facts, multiple Materials/plants, structural
  children, and evidence/snapshot/authorization preservation.
- Update the existing Windchill-SAP relationship guide; do not rewrite broader
  architecture documentation.

## Success

The current Windchill-SAP flow populates the shared envelope, the canonical
relationship ID and policy basis remain separate from record-resolution
evidence, existing narrow flows are unchanged, and focused tests validate both
the envelope and existing resolver/traversal behavior.
