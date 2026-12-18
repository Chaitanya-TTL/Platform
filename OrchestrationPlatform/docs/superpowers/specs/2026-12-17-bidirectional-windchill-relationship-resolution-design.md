# Bidirectional Windchill Relationship Resolution

## Intent

Allow the Copilot to identify related records in either direction for the Windchill-SAP, Windchill-Configit, and Windchill-Codebeamer relationships. A user who starts with either endpoint should be able to get the evidenced counterpart and its requested facts.

## Why

The accepted investigation graph already has pair-specific relationship evidence and supports inverse traversal. The factual retrieval path, however, selects Windchill as the starting endpoint; the Configit and Codebeamer fact-scope resolvers return candidate scopes rather than verified pair matches. This prevents a target-system identifier from consistently resolving back to its Windchill Part.

## Goals

- Support source-rooted and target-rooted factual queries for all three Windchill pairs.
- Reuse the universal relationship engine's existing pair-specific field rules and accepted graph evidence:
  - SAP: ESI material number and approved shared identity fields.
  - Configit: PLM component references and governed product-context identifiers.
  - Codebeamer: OSLC trace links and explicit reference fields.
- Include the related endpoint's requested facts only when the relationship is resolved from source-authoritative evidence in the accepted snapshot.
- Return every evidenced match when several exist, clearly identifying that there are multiple matches.
- Preserve relationship direction, endpoint values, evidence paths, citations, and existing answer provenance.

## Non-goals

- Do not add or persist new relationship mappings.
- Do not make live source-system or model/API calls as part of reverse resolution.
- Do not add generic transitive closure, infer equality from a typed relationship, or report a path through Windchill as a direct relationship between other systems.
- Do not use names, titles, candidate presence, or same-investigation co-occurrence as relationship evidence.
- Do not change the canonical direction or meaning of the existing relationship rules.

## Approaches

1. **Shared relationship engine and factual retrieval (selected).** Reuse the existing pair-specific evidence rules and resolved graph edges; make endpoint selection symmetric in the factual retrieval path and include evidence-backed facts for the opposite endpoint. This keeps mapping semantics in one place and avoids diverging reverse implementations.
2. **Separate reverse logic in each pair-specific fact-scope resolver.** This would duplicate matching and evidence rules alongside the universal relationship engine, increasing the chance that forward and reverse results disagree.

Generic graph inversion without pair-specific evidence was rejected because it could turn unsupported or merely candidate relationships into asserted links.

## Proposed behavior

- Given a Windchill Part identifier, resolve its SAP Material, Configit record, and/or Codebeamer Requirement using the existing relationship rules and accepted evidence.
- Given a SAP Material, Configit record, or Codebeamer Requirement identifier, resolve the related Windchill Part by traversing the corresponding validated relationship in reverse.
- When a request is scoped to one pair, do not mix facts from other applications or unrelated candidates.
- When there are multiple evidenced Windchill Parts for a target identifier, return all of them and state that multiple matches were found; do not rank, silently choose, or cap them.
- If an endpoint, field value, or accepted relationship evidence is missing or invalid, return unresolved rather than guessing.
- A reverse traversal changes how the relationship is followed, not its semantics: it does not imply equality or create a direct relationship to a third application.
- Select the pair from the application and entity kind identified by the query plan, not from ID shape alone. If the starting application is not known or resolves to multiple entities, do not guess.
- Use the matching semantics already implemented by each approved field rule (trimmed exact values where specified); do not add case folding, fuzzy matching, or name/title matching to reverse lookup.
- Include the counterpart's facts only for fields requested by the query, together with the identity and relationship evidence needed to ground the answer. Do not include an unrelated full fact bundle.

## Design boundaries

- Resolve only against entities and evidence in the authorized, accepted investigation snapshot.
- Keep each pair's approved field wiring and evidence validation authoritative; do not implement a shared field-name heuristic across applications.
- Use the graph's canonical relationship and inverse semantics when presenting direction.
- Preserve distinct matches and their provenance through fact selection and answer synthesis.
- Keep broad response-synthesis behavior outside this change unless required to expose the already-resolved counterpart and its requested facts.

## Validation

- Test both endpoint directions for SAP, Configit, and Codebeamer.
- Verify returned counterparts are linked by the correct pair rule and retain source/target evidence and citations.
- Verify multiple evidenced matches are all returned and represented as multiple.
- Verify absent, mismatched, non-authoritative, or unaccepted evidence produces no reverse link.
- Verify target-rooted selection adds facts only from its evidenced Windchill counterpart(s).
- Verify a missing edge prevents the result and that no transitive equality or direct outer-system relationship is emitted.
- Run the focused relationship suites. The current frontend-wide suite has 19 failing tests across 15 files; there is no pre-change full-suite run to establish a baseline, so those failures must not be attributed to this work without evidence.

## Decisions

- The user selected existing pair field wiring plus source-authoritative evidence as the match authority.
- The user selected the shared relationship engine and factual retrieval path rather than separate reverse matchers.
- The user selected returning all evidenced matches when a target identifier maps to multiple Windchill Parts.
- The application-qualified endpoint in the query determines the pair; ambiguous endpoint selection is unresolved rather than guessed.
- Reverse matching retains each pair rule's current value normalization and exactness; no new matching semantics are added.
- Fact retrieval returns requested counterpart facts and minimal identity/provenance evidence, not all available facts.

## Builder discretion

- Choose the smallest compatible changes to query-plan selection, factual retrieval, and evidence contracts needed to expose both directions.
- Keep the three pair-specific mapping rules explicit and independently testable.
- Do not change resolver semantics outside the three Windchill pairs.
