using Lattice.AI.Runtime.ContextCompilation;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;

namespace Lattice.AI.Runtime.Tests.ContextCompilation;

public sealed class RelationshipAnswerCoverageBuilderTests
{
    [Fact]
    public void Build_UsesAcceptedEdgesAndLeavesUnsupportedTransitionsUnresolved()
    {
        var supportedEnvelope = Envelope(
            sourceApplication: "Windchill",
            sourceId: "OR:wt.part.WTPart:1717121",
            targetApplication: "SAP",
            targetId: "MAT7893",
            catalogRuleId: "WC_SAP_PART_MATERIAL",
            canonicalType: "REPRESENTS_SAME_PRODUCT",
            basis: "approved-project-assumption",
            completenessStatus: "partial",
            targetCount: 1,
            [
                new RelationshipStructuralEdgeReference(
                    "part-material-edge",
                    "OR:wt.part.WTPart:1717121",
                    "MAT7893",
                    "REPRESENTS_SAME_PRODUCT",
                    ["part-material-evidence"]),
                new RelationshipStructuralEdgeReference(
                    "material-stock-edge",
                    "MAT7893",
                    "plant-stock-1",
                    "HAS_STOCK_METRIC",
                    ["stock-evidence"])
            ],
            [
                new RelationshipRetrievedFactReference(
                    "blocked-stock-fact",
                    "plant-stock-1",
                    "sap.stock.blocked",
                    "MAT7893",
                    "plant-stock-1")
            ]);
        var unsupportedEnvelope = Envelope(
            sourceApplication: "Windchill",
            sourceId: "OR:wt.change2.WTChangeOrder2:change-1",
            targetApplication: "SAP",
            targetId: null,
            catalogRuleId: "WC_CHANGE_TO_SAP_MOVEMENT",
            canonicalType: "ASSOCIATED_WITH",
            basis: "non-causal",
            completenessStatus: "unresolved",
            targetCount: 0,
            [],
            []);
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
            [
                Source("part-material-evidence", "Windchill", citationId: "1000000050"),
                Source("stock-evidence", "SAP", citationId: "blocked-stock-citation")
            ],
            [])
        {
            RelationshipResults = [supportedEnvelope, unsupportedEnvelope]
        };

        var coverage = new RelationshipAnswerCoverageBuilder().Build(context);

        var chain = Assert.Single(coverage.ImpactChains);
        Assert.Equal("partial", chain.Status);
        Assert.Equal(2, chain.Edges.Count);
        Assert.Equal("MAT7893", chain.Edges[0].TargetRecordId);
        Assert.Contains("part-material-evidence", chain.Edges[0].EvidenceIds);
        Assert.Contains("stock-evidence", chain.Edges[1].EvidenceIds);
        Assert.Contains("1000000050", chain.Edges[0].SourceIds);
        var gap = Assert.Single(coverage.UnresolvedRelationshipGaps);
        Assert.Equal("Windchill", gap.SourceApplication);
        Assert.Equal("SAP", gap.TargetApplication, StringComparer.OrdinalIgnoreCase);
        Assert.Equal("unresolved", gap.Status);
        Assert.Equal("non-causal-transition", gap.ReasonCode);
    }

    [Fact]
    public void Build_AnswersRelationshipOnlyResultWithoutStructuralEdges()
    {
        const string evidenceId = "approved-wc-sap-assumption";
        var envelope = Envelope(
            sourceApplication: "Windchill",
            sourceId: "OR:wt.part.WTPart:1717121",
            targetApplication: "SAP",
            targetId: "MAT7893",
            catalogRuleId: "WC_SAP_PART_MATERIAL",
            canonicalType: "REPRESENTS_SAME_PRODUCT",
            basis: "approved-project-assumption",
            completenessStatus: "no-fact",
            targetCount: 1,
            [],
            []) with
        {
            Relationship = new RelationshipResultMetadata(
                "REPRESENTS_SAME_PRODUCT",
                "source-to-target",
                "WC_SAP_PART_MATERIAL",
                "windchill-sap-v2",
                "approved-project-assumption",
                [evidenceId])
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
            [Source(evidenceId, "Windchill", citationId: "approved-assumption-citation")],
            [])
        {
            RelationshipTraversals =
            [
                new WindchillSapRelationshipTraversalEvidence
                {
                    RuleId = "WC_SAP_PART_MATERIAL",
                    ResolutionStatus = "resolved",
                    SourceApplication = "Windchill",
                    SourceEntityId = "OR:wt.part.WTPart:1717121",
                    TargetApplication = "SAP",
                    RequestedFieldIds = []
                }
            ],
            RelationshipResults = [envelope]
        };

        var coverage = new RelationshipAnswerCoverageBuilder().Build(context);

        var chain = Assert.Single(coverage.ImpactChains);
        Assert.Equal("complete", chain.Status);
        var edge = Assert.Single(chain.Edges);
        Assert.Equal("OR:wt.part.WTPart:1717121", edge.SourceRecordId);
        Assert.Equal("MAT7893", edge.TargetRecordId);
        Assert.Equal("REPRESENTS_SAME_PRODUCT", edge.RelationshipType);
        Assert.Equal("approved-project-assumption", edge.Basis);
        Assert.Contains(evidenceId, edge.EvidenceIds);
        Assert.Contains("approved-assumption-citation", edge.SourceIds);
        Assert.Empty(coverage.UnresolvedRelationshipGaps);
    }

    private static RelationshipResultEnvelope Envelope(
        string sourceApplication,
        string sourceId,
        string targetApplication,
        string? targetId,
        string catalogRuleId,
        string canonicalType,
        string basis,
        string completenessStatus,
        int targetCount,
        IReadOnlyList<RelationshipStructuralEdgeReference> structuralEdges,
        IReadOnlyList<RelationshipRetrievedFactReference> retrievedFacts)
    {
        var targets = targetId is null
            ? Array.Empty<RelationshipEntityReference>()
            : [new RelationshipEntityReference(targetApplication, "Material", targetId)];
        var selectedTargetIds = targets.Select(target => target.CanonicalId).ToArray();
        return new RelationshipResultEnvelope(
            new RelationshipEntityReference(sourceApplication, "Part", sourceId),
            new RelationshipResultMetadata(
                canonicalType,
                "source-to-target",
                catalogRuleId,
                "windchill-sap-v2",
                basis,
                []),
            targets,
            new RelationshipRecordResolution(
                "exact-identity-field",
                selectedTargetIds,
                [],
                1.0,
                [],
                "not-ambiguous",
                "windchill-sap-v2"),
            new RelationshipTraversal(
                "test-path",
                structuralEdges,
                retrievedFacts
                    .Where(reference => reference.StockMetricEntityId is not null)
                    .Select(reference => reference.StockMetricEntityId!)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray(),
                "investigation-1",
                1,
                "decision-1"),
            retrievedFacts,
            new RelationshipResultCompleteness(
                completenessStatus,
                targetCount,
                targets.Length,
                retrievedFacts.Count,
                retrievedFacts.Count,
                false,
                completenessStatus == "complete" ? null : "partial-or-unresolved"),
            1.0);
    }

    private static EvidenceSourceReference Source(
        string evidenceId,
        string application,
        string citationId) =>
        new(
            evidenceId,
            "synthetic",
            application,
            $"record-{evidenceId}",
            "A",
            $"location/{evidenceId}",
            null,
            $"provenance-{evidenceId}",
            "decision-1",
            citationId,
            "source-authoritative",
            application.ToLowerInvariant());
}
