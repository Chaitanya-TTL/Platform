using Lattice.AI.Runtime.ContextCompilation;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Relationships;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;
using Lattice.AI.Runtime.Relationships;

namespace Lattice.AI.Runtime.Tests.ContextCompilation;

public sealed class CrossApplicationRelationshipPathBuilderTests
{
    [Theory]
    [InlineData("configit", "sap")]
    [InlineData("configit", "codebeamer")]
    [InlineData("sap", "codebeamer")]
    [InlineData("sap", "configit")]
    [InlineData("codebeamer", "configit")]
    [InlineData("codebeamer", "sap")]
    public void Build_ComposesBothRequestedDirectionsThroughWindchill(
        string sourceApplication,
        string targetApplication)
    {
        var context = CreateContext(
            sourceApplication,
            targetApplication,
            [("wc-1", "source-1", "source-evidence", "source-citation")],
            [("wc-1", "target-1", "target-evidence", "target-citation")]);

        var path = Assert.Single(new CrossApplicationRelationshipPathBuilder().Build(
            Workload(sourceApplication, targetApplication),
            context));

        Assert.Equal(sourceApplication, path.SourceApplication);
        Assert.Equal("source-1", path.SourceEntityId);
        Assert.Equal(targetApplication, path.TargetApplication);
        Assert.Equal("target-1", path.TargetEntityId);
        Assert.Equal("wc-1", path.WindchillEntityId);
        Assert.Equal(2, path.Steps.Count);
        Assert.Equal("reverse", path.Steps[0].Direction);
        Assert.Equal("forward", path.Steps[1].Direction);
        Assert.Equal(["source-evidence"], path.Steps[0].EvidenceIds);
        Assert.Equal(["source-citation"], path.Steps[0].CitationIds);
        Assert.Equal(["target-evidence"], path.Steps[1].EvidenceIds);
        Assert.Equal(["target-citation"], path.Steps[1].CitationIds);
    }

    [Fact]
    public void Build_EmitsEveryVerifiedMatchingCombinationWithoutPromotingCandidates()
    {
        var context = CreateContext(
            "configit",
            "sap",
            [
                ("wc-1", "configit-1", "configit-evidence-1", "configit-citation-1"),
                ("wc-1", "configit-2", "configit-evidence-2", "configit-citation-2"),
                ("wc-2", "configit-3", "configit-evidence-3", "configit-citation-3")
            ],
            [
                ("wc-1", "sap-1", "sap-evidence-1", "sap-citation-1"),
                ("wc-1", "sap-2", "sap-evidence-2", "sap-citation-2")
            ],
            unresolvedConfigitCandidates: ["configit-candidate"]);

        var paths = new CrossApplicationRelationshipPathBuilder().Build(
            Workload("configit", "sap"),
            context);

        Assert.Equal(4, paths.Count);
        Assert.All(paths, path => Assert.Equal("wc-1", path.WindchillEntityId));
        Assert.DoesNotContain(paths, path => path.SourceEntityId == "configit-candidate");
    }

    [Theory]
    [InlineData("ambiguous", 0)]
    [InlineData("resolved", 1)]
    public void Build_ComposesOnlyResolvedSapRules(string resolutionStatus, int expectedPathCount)
    {
        var context = CreateContext(
            "configit",
            "sap",
            [("wc-1", "configit-1", "configit-evidence", "configit-citation")],
            [("wc-1", "sap-1", "sap-evidence", "sap-citation")]);
        var sapContext = context.RelationshipContext!;
        context = context with
        {
            RelationshipContext = sapContext with
            {
                Rules = sapContext.Rules
                    .Select(rule => rule with { ResolutionStatus = resolutionStatus })
                    .ToArray()
            }
        };

        var paths = new CrossApplicationRelationshipPathBuilder().Build(
            Workload("configit", "sap"),
            context);

        Assert.Equal(expectedPathCount, paths.Count);
    }

    [Theory]
    [InlineData("different-anchor", false)]
    [InlineData("same-anchor", true)]
    [InlineData("same-anchor", false)]
    public void Build_RequiresBothMappingsToShareWindchillAndSnapshotBinding(
        string anchorMode,
        bool sameSnapshot)
    {
        var targetAnchor = anchorMode == "same-anchor" ? "wc-1" : "wc-2";
        var context = CreateContext(
            "configit",
            "codebeamer",
            [("wc-1", "configit-1", "configit-evidence", "configit-citation")],
            [(
                targetAnchor,
                "codebeamer-1",
                "codebeamer-evidence",
                "codebeamer-citation")],
            targetSnapshotRevision: sameSnapshot ? 7 : 8);

        var paths = new CrossApplicationRelationshipPathBuilder().Build(
            Workload("configit", "codebeamer"),
            context);

        Assert.Equal(anchorMode == "same-anchor" && sameSnapshot, paths.Count == 1);
    }

    [Fact]
    public void Build_RequiresBothMappingsToShareInvestigationBinding()
    {
        var context = CreateContext(
            "configit",
            "codebeamer",
            [("wc-1", "configit-1", "configit-evidence", "configit-citation")],
            [("wc-1", "codebeamer-1", "codebeamer-evidence", "codebeamer-citation")]);
        var codebeamerContext = context.WindchillCodebeamerRelationshipContext!;
        context = context with
        {
            WindchillCodebeamerRelationshipContext = codebeamerContext with
            {
                Mappings =
                [
                    codebeamerContext.Mappings.Single() with
                    {
                        InvestigationId = "other-investigation"
                    }
                ]
            }
        };

        Assert.Empty(new CrossApplicationRelationshipPathBuilder().Build(
            Workload("configit", "codebeamer"),
            context));
    }

    [Fact]
    public void Build_DoesNotComposeWhenOneValidatedMappingIsMissing()
    {
        var context = CreateContext(
            "sap",
            "codebeamer",
            [("wc-1", "material-1", "sap-evidence", "sap-citation")],
            []);

        Assert.Empty(new CrossApplicationRelationshipPathBuilder().Build(
            Workload("sap", "codebeamer"),
            context));
    }

    [Fact]
    public void Build_RequiresRelationshipTraversalAndExactlyTwoSupportedEndpoints()
    {
        var context = CreateContext(
            "configit",
            "sap",
            [("wc-1", "configit-1", "configit-evidence", "configit-citation")],
            [("wc-1", "sap-1", "sap-evidence", "sap-citation")]);

        Assert.Empty(new CrossApplicationRelationshipPathBuilder().Build(
            Workload("configit", "sap") with { RequiresRelationshipTraversal = false },
            context));
        Assert.Empty(new CrossApplicationRelationshipPathBuilder().Build(
            Workload("configit", "sap", "codebeamer"),
            context));
    }

    private static ContextPackage CreateContext(
        string sourceApplication,
        string targetApplication,
        (string Anchor, string Entity, string Evidence, string Citation)[] sourceMappings,
        (string Anchor, string Entity, string Evidence, string Citation)[] targetMappings,
        string[]? unresolvedConfigitCandidates = null,
        int targetSnapshotRevision = 7)
    {
        var sources = sourceMappings.Select(mapping =>
                new EvidenceSourceReference(
                    mapping.Evidence,
                    "relationship",
                    sourceApplication,
                    mapping.Entity,
                    null,
                    null,
                    null,
                    mapping.Citation,
                    "decision-1"))
            .Concat(targetMappings.Select(mapping =>
                new EvidenceSourceReference(
                    mapping.Evidence,
                    "relationship",
                    targetApplication,
                    mapping.Entity,
                    null,
                    null,
                    null,
                    mapping.Citation,
                    "decision-1")))
            .ToArray();
        var context = new ContextPackage(
            new RuntimeRequestContext("request-1", "trace-1", null, null),
            "investigation-1",
            "package-1",
            "context-v1",
            "compiler-v1",
            "decision-1",
            null,
            new ImpactScope(new HashSet<string>(), 1, new HashSet<string>(), null),
            [],
            sources,
            [])
        {
            FactEvidenceSnapshotRevision = 7
        };

        foreach (var application in new[] { sourceApplication, targetApplication })
        {
            context = application switch
            {
                "configit" => context with
                {
                    WindchillConfigitRelationshipContext = new WindchillConfigitRelationshipContextBlock(
                        "windchill-configit-v1",
                        ConfigitResolution(
                            (application == sourceApplication ? sourceMappings : targetMappings).Select(mapping => mapping.Entity),
                            unresolvedConfigitCandidates),
                        [],
                        "complete",
                        [],
                        [])
                    {
                        Mappings = (application == sourceApplication ? sourceMappings : targetMappings)
                            .Select((mapping, index) => ConfigitMapping(
                                mapping, application == targetApplication ? targetSnapshotRevision : 7, index))
                            .ToArray()
                    }
                },
                "codebeamer" => context with
                {
                    WindchillCodebeamerRelationshipContext = new WindchillCodebeamerRelationshipContextBlock(
                        "windchill-codebeamer-v2",
                        CodebeamerResolution(
                            (application == sourceApplication ? sourceMappings : targetMappings).Select(mapping => mapping.Entity)),
                        (application == sourceApplication ? sourceMappings : targetMappings)
                            .Select((mapping, index) => CodebeamerMapping(
                                mapping, application == targetApplication ? targetSnapshotRevision : 7, index))
                            .ToArray(),
                        [],
                        "complete",
                        [],
                        [])
                },
                "sap" => context with
                {
                    RelationshipContext = new WindchillSapRelationshipContextBlock(
                        "windchill-sap-v2",
                        (application == sourceApplication ? sourceMappings : targetMappings)
                            .Select((mapping, index) => new WindchillSapRelationshipRuleContext(
                                SapRule(),
                                "resolved",
                                [SapMapping(mapping,
                                    application == targetApplication ? targetSnapshotRevision : 7, index)],
                                []))
                            .ToArray())
                },
                _ => context
            };
        }

        return context;
    }

    private static WindchillConfigitRelationshipMappingEvidence ConfigitMapping(
        (string Anchor, string Entity, string Evidence, string Citation) mapping,
        int snapshotRevision,
        int index)
    {
        var evidenceIds = new[] { mapping.Evidence };
        var citationIds = new[] { mapping.Citation };
        return new WindchillConfigitRelationshipMappingEvidence(
            $"map-configit-{index}", "WC_CONFIGIT_PART_TO_RULE", "ENGINEERING_PART_CONFIGURED_BY_WORK_ITEM",
            "windchill", mapping.Anchor, "configit", mapping.Entity, "approved-field-wiring",
            "windchill.part.number", "configit.rule.identity", mapping.Anchor, mapping.Entity,
            evidenceIds, evidenceIds, citationIds, citationIds, evidenceIds, citationIds,
            "windchill-configit-v1", "resolver-v1")
        {
            InvestigationId = "investigation-1",
            SnapshotRevision = snapshotRevision,
            SourceVersion = "source-v1",
            OntologyVersion = "ontology-v1",
            AuthorizationDecisionId = "decision-1",
            RequestId = "request-1",
            TraceId = "trace-1"
        };
    }

    private static WindchillCodebeamerRelationshipMappingEvidence CodebeamerMapping(
        (string Anchor, string Entity, string Evidence, string Citation) mapping,
        int snapshotRevision,
        int index)
    {
        var evidenceIds = new[] { mapping.Evidence };
        var citationIds = new[] { mapping.Citation };
        return new WindchillCodebeamerRelationshipMappingEvidence(
            $"map-codebeamer-{index}", "WC_CODEBEAMER_PART_TO_REQUIREMENT",
            "ENGINEERING_PART_GOVERNED_BY_REQUIREMENT",
            "windchill", mapping.Anchor, "codebeamer", mapping.Entity, "approved-field-wiring",
            "windchill.part.number", "requirement.native-id", mapping.Anchor, mapping.Entity,
            evidenceIds, evidenceIds, citationIds, citationIds, evidenceIds, citationIds,
            "windchill-codebeamer-v2", "resolver-v1")
        {
            InvestigationId = "investigation-1",
            SnapshotRevision = snapshotRevision,
            SourceVersion = "source-v1",
            OntologyVersion = "ontology-v1",
            AuthorizationDecisionId = "decision-1",
            RequestId = "request-1",
            TraceId = "trace-1"
        };
    }

    private static WindchillSapRelationshipMappingEvidence SapMapping(
        (string Anchor, string Entity, string Evidence, string Citation) mapping,
        int snapshotRevision,
        int index)
    {
        var evidenceIds = new[] { mapping.Evidence };
        var citationIds = new[] { mapping.Citation };
        return new WindchillSapRelationshipMappingEvidence(
            $"map-sap-{index}", SapRule().RuleId, "windchill", mapping.Anchor, "sap", mapping.Entity,
            evidenceIds, citationIds,
            new EngineeringFactProvenance("windchill", "resolver", mapping.Anchor, "1",
                null, null, null, DateTimeOffset.UnixEpoch, EngineeringFactAuthority.SourceAuthoritative))
        {
            InvestigationId = "investigation-1",
            SnapshotRevision = snapshotRevision,
            AuthorizationDecisionId = "decision-1",
            RequestId = "request-1",
            TraceId = "trace-1"
        };
    }

    private static WindchillSapRelationshipRule SapRule() =>
        WindchillSapRelationshipCatalogProvider.GetRequired().Rules.First();

    private static WindchillConfigitRelationshipResolutionEvidence ConfigitResolution(
        IEnumerable<string> targetIds,
        string[]? extraCandidates) =>
        new(extraCandidates is { Length: > 0 } ? "ambiguous" : "resolved",
            targetIds.ToArray(),
            targetIds.Concat(extraCandidates ?? []).ToArray(),
            "windchill-configit-v1",
            "resolver-v1")
        {
            InvestigationId = "investigation-1",
            SnapshotRevision = 7,
            AuthorizationDecisionId = "decision-1",
            RequestId = "request-1",
            TraceId = "trace-1"
        };

    private static WindchillCodebeamerRelationshipResolutionEvidence CodebeamerResolution(
        IEnumerable<string> targetIds) =>
        new("resolved", targetIds.ToArray(), targetIds.ToArray(),
            "windchill-codebeamer-v2", "resolver-v1")
        {
            InvestigationId = "investigation-1",
            SnapshotRevision = 7,
            AuthorizationDecisionId = "decision-1",
            RequestId = "request-1",
            TraceId = "trace-1"
        };

    private static QuestionWorkloadPlan Workload(
        string sourceApplication,
        string targetApplication,
        params string[] additionalEndpoints) =>
        new(
            [QuestionWorkloadCategory.RelationshipExplanation],
            ["windchill.part.identity"],
            ["windchill", sourceApplication, targetApplication, .. additionalEndpoints],
            [],
            [],
            false)
        {
            RequiresRelationshipTraversal = true
        };
}
