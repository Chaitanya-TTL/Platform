# Windchill–Codebeamer Copilot Pipeline Design

## Intent

Enable Copilot to answer questions about Codebeamer Requirements in a selected
Windchill Part investigation, using the proven WC→SAP integration sequence:
plan the query, resolve the source and candidate scope, retrieve requested
facts, preserve each fact's own provenance, and validate the answer. The goal
is grounded answers without unrelated broad retrieval, with end-to-end response
time below 20 seconds.

## Goals

- Select a Windchill Part using the finalized factual-registry fields:
  `windchill.part.identity`, `windchill.part.native-id`, and
  `windchill.part.number`.
- Use the finalized field crosswalk: Windchill
  `windchill.part.identity`, `.native-id`, and `.number` with the 18
  Codebeamer Requirement fields in the relationship catalog.
- Once an authoritative Windchill Part is selected, include every
  authoritative Codebeamer Requirement candidate supplied by the accepted
  investigation snapshot. This is the approved field-wiring assumption, not a
  URI-based or native-ID-equality join.
- Preserve every supplied candidate and requested fact, including conflicting
  values as separate facts with their original evidence and citations.
- Keep URI values available as ordinary source facts when requested, but never
  use them to select, reject, or rank Requirement candidates.

## Non-goals

- Do not reuse the universal/legacy relationship engine or its enrichment path.
- Do not equate Windchill Part IDs with Codebeamer Requirement IDs.
- Do not infer associations from URI values, cross-system native-ID equality,
  co-occurrence, selected/presentation roles, or names.
- Do not apply WC→SAP fuzzy matching to this pair.
- Do not change the WC→SAP pipeline or other application-pair behavior.
- Do not expand Requirements for unrelated dual-application workloads.

## Relationship contract

- `ENGINEERING_PART_GOVERNED_BY_REQUIREMENT` identifies the pair-specific
  planning scope only; no graph relationship is asserted or emitted.
- The relationship basis is `approved-field-wiring`; no pairwise URI mapping
  evidence is generated.
- The `assumed` resolution contains all supplied authoritative Requirement
  candidate IDs when an authoritative Windchill Part is selected.
- For multiple selected Parts, the shared candidate set does not establish
  which Requirement belongs to which Part; synthesis must disclose this.
- If no Part is selected or no Requirement candidates are supplied, report
  the scope unresolved. Missing or conflicting URI values do not remove a
  candidate.
- Preserve source facts, exact values, provenance, and citations individually;
  the assumption does not replace factual evidence for Requirement attributes.

## Architecture

Implement a pair-specific WC→CB pipeline by following WC→SAP's integration
boundaries, not by copying its relationship semantics:

1. Extend question planning with the finalized Windchill and Codebeamer field
   crosswalk for WC→CB relationship questions.
2. Add a dedicated WC→CB resolver that selects the authoritative Windchill
   Part and includes all authoritative Requirement candidates supplied in the
   accepted snapshot without URI comparison.
3. Add a query-scoped factual retrieval branch that retrieves requested
   crosswalk facts for every candidate while avoiding unrelated dual-app
   expansion.
4. Add pair-specific .NET context and answer-validation wiring that binds the
   assumed scope and retains fact-level evidence separately.
5. Add focused automated tests and live replays; measure the complete Copilot
   request against the under-20-second target without adding a timeout.

## References

- `docs/windchill-sap-copilot-wiring-reference.md`
- `docs/windchill-sap-relationship-guide.md`
- `docs/windchill-sap-copilot-test-log.md`
- `OrchestrationPlatform/frontend/features/lattice-next/contracts/factual-field-registry.v1.json`
