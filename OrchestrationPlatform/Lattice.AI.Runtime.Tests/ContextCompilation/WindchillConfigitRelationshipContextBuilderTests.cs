using System.Text.Json;
using Lattice.AI.Runtime.ContextCompilation;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;

namespace Lattice.AI.Runtime.Tests.ContextCompilation;

public sealed class WindchillConfigitRelationshipContextBuilderTests
{
    [Fact]
    public void Build_IncludesOnlyBoundAuthoritativeCandidateFactsAndMarksMissingFields()
    {
        var (context, workload) = Fixture();
        var builder = new WindchillConfigitRelationshipContextBuilder();

        var relationshipContext = Assert.IsType<WindchillConfigitRelationshipContextBlock>(
            builder.Build(workload, context));

        Assert.Equal("assumed", relationshipContext.Resolution.ResolutionState);
        Assert.Equal(["0000003874"], relationshipContext.Resolution.TargetEntityIds);
        Assert.Equal(
            ["configit.rule.expression", "configit.rule.description"],
            relationshipContext.RequestedFactFieldIds);
        Assert.Equal(
            ["configit.rule.description"],
            relationshipContext.MissingRequestedFactFieldIds);
        Assert.Equal("partial", relationshipContext.FactCoverage);
        Assert.Equal(
            ["configit-expression", "configit-identity"],
            relationshipContext.Facts.Select(fact => fact.FactId));
        Assert.Empty(relationshipContext.Mappings);
    }

    [Fact]
    public void Build_IncludesVerifiedMappingsAndOnlyRequestedWindchillCounterpartFacts()
    {
        var (context, _) = Fixture();
        var mapping = Mapping("windchill-part-1", "0000003874");
        var sourceFact = Fact(
            "windchill-number",
            "windchill-part-1",
            "windchill.part.number",
            "0000003874",
            EngineeringFactAuthority.SourceAuthoritative,
            "windchill") with
        {
            EvidenceIds = ["windchill-evidence"],
            CitationIds = ["windchill-citation"]
        };
        var unrequestedSourceFact = Fact(
            "windchill-state",
            "windchill-part-1",
            "windchill.part.state",
            "Released",
            EngineeringFactAuthority.SourceAuthoritative,
            "windchill");
        var verifiedContext = context with
        {
            EngineeringFacts =
            [
                .. context.EngineeringFacts.Select(fact =>
                    fact.FactId == "configit-identity"
                        ? fact with
                        {
                            ExactSourceValue = JsonDocument.Parse("\"0000003874\"").RootElement.Clone(),
                            EvidenceIds = ["configit-evidence"],
                            CitationIds = ["configit-citation"]
                        }
                        : fact.FactId == "windchill-number"
                            ? sourceFact
                        : fact),
                unrequestedSourceFact
            ],
            Sources = MappingSources(mapping),
            WindchillConfigitRelationshipMappings = [mapping],
            WindchillConfigitRelationshipResolution =
                context.WindchillConfigitRelationshipResolution! with
                {
                    ResolutionState = "resolved",
                    TargetEntityIds = ["0000003874"]
                }
        };
        var workload = new QuestionWorkloadPlan(
            [QuestionWorkloadCategory.ExactStructuredFact],
            [
                "windchill.part.identity",
                "windchill.part.number",
                "configit.rule.identity",
                "configit.rule.expression"
            ],
            ["windchill", "configit"],
            [],
            [],
            false);

        var relationshipContext = Assert.IsType<WindchillConfigitRelationshipContextBlock>(
            new WindchillConfigitRelationshipContextBuilder().Build(workload, verifiedContext));

        Assert.Equal("resolved", relationshipContext.Resolution.ResolutionState);
        Assert.Equal([mapping], relationshipContext.Mappings);
        Assert.Equal(["windchill-number"], relationshipContext.Facts
            .Where(fact => fact.SourceApplication == "windchill")
            .Select(fact => fact.FactId));
        Assert.Contains(relationshipContext.Facts, fact => fact.FactId == "configit-expression");
        Assert.DoesNotContain(relationshipContext.Facts, fact => fact.FactId == "windchill-state");
        Assert.Equal(
            ["configit.rule.expression", "windchill.part.number"],
            relationshipContext.RequestedFactFieldIds);
        Assert.Equal(["configit-evidence", "windchill-evidence"], relationshipContext.Mappings
            .SelectMany(item => item.EvidenceIds).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Build_PreservesEveryMappingWhenResolutionIsAmbiguous()
    {
        var (context, _) = Fixture();
        var firstMapping = Mapping("windchill-part-1", "0000003874");
        var secondMapping = Mapping("windchill-part-1", "0000003875") with
        {
            MappingId = "mapping-2",
            TargetEvidenceIds = ["configit-evidence-2"],
            TargetCitationIds = ["configit-citation-2"],
            EvidenceIds = ["windchill-evidence", "configit-evidence-2"],
            CitationIds = ["windchill-citation", "configit-citation-2"]
        };
        var sourceFact = Fact(
            "windchill-number",
            "windchill-part-1",
            "windchill.part.number",
            "0000003874",
            EngineeringFactAuthority.SourceAuthoritative,
            "windchill") with
        {
            EvidenceIds = ["windchill-evidence"],
            CitationIds = ["windchill-citation"]
        };
        var secondConfigitFact = Fact(
            "configit-expression-2",
            "0000003875",
            "configit.rule.expression",
            "if OTHER then enabled",
            EngineeringFactAuthority.SourceAuthoritative) with
        {
            EvidenceIds = ["configit-expression-evidence-2"],
            CitationIds = ["configit-expression-citation-2"]
        };
        var secondIdentityFact = Fact(
            "configit-identity-2",
            "0000003875",
            "configit.rule.identity",
            "0000003874",
            EngineeringFactAuthority.SourceAuthoritative,
            factRole: EngineeringFactRole.EntityIdentity) with
        {
            EvidenceIds = ["configit-evidence-2"],
            CitationIds = ["configit-citation-2"]
        };
        var mappings = new[] { firstMapping, secondMapping };
        var verifiedContext = context with
        {
            EngineeringFacts =
            [
                .. context.EngineeringFacts.Select(fact =>
                    fact.FactId == "configit-identity"
                        ? fact with
                        {
                            ExactSourceValue = JsonDocument.Parse("\"0000003874\"").RootElement.Clone(),
                            EvidenceIds = ["configit-evidence"],
                            CitationIds = ["configit-citation"]
                        }
                        : fact.FactId == "windchill-number"
                            ? sourceFact
                        : fact),
                secondIdentityFact,
                secondConfigitFact
            ],
            Sources = [.. MappingSources(firstMapping), .. MappingSources(secondMapping)],
            WindchillConfigitRelationshipMappings = mappings,
            WindchillConfigitRelationshipResolution =
                context.WindchillConfigitRelationshipResolution! with
                {
                    ResolutionState = "ambiguous",
                    TargetEntityIds = ["0000003874", "0000003875"],
                    CandidateEntityIds = ["0000003874", "0000003875"]
                }
        };
        var workload = new QuestionWorkloadPlan(
            [QuestionWorkloadCategory.ExactStructuredFact],
            [
                "windchill.part.identity",
                "windchill.part.number",
                "configit.rule.identity",
                "configit.rule.expression"
            ],
            ["windchill", "configit"],
            [],
            [],
            false);

        var relationshipContext = Assert.IsType<WindchillConfigitRelationshipContextBlock>(
            new WindchillConfigitRelationshipContextBuilder().Build(workload, verifiedContext));

        Assert.Equal("ambiguous", relationshipContext.Resolution.ResolutionState);
        Assert.Equal(["mapping-1", "mapping-2"], relationshipContext.Mappings
            .Select(mapping => mapping.MappingId));
        Assert.Equal(
            ["0000003874", "0000003875"],
            relationshipContext.Mappings.Select(mapping => mapping.TargetEntityId));
        Assert.Contains(relationshipContext.Facts, fact => fact.FactId == "windchill-number");
        Assert.Contains(relationshipContext.Facts, fact => fact.FactId == "configit-expression-2");
    }

    [Fact]
    public void Build_RejectsResolutionFromAnotherSnapshot()
    {
        var (context, workload) = Fixture();
        var staleContext = context with
        {
            WindchillConfigitRelationshipResolution =
                context.WindchillConfigitRelationshipResolution! with { SnapshotRevision = 2 }
        };

        Assert.Null(new WindchillConfigitRelationshipContextBuilder().Build(workload, staleContext));
    }

    [Fact]
    public void Build_DoesNotTreatUnrelatedDualApplicationFieldsAsRelationshipWorkload()
    {
        var (context, _) = Fixture();
        var unrelatedWorkload = new QuestionWorkloadPlan(
            [QuestionWorkloadCategory.ExactStructuredFact],
            ["windchill.part.number", "configit.rule.expression"],
            ["windchill", "configit"],
            [],
            [],
            false);
        var builder = new WindchillConfigitRelationshipContextBuilder();

        Assert.False(builder.HasSelectedRules(unrelatedWorkload));
        Assert.Null(builder.Build(unrelatedWorkload, context));
    }

    private static (ContextPackage Context, QuestionWorkloadPlan Workload) Fixture()
    {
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
            EngineeringFacts =
            [
                Fact(
                    "configit-expression",
                    "0000003874",
                    "configit.rule.expression",
                    "if FEATURE then enabled",
                    EngineeringFactAuthority.SourceAuthoritative),
                Fact(
                    "configit-identity",
                    "0000003874",
                    "configit.rule.identity",
                    "RULE-1",
                    EngineeringFactAuthority.SourceAuthoritative,
                    factRole: EngineeringFactRole.EntityIdentity),
                Fact(
                    "configit-derived",
                    "0000003874",
                    "configit.rule.expression",
                    "derived value",
                    EngineeringFactAuthority.BackendDerived),
                Fact(
                    "windchill-number",
                    "windchill-part-1",
                    "windchill.part.number",
                    "0000003874",
                    EngineeringFactAuthority.SourceAuthoritative,
                    "windchill")
            ],
            WindchillConfigitRelationshipResolution =
                new WindchillConfigitRelationshipResolutionEvidence(
                    "assumed",
                    ["0000003874"],
                    ["0000003874"],
                    "windchill-configit-v1",
                    "windchill-configit-relationship-resolver-v1")
                {
                    InvestigationId = "investigation-1",
                    SnapshotRevision = 1,
                    AuthorizationDecisionId = "decision-1",
                    RequestId = "request-1",
                    TraceId = "trace-1"
                }
        };
        var workload = new QuestionWorkloadPlan(
            [QuestionWorkloadCategory.ExactStructuredFact],
            [
                "windchill.part.identity",
                "configit.rule.identity",
                "configit.rule.expression",
                "configit.rule.description"
            ],
            ["windchill", "configit"],
            [],
            [],
            false);

        return (context, workload);
    }

    private static WindchillConfigitRelationshipMappingEvidence Mapping(
        string sourceEntityId,
        string targetEntityId) =>
        new(
            "mapping-1",
            "WC_CONFIGIT_PART_FACT_SCOPE",
            "ENGINEERING_PART_CONFIGURED_BY_WORK_ITEM",
            "windchill",
            sourceEntityId,
            "configit",
            targetEntityId,
            "trimmed-exact",
            "windchill.part.number",
            "configit.rule.identity",
            "0000003874",
            "0000003874",
            ["windchill-evidence"],
            ["configit-evidence"],
            ["windchill-citation"],
            ["configit-citation"],
            ["windchill-evidence", "configit-evidence"],
            ["windchill-citation", "configit-citation"],
            "windchill-configit-v1",
            "windchill-configit-relationship-resolver-v1")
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
        WindchillConfigitRelationshipMappingEvidence mapping) =>
        mapping.EvidenceIds.Select((evidenceId, index) =>
            new EvidenceSourceReference(
                evidenceId,
                "relationship-mapping",
                "windchill-configit",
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
        EngineeringFactAuthority authority,
        string source = "configit",
        EngineeringFactRole factRole = EngineeringFactRole.EntityAttribute) =>
        new(
            "1.0", factId, "investigation-1", 1, source, entityId,
            source == "configit" ? "configuration-rule" : "part",
            fieldId, fieldId, fieldId, factRole,
            JsonDocument.Parse(JsonSerializer.Serialize(value)).RootElement.Clone(),
            EngineeringFactValueType.Text, EngineeringFactValueType.Text, null, null, null, null, null, [],
            DateTimeOffset.Parse("2026-11-18T10:00:00Z"), null, null, null, null, null,
            EngineeringFactFreshness.Current, EngineeringFactCompleteness.Complete,
            EngineeringFactDerivationStatus.Raw, null, [], [$"evidence:{factId}"], [$"citation:{factId}"], true,
            authority,
            new EngineeringFactProvenance(source, $"{source}-provider", factId, "A",
                "execution-1", factId, null, DateTimeOffset.Parse("2026-11-18T10:00:00Z"),
                authority),
            "decision-1");
}
