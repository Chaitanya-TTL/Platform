# Windchill → Codebeamer Copilot wiring reference

## Relationship behavior

The approved WC→CB crosswalk is field wiring, not a value-equality join:

- Windchill Part fields: `windchill.part.identity`,
  `windchill.part.native-id`, and `windchill.part.number`.
- Codebeamer Requirement fields: `requirement.native-id`,
  `requirement.title`, `requirement.status`, `requirement.description`, and
  the 14 `codebeamer.requirement.*` fields in the relationship catalog.

When a relationship question selects an authoritative Windchill Part, include
every authoritative Codebeamer Requirement candidate already supplied by the
accepted investigation snapshot. Mark this scope `assumed`; do not require or
compare URIs, join Windchill and Codebeamer native IDs, or create a synthetic
relationship mapping. Do not rank, cap, filter, merge conflicting values, or
drop candidates. Each reported value still needs its own Codebeamer source
evidence, citations, and snapshot/authorization binding.

The full crosswalk field set and both applications identify this pair-specific
workload. An unrelated two-application question must not trigger the expanded
Requirement retrieval. The relationship is unresolved only when no
authoritative Windchill Part is selected or no authoritative Requirement
candidates are supplied; missing URI values do not make it unresolved.

## Pair-specific flow

1. Plan the relationship question and select the Windchill Part using the
   finalized identity fields.
2. Resolve the candidate scope from authoritative Windchill Part and
   Codebeamer Requirement entities already in the accepted snapshot.
3. Retrieve all requested crosswalk facts for every supplied Requirement
   candidate, retaining exact values and each fact's own provenance.
4. Bind the assumed scope to the investigation, snapshot, authorization,
   request, and trace in .NET. URI matching and relationship-map evidence are
   not prerequisites.
5. Keep answer-v2 shape and evidence requirements; do not turn candidate
   inclusion, source passages, or application participation into graph edges.

This remains a pair-specific pipeline following WC→SAP's integration
boundaries; it does not depend on universal/legacy relationship machinery.

## Validation status

- Current focused Codebeamer projection/adapter/frontend checks: 42/42 passed.
- Current focused .NET checks: 228/228 passed.
- Frontend `tsc --noEmit` is blocked by existing errors in unrelated
  application-inventory, factual-router/composer, and retrieval-test files.
- A live replay of the refreshed field-wired behavior returned all four supplied
  Requirement IDs and titles in 18,102 ms (one HTTP 200 sample). This confirms
  the projection and answer path for that prompt, not a general sub-20-second
  guarantee or a URI-verified relationship.
- The answer-support panel displayed the facts but not source excerpts or
  citation identifiers; end-to-end citation presentation remains unverified.
  The repeated Requirement ID values represent separate `requirementId` and
  `externalKey` candidates and were not merged.
- The earlier replay section records the superseded URI-gated behavior; the
  latest field-wired result is documented in the post-refresh section of the
  [test log](./windchill-codebeamer-copilot-test-log.md).

Regression commands:

```powershell
npm --prefix OrchestrationPlatform\frontend test -- features\lattice-next\copilot\factual-retrieval\windchill-codebeamer-relationship-resolver.test.ts features\lattice-next\copilot\factual-retrieval\structured-fact-projection.test.ts
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~QuestionPlanningTests|FullyQualifiedName~WindchillCodebeamerRelationshipCatalogTests|FullyQualifiedName~WindchillCodebeamerRelationshipContextBuilderTests|FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~ApplicationAnswerPackBuilderTests|FullyQualifiedName~ImpactAnswerServiceTests"
```

The historical URI-gated replay results are in
[windchill-codebeamer-copilot-test-log.md](./windchill-codebeamer-copilot-test-log.md);
they are not evidence for the current field-wired behavior.
