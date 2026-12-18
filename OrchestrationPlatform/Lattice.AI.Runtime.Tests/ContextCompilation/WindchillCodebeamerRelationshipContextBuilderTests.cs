using System.Text.Json;
using Lattice.AI.Runtime.ContextCompilation;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;

namespace Lattice.AI.Runtime.Tests.ContextCompilation;

public sealed class WindchillCodebeamerRelationshipContextBuilderTests
{
    private static readonly string[] RelationshipFieldIds =
    [
        "windchill.part.identity",
        "codebeamer.requirement.requirement-id",
        "requirement.native-id",
        "requirement.title"
    ];

    [Fact]
    public void Build_IncludesSuppliedRequirementFactsWithoutUriMappings()
    {
        var (context, workload) = Fixture();

        var relationshipContext = Assert.IsType<WindchillCodebeamerRelationshipContextBlock>(
            new WindchillCodebeamerRelationshipContextBuilder().Build(workload, context));

        Assert.Equal("assumed", relationshipContext.Resolution.ResolutionState);
        Assert.Equal(["REQ-123", "REQ-456"], relationshipContext.Resolution.TargetEntityIds);
        Assert.Empty(relationshipContext.Mappings);
        Assert.Equal(
            ["cb-title-123", "cb-title-456"],
            relationshipContext.Facts.Select(fact => fact.FactId));
        Assert.Equal("partial", relationshipContext.FactCoverage);
    }

    [Fact]
    public void Build_IncludesVerifiedMappingsAndRequestedWindchillFactsForTargetRootedQueries()
    {
        var (context, _) = Fixture();
        var sourceFact = Fact(
            "windchill-number",
            "part-1",
            "windchill.part.number",
            "REQ-123",
            "windchill") with
        {
            EvidenceIds = ["windchill-evidence"],
            CitationIds = ["windchill-citation"]
        };
        var targetIdentityFact = Fact(
            "cb-native-id-123",
            "REQ-123",
            "requirement.native-id",
            "REQ-123") with
        {
            EvidenceIds = ["codebeamer-evidence"],
            CitationIds = ["codebeamer-citation"]
        };
        var firstMapping = Mapping("part-1", "REQ-123");
        var secondMapping = Mapping("part-1", "REQ-456") with
        {
            MappingId = "mapping-2",
            TargetValue = "REQ-123",
            TargetEvidenceIds = ["codebeamer-evidence-2"],
            TargetCitationIds = ["codebeamer-citation-2"],
            EvidenceIds = ["windchill-evidence", "codebeamer-evidence-2"],
            CitationIds = ["windchill-citation", "codebeamer-citation-2"]
        };
        var targetIdentityFact2 = Fact(
            "cb-native-id-456",
            "REQ-456",
            "requirement.native-id",
            "REQ-123") with
        {
            EvidenceIds = ["codebeamer-evidence-2"],
            CitationIds = ["codebeamer-citation-2"]
        };
        var mappings = new[] { firstMapping, secondMapping };
        var verifiedContext = context with
        {
            FactEvidenceSnapshotRevision = 1,
            EngineeringFacts =
            [
                .. context.EngineeringFacts,
                sourceFact,
                Fact(
                    "windchill-state",
                    "part-1",
                    "windchill.part.state",
                    "Released",
                    "windchill"),
                targetIdentityFact,
                targetIdentityFact2
            ],
            Sources = [.. MappingSources(firstMapping), .. MappingSources(secondMapping)],
            WindchillCodebeamerRelationshipMappings = mappings,
            WindchillCodebeamerRelationshipResolution =
                context.WindchillCodebeamerRelationshipResolution! with
                {
                    ResolutionState = "ambiguous",
                    TargetEntityIds = ["REQ-123", "REQ-456"],
                    CandidateEntityIds = ["REQ-123", "REQ-456"]
                }
        };
        var workload = new QuestionWorkloadPlan(
            [QuestionWorkloadCategory.ExactStructuredFact],
            [.. RelationshipFieldIds, "windchill.part.number"],
            ["windchill", "codebeamer"],
            [],
            [],
            false);

        var relationshipContext = Assert.IsType<WindchillCodebeamerRelationshipContextBlock>(
            new WindchillCodebeamerRelationshipContextBuilder().Build(workload, verifiedContext));

        Assert.Equal("ambiguous", relationshipContext.Resolution.ResolutionState);
        Assert.Equal(["mapping-1", "mapping-2"], relationshipContext.Mappings
            .Select(mapping => mapping.MappingId));
        Assert.Contains(relationshipContext.Facts, fact => fact.FactId == "windchill-number");
        Assert.Contains(relationshipContext.Facts, fact => fact.FactId == "cb-title-123");
        Assert.DoesNotContain(relationshipContext.Facts, fact => fact.FactId == "windchill-state");
        var returnedMapping = Assert.Single(
            relationshipContext.Mappings,
            mapping => mapping.TargetEntityId == "REQ-123");
        Assert.Equal(("windchill", "part-1", "codebeamer", "REQ-123"),
            (returnedMapping.SourceApplication, returnedMapping.SourceEntityId,
                returnedMapping.TargetApplication, returnedMapping.TargetEntityId));
        Assert.Equal(["windchill-evidence"], returnedMapping.SourceEvidenceIds);
        Assert.Equal(["codebeamer-evidence"], returnedMapping.TargetEvidenceIds);
    }

    [Fact]
    public void Build_ExcludesFactsOutsideAssumedCandidateSetAndNonAuthoritativeFacts()
    {
        var (context, workload) = Fixture();
        var unrelated = Fact("cb-unrelated", "REQ-789", "requirement.title", "Other title");
        var derived = Fact("cb-derived", "REQ-123", "requirement.title", "Derived title") with
        {
            SourceAuthority = EngineeringFactAuthority.BackendDerived
        };
        var updatedContext = context with
        {
            EngineeringFacts = [.. context.EngineeringFacts, unrelated, derived]
        };

        var relationshipContext = Assert.IsType<WindchillCodebeamerRelationshipContextBlock>(
            new WindchillCodebeamerRelationshipContextBuilder().Build(workload, updatedContext));

        Assert.Equal(
            ["cb-title-123", "cb-title-456"],
            relationshipContext.Facts.Select(fact => fact.FactId));
    }

    [Fact]
    public void Build_DoesNotIncludeRequirementFactsWhenResolutionIsUnresolved()
    {
        var (context, workload) = Fixture();
        var unresolvedContext = context with
        {
            WindchillCodebeamerRelationshipResolution =
                context.WindchillCodebeamerRelationshipResolution! with
                {
                    ResolutionState = "unresolved",
                    TargetEntityIds = [],
                    CandidateEntityIds = ["REQ-123", "REQ-456"]
                }
        };

        var relationshipContext = Assert.IsType<WindchillCodebeamerRelationshipContextBlock>(
            new WindchillCodebeamerRelationshipContextBuilder().Build(workload, unresolvedContext));

        Assert.Empty(relationshipContext.Facts);
        Assert.Equal("partial", relationshipContext.FactCoverage);
    }

    [Fact]
    public void Build_DoesNotTreatUnrelatedDualApplicationFieldsAsRelationshipWorkload()
    {
        var (context, _) = Fixture();
        var unrelatedWorkload = new QuestionWorkloadPlan(
            [QuestionWorkloadCategory.ExactStructuredFact],
            ["windchill.part.number", "codebeamer.requirement.priority"],
            ["windchill", "codebeamer"],
            [],
            [],
            false);
        var builder = new WindchillCodebeamerRelationshipContextBuilder();

        Assert.False(builder.HasSelectedRules(unrelatedWorkload));
        Assert.Null(builder.Build(unrelatedWorkload, context));
    }

    private static (ContextPackage Context, QuestionWorkloadPlan Workload) Fixture()
    {
        var facts = new[]
        {
            Fact("cb-title-123", "REQ-123", "requirement.title", "Pump seal requirements"),
            Fact("cb-title-456", "REQ-456", "requirement.title", "Pump housing requirements")
        };
        var resolution = new WindchillCodebeamerRelationshipResolutionEvidence(
            "assumed",
            ["REQ-123", "REQ-456"],
            ["REQ-123", "REQ-456"],
            "windchill-codebeamer-v2",
            "windchill-codebeamer-relationship-resolver-v2")
        {
            InvestigationId = "investigation-1",
            SnapshotRevision = 1,
            AuthorizationDecisionId = "decision-1",
            RequestId = "request-1",
            TraceId = "trace-1"
        };
        var context = new ContextPackage(
            new RuntimeRequestContext("request-1", "trace-1", "parent-1", "conversation-1"),
            "investigation-1",
            "package-1",
            "context-v3",
            "compiler-v3",
            "decision-1",
            null,
            new ImpactScope(new HashSet<string>(StringComparer.Ordinal), 3, new HashSet<string>(StringComparer.Ordinal), null),
            [],
            [],
            [])
        {
            FactEvidenceSnapshotRevision = 1,
            EngineeringFacts = facts,
            WindchillCodebeamerRelationshipMappings = [],
            WindchillCodebeamerRelationshipResolution = resolution
        };
        var workload = new QuestionWorkloadPlan(
            [QuestionWorkloadCategory.ExactStructuredFact],
            RelationshipFieldIds,
            ["windchill", "codebeamer"],
            [],
            [],
            false);

        return (context, workload);
    }

    private static WindchillCodebeamerRelationshipMappingEvidence Mapping(
        string sourceEntityId,
        string targetEntityId) =>
        new(
            "mapping-1",
            "WC_CODEBEAMER_PART_REQUIREMENT",
            "ENGINEERING_PART_GOVERNED_BY_REQUIREMENT",
            "windchill",
            sourceEntityId,
            "codebeamer",
            targetEntityId,
            "trimmed-exact",
            "windchill.part.number",
            "requirement.native-id",
            "REQ-123",
            "REQ-123",
            ["windchill-evidence"],
            ["codebeamer-evidence"],
            ["windchill-citation"],
            ["codebeamer-citation"],
            ["windchill-evidence", "codebeamer-evidence"],
            ["windchill-citation", "codebeamer-citation"],
            "windchill-codebeamer-v2",
            "windchill-codebeamer-relationship-resolver-v2")
        {
            InvestigationId = "investigation-1",
            SnapshotRevision = 1,
            SourceVersion = "source-v1",
            OntologyVersion = "ontology-v1",
            AuthorizationDecisionId = "decision-1",
            RequestId = "request-1",
            TraceId = "trace-1"
        };

    private static IReadOnlyList<EvidenceSourceReference> MappingSources(
        WindchillCodebeamerRelationshipMappingEvidence mapping) =>
        mapping.EvidenceIds.Select((evidenceId, index) =>
            new EvidenceSourceReference(
                evidenceId,
                "relationship-mapping",
                "windchill-codebeamer",
                mapping.MappingId,
                null,
                null,
                null,
                "mapping-provenance",
                "decision-1",
                mapping.CitationIds[index])).ToArray();

    private static EngineeringFactEvidence Fact(
        string factId,
        string entityId,
        string fieldId,
        string value,
        string source = "codebeamer") =>
        new(
            "1.0", factId, "investigation-1", 1, source, entityId,
            source == "codebeamer" ? "requirement" : "part",
            fieldId, fieldId, fieldId, EngineeringFactRole.EntityAttribute,
            JsonDocument.Parse(JsonSerializer.Serialize(value)).RootElement.Clone(),
            EngineeringFactValueType.Text, EngineeringFactValueType.Text, null, null, null, null, null, [],
            DateTimeOffset.Parse("2026-11-18T10:00:00Z"), null, null, null, null, null,
            EngineeringFactFreshness.Current, EngineeringFactCompleteness.Complete,
            EngineeringFactDerivationStatus.Raw, null, [], [$"evidence:{factId}"], [$"citation:{factId}"], true,
            EngineeringFactAuthority.SourceAuthoritative,
            new EngineeringFactProvenance(source, $"{source}-provider", factId, "A",
                "execution-1", factId, null, DateTimeOffset.Parse("2026-11-18T10:00:00Z"),
                EngineeringFactAuthority.SourceAuthoritative),
            "decision-1");
}
