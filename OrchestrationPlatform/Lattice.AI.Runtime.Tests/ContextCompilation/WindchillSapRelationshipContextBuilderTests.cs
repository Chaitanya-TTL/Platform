using System.Text.Json;
using Lattice.AI.Runtime.ContextCompilation;
using Lattice.AI.Runtime.Contracts.Authorization;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Relationships;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;
using Lattice.AI.Runtime.Relationships;

namespace Lattice.AI.Runtime.Tests.ContextCompilation;

public sealed class WindchillSapRelationshipContextBuilderTests
{
    private static readonly WindchillSapRelationshipCatalog Catalog =
        WindchillSapRelationshipCatalogProvider.GetRequired();

    [Fact]
    public void Build_SelectsRulesForTheWindchillSapPairAndMatchingCatalogFields()
    {
        var context = Context([
            Fact("Windchill", "part-1", "windchill.part.number", "part-number"),
            Fact("SAP", "material-1", "sap.material.material-number", "material-number"),
            Fact("SAP", "material-1", "sap.stock.blocked", "blocked-stock")
        ]);
        var workload = Workload(
            ["windchill", "SAP"],
            ["sap.material.material-number"]);

        var block = Assert.IsType<WindchillSapRelationshipContextBlock>(
            new WindchillSapRelationshipContextBuilder().Build(workload, context));

        Assert.Equal("windchill-sap-v2", block.CatalogVersion);
        Assert.Contains(block.Rules, rule => rule.Rule.RuleId == "WC_SAP_PART_MATERIAL");
        Assert.Contains(block.Rules, rule => rule.Rule.RuleId == "WC_SAP_PART_TO_STOCK");
        Assert.DoesNotContain(block.Rules, rule => rule.Rule.RuleId == "WC_CHANGE_TO_SAP_MOVEMENT");
        Assert.Equal(
            ["part-number", "material-number"],
            block.Rules
                .Single(rule => rule.Rule.RuleId == "WC_SAP_PART_MATERIAL")
                .Facts.Select(fact => fact.FactId));
    }

    [Fact]
    public void ContextPackageDefaultsRelationshipMappingsToEmptyAndContextToNull()
    {
        var context = Context([]);

        Assert.Empty(context.RelationshipMappings);
        Assert.Null(context.RelationshipContext);
    }

    [Theory]
    [MemberData(nameof(UnselectedWorkloads))]
    public void Build_ReturnsNullForNarrowOrNonmatchingWorkloads(QuestionWorkloadPlan? workload)
    {
        var block = new WindchillSapRelationshipContextBuilder().Build(
            workload,
            Context([Fact("SAP", "material-1", "sap.stock.blocked", "blocked-stock")]));

        Assert.Null(block);
    }

    public static IEnumerable<object?[]> UnselectedWorkloads()
    {
        yield return [null];
        yield return [Workload(["SAP"], ["sap.stock.blocked"])];
        yield return [Workload(["Windchill", "Codebeamer"], ["sap.stock.blocked"])];
        yield return [Workload(["Windchill", "SAP"], ["unrelated.field"])];
    }

    [Fact]
    public void Build_MarksJoinEligibleRulesUnresolvedWithoutExplicitMappingEvidence()
    {
        var rule = BuildFor("WC_SAP_PART_TO_STOCK", [], [
            Fact("SAP", "material-1", "sap.stock.blocked", "blocked-stock")
        ]);

        Assert.Equal("unresolved", rule.ResolutionStatus);
        Assert.Empty(rule.Mappings);
        Assert.Single(rule.Facts);
    }

    [Fact]
    public void Build_PreservesResolvedOneToManyMappingsAndEveryTargetIdInSourceOrder()
    {
        var mappings = new[]
        {
            Mapping("mapping-1", "material-2", "mapping-evidence-1", "mapping-citation-1"),
            Mapping("mapping-2", "material-1", "mapping-evidence-2", "mapping-citation-2")
        };
        var rule = BuildFor(
            "WC_SAP_PART_TO_STOCK",
            mappings,
            [
                Fact("SAP", "material-2", "sap.stock.blocked", "blocked-2"),
                Fact("SAP", "material-1", "sap.stock.blocked", "blocked-1")
            ]);

        Assert.Equal("resolved", rule.ResolutionStatus);
        Assert.Equal(["mapping-1", "mapping-2"], rule.Mappings.Select(mapping => mapping.MappingId));
        Assert.Equal(["material-2", "material-1"], rule.Mappings.Select(mapping => mapping.TargetEntityId));
        Assert.Equal(["blocked-2", "blocked-1"], rule.Facts.Select(fact => fact.FactId));
    }

    [Fact]
    public void Build_MarksConflictingTargetsForOneMappingAmbiguous()
    {
        var mappings = new[]
        {
            Mapping("mapping-conflict", "material-1", "mapping-evidence-1", "mapping-citation-1"),
            Mapping("mapping-conflict", "material-2", "mapping-evidence-2", "mapping-citation-2")
        };
        var rule = BuildFor("WC_SAP_PART_TO_STOCK", mappings, []);

        Assert.Equal("ambiguous", rule.ResolutionStatus);
        Assert.Equal(["material-1", "material-2"], rule.Mappings.Select(mapping => mapping.TargetEntityId));
    }

    [Fact]
    public void Build_RejectsMappingReferencesAbsentFromCompiledEvidenceAndCitations()
    {
        var mapping = Mapping(
            "mapping-1",
            "material-1",
            "missing-evidence",
            "missing-citation");
        var context = Context([], []) with
        {
            RelationshipMappings = [mapping]
        };
        var rule = Assert.Single(Assert.IsType<WindchillSapRelationshipContextBlock>(
            new WindchillSapRelationshipContextBuilder().Build(
                Workload(["Windchill", "SAP"], ["sap.stock.blocked"]),
                context)).Rules, candidate => candidate.Rule.RuleId == "WC_SAP_PART_TO_STOCK");

        Assert.Equal("unresolved", rule.ResolutionStatus);
        Assert.Empty(rule.Mappings);
    }

    [Fact]
    public void Build_PreservesPreferredProductJoinEligibilityAndTaxonomyRestrictions()
    {
        var preferredProduct = BuildFor(
            "WC_SAP_PREFERRED_PRODUCT_CONTEXT",
            [Mapping("preferred-product", "material-1", "mapping-evidence-1", "mapping-citation-1")],
            [
                Fact("Windchill", "part-1", "windchill.part.preferred-product-id", "preferred-product"),
                Fact("SAP", "material-1", "sap.material.preferred-product-id", "sap-preferred-product")
            ]);
        var taxonomy = BuildFor(
            "WC_SAP_MATERIAL_TYPE_TAXONOMY",
            [Mapping("taxonomy", "material-1", "mapping-evidence-1", "mapping-citation-1")],
            [
                Fact("Windchill", "part-1", "windchill.part.product-view", "product-view"),
                Fact("SAP", "material-1", "sap.material.material-type", "material-type")
            ]);

        Assert.Equal("unresolved", preferredProduct.ResolutionStatus);
        Assert.Empty(preferredProduct.Mappings);
        Assert.Equal("mapping-required", taxonomy.ResolutionStatus);
        Assert.Empty(taxonomy.Mappings);
    }

    [Fact]
    public void Compile_CopiesOnlyExplicitMappingsAndDoesNotConvertGraphEdges()
    {
        var mapping = Mapping(
            "mapping-1",
            "material-1",
            "mapping-evidence-1",
            "mapping-citation-1");
        var input = new ContextCompilationInput(
            new RuntimeRequestContext("request-1", "trace-1", null, null),
            "investigation-1",
            null,
            new ImpactScope(new HashSet<string>(), 1, new HashSet<string>(), null),
            new AuthorizationScope(
                "tenant-1",
                "subject-1",
                "policy-1",
                "decision-1",
                new HashSet<string> { "investigation:read-impact-evidence" },
                DateTimeOffset.UtcNow.AddMinutes(1)),
            new EvidenceRetrievalResult(
                "investigation-1",
                [new RelationshipEvidence(
                    "graph-relationship",
                    "part-1",
                    "material-1",
                    "related",
                    null,
                    ["graph-evidence"])],
                [],
                [],
                [],
                "source-v1",
                "ontology-v1",
                "decision-1",
                "request-1",
                "trace-1"),
            new ContextBudget(10_000))
        {
            WorkloadPlan = Workload(
                ["Windchill", "SAP"],
                ["sap.stock.blocked"]),
            RelationshipMappings = [mapping]
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);
        var packageWithoutMappings = Assert.IsType<ContextPackage>(
            new ContextCompiler().Compile(input with
            {
                RelationshipMappings = Array.Empty<WindchillSapRelationshipMappingEvidence>()
            }).Package);

        Assert.Equal([mapping], package.RelationshipMappings);
        Assert.NotEqual(packageWithoutMappings.PackageId, package.PackageId);
        Assert.Equal("unresolved", Assert.Single(
            Assert.IsType<WindchillSapRelationshipContextBlock>(package.RelationshipContext).Rules,
            rule => rule.Rule.RuleId == "WC_SAP_PART_TO_STOCK").ResolutionStatus);
        Assert.DoesNotContain(
            package.RelationshipMappings,
            candidate => candidate.MappingId == "graph-relationship");
    }

    private static WindchillSapRelationshipRuleContext BuildFor(
        string ruleId,
        IReadOnlyList<WindchillSapRelationshipMappingEvidence> mappings,
        IReadOnlyList<EngineeringFactEvidence> facts)
    {
        var rule = Catalog.Rules.Single(candidate => candidate.RuleId == ruleId);
        var matchingField = rule.FactualFieldIds.First();
        return Assert.Single(Assert.IsType<WindchillSapRelationshipContextBlock>(
            new WindchillSapRelationshipContextBuilder().Build(
                Workload(["Windchill", "SAP"], [matchingField]),
                Context(facts, mappings))).Rules, context => context.Rule.RuleId == ruleId);
    }

    private static QuestionWorkloadPlan Workload(
        IReadOnlyList<string> applications,
        IReadOnlyList<string> fields) =>
        new(
            [QuestionWorkloadCategory.ExactStructuredFact],
            fields,
            applications,
            [],
            [],
            false);

    private static ContextPackage Context(
        IReadOnlyList<EngineeringFactEvidence> facts,
        IReadOnlyList<WindchillSapRelationshipMappingEvidence>? mappings = null)
    {
        var sources = (mappings ?? [])
            .SelectMany(mapping => mapping.EvidenceIds.Select((evidenceId, index) =>
                new EvidenceSourceReference(
                    evidenceId,
                    "relationship-mapping",
                    "mapping-source",
                    mapping.MappingId,
                    null,
                    null,
                    null,
                    "mapping-provenance",
                    "decision-1",
                    mapping.CitationIds.ElementAtOrDefault(index))))
            .ToArray();
        return new ContextPackage(
            new RuntimeRequestContext("request-1", "trace-1", null, null),
            "investigation-1",
            "package-1",
            "1.0",
            "1.0",
            "decision-1",
            null,
            new ImpactScope(new HashSet<string>(), 1, new HashSet<string>(), null),
            [],
            sources,
            [])
        {
            EngineeringFacts = facts,
            RelationshipMappings = mappings ?? Array.Empty<WindchillSapRelationshipMappingEvidence>()
        };
    }

    private static WindchillSapRelationshipMappingEvidence Mapping(
        string mappingId,
        string targetEntityId,
        string evidenceId,
        string citationId) =>
        new(
            mappingId,
            "WC_SAP_PART_TO_STOCK",
            "Windchill",
            "part-1",
            "SAP",
            targetEntityId,
            [evidenceId],
            [citationId],
            new EngineeringFactProvenance(
                "mapping-source",
                "mapping-provider",
                mappingId,
                null,
                null,
                null,
                null,
                DateTimeOffset.Parse("2026-12-02T00:00:00Z"),
                EngineeringFactAuthority.SourceAuthoritative));

    private static EngineeringFactEvidence Fact(
        string application,
        string entityId,
        string fieldId,
        string factId) =>
        new(
            "1.0",
            factId,
            "investigation-1",
            1,
            application,
            entityId,
            application.Equals("SAP", StringComparison.OrdinalIgnoreCase) ? "material" : "part",
            fieldId,
            fieldId,
            fieldId,
            EngineeringFactRole.EntityAttribute,
            JsonDocument.Parse("\"value\"").RootElement.Clone(),
            EngineeringFactValueType.Identifier,
            EngineeringFactValueType.Identifier,
            null,
            null,
            null,
            null,
            null,
            [],
            null,
            null,
            null,
            null,
            null,
            null,
            EngineeringFactFreshness.Current,
            EngineeringFactCompleteness.Complete,
            EngineeringFactDerivationStatus.Raw,
            null,
            [],
            [$"{factId}-evidence"],
            [$"{factId}-citation"],
            true,
            EngineeringFactAuthority.SourceAuthoritative,
            new EngineeringFactProvenance(
                application,
                "test-provider",
                entityId,
                null,
                null,
                null,
                null,
                DateTimeOffset.Parse("2026-12-02T00:00:00Z"),
                EngineeringFactAuthority.SourceAuthoritative),
            "decision-1");
}
