using System.Text;
using System.Text.Json;
using Lattice.AI.Runtime.Relationships;
using Lattice.AI.Runtime.Contracts.Relationships;

namespace Lattice.AI.Runtime.Tests.Relationships;

public sealed class WindchillSapRelationshipCatalogTests
{
    [Fact]
    public void GetRequired_ReturnsTheFiveSupportedRulesAndStatuses()
    {
        var catalog = WindchillSapRelationshipCatalogProvider.GetRequired();

        Assert.Equal("windchill-sap-v2", catalog.Version);
        Assert.Equal(
            [
                "WC_SAP_PART_MATERIAL",
                "WC_SAP_PREFERRED_PRODUCT_CONTEXT",
                "WC_SAP_PART_TO_STOCK",
                "WC_CHANGE_TO_SAP_MOVEMENT",
                "WC_SAP_MATERIAL_TYPE_TAXONOMY",
            ],
            catalog.Rules.Select(rule => rule.RuleId).ToArray());
        Assert.Equal(
            [
                "project-assumption",
                "unverified-context",
                "source-authoritative",
                "non-causal",
                "mapping-required",
            ],
            catalog.Rules.Select(rule => rule.EvidenceStatus).ToArray());
    }

    [Theory]
    [InlineData("""{"version":"windchill-sap-v2","rules":[]}""")]
    [InlineData("""{"version":"windchill-sap-v2","rules":[{"ruleId":"unsupported","relationshipKind":"X","sourceApplication":"windchill","targetApplication":"sap","sourceKinds":["part"],"targetKinds":["material"],"factualFieldIds":["windchill.part.number"],"direction":"windchill-to-sap","path":["windchill-part","sap-material"],"cardinality":"one-to-one","evidenceStatus":"mapping-required","allowedUse":"X","limitations":[],"joinEligible":false,"joinStrategy":"none","provenance":{"title":"SAP-Windchill Relationship Mapping","revision":"Corrected Review Draft - Version 3"}}]}""")]
    [InlineData("""{"version":"other","rules":[]}""")]
    public void Parse_RejectsInvalidCatalogs(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        Assert.Throws<InvalidDataException>(
            () => WindchillSapRelationshipCatalogProvider.Parse(stream));
    }

    [Fact]
    public void Parse_RejectsDuplicateRuleIds()
    {
        var valid = WindchillSapRelationshipCatalogProvider.GetRequired();
        var first = valid.Rules[0];
        var json = JsonSerializer.Serialize(new
        {
            version = valid.Version,
            rules = new[] { first, first },
        }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        Assert.Throws<InvalidDataException>(
            () => WindchillSapRelationshipCatalogProvider.Parse(stream));
    }

    [Theory]
    [InlineData("accepted instance edge")]
    [InlineData("lattice edge")]
    [InlineData("graph relationship traversal")]
    public void Parse_RejectsAlternativeGraphEdgeJoinWording(string joinStrategy)
    {
        var valid = WindchillSapRelationshipCatalogProvider.GetRequired();
        var rules = valid.Rules.ToArray();
        rules[0] = rules[0] with { JoinStrategy = joinStrategy };
        var json = SerializeCatalog(valid with { Rules = rules });
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        Assert.Throws<InvalidDataException>(
            () => WindchillSapRelationshipCatalogProvider.Parse(stream));
    }

    [Fact]
    public void Parse_RejectsUnboundedAllCandidatesStrategy()
    {
        var valid = WindchillSapRelationshipCatalogProvider.GetRequired();
        var rules = valid.Rules.ToArray();
        rules[0] = rules[0] with
        {
            JoinStrategy =
                "cross-application-product-identity-exact-then-fuzzy-all-candidates",
        };
        var json = SerializeCatalog(valid with { Rules = rules });
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        Assert.Throws<InvalidDataException>(
            () => WindchillSapRelationshipCatalogProvider.Parse(stream));
    }

    [Theory]
    [InlineData("WC_SAP_PART_MATERIAL", "wrong-status")]
    [InlineData("WC_SAP_PREFERRED_PRODUCT_CONTEXT", "project-assumption")]
    [InlineData("WC_SAP_PART_TO_STOCK", "non-causal")]
    [InlineData("WC_CHANGE_TO_SAP_MOVEMENT", "source-authoritative")]
    [InlineData("WC_SAP_MATERIAL_TYPE_TAXONOMY", "project-assumption")]
    public void Parse_RejectsWrongRequiredEvidenceStatus(string ruleId, string evidenceStatus)
    {
        var valid = WindchillSapRelationshipCatalogProvider.GetRequired();
        var rules = valid.Rules
            .Select(rule => rule.RuleId == ruleId
                ? rule with { EvidenceStatus = evidenceStatus }
                : rule)
            .ToArray();
        var json = SerializeCatalog(valid with { Rules = rules });
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        Assert.Throws<InvalidDataException>(
            () => WindchillSapRelationshipCatalogProvider.Parse(stream));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public void Parse_RejectsMaterialTypeWithoutRequiredTaxonomyMapping(bool? taxonomyMappingRequired)
    {
        var valid = WindchillSapRelationshipCatalogProvider.GetRequired();
        var rules = valid.Rules
            .Select(rule => rule.RuleId == "WC_SAP_MATERIAL_TYPE_TAXONOMY"
                ? rule with { TaxonomyMappingRequired = taxonomyMappingRequired }
                : rule)
            .ToArray();
        var json = SerializeCatalog(valid with { Rules = rules });
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        Assert.Throws<InvalidDataException>(
            () => WindchillSapRelationshipCatalogProvider.Parse(stream));
    }

    [Fact]
    public void GetRequired_AllowsPreferredProductJoinsAndPreservesTaxonomyRestrictions()
    {
        var catalog = WindchillSapRelationshipCatalogProvider.GetRequired();
        var partMaterial = catalog.Rules.Single(rule =>
            rule.RuleId == "WC_SAP_PART_MATERIAL");
        var preferred = catalog.Rules.Single(rule =>
            rule.RuleId == "WC_SAP_PREFERRED_PRODUCT_CONTEXT");
        var changeMovement = catalog.Rules.Single(rule =>
            rule.RuleId == "WC_CHANGE_TO_SAP_MOVEMENT");
        var taxonomy = catalog.Rules.Single(rule =>
            rule.RuleId == "WC_SAP_MATERIAL_TYPE_TAXONOMY");

        Assert.Equal(
            "bounded-target-record-resolution",
            partMaterial.JoinStrategy);
        Assert.True(preferred.JoinEligible);
        Assert.Equal("preferred-product-id-equality", preferred.JoinStrategy);
        Assert.Equal(
            "bounded-target-record-resolution-after-affected-part-selection",
            changeMovement.JoinStrategy);
        Assert.Contains("windchill.change-notice.number", changeMovement.FactualFieldIds);
        Assert.Contains(
            "sap.material-movement.material-document",
            changeMovement.FactualFieldIds);
        Assert.False(taxonomy.JoinEligible);
        Assert.True(taxonomy.TaxonomyMappingRequired);
        Assert.Equal("governed-taxonomy-mapping", taxonomy.JoinStrategy);
    }

    [Fact]
    public void GetRequired_SeparatesAcceptedBusinessRelationshipFromConfiguredRecordResolution()
    {
        var rule = WindchillSapRelationshipCatalogProvider.GetRequired().Rules
            .Single(candidate => candidate.RuleId == "WC_SAP_PART_MATERIAL");

        Assert.Equal("REPRESENTS_SAME_PRODUCT", rule.RelationshipKind);
        Assert.Equal("approved-project-assumption", rule.RelationshipBasis);
        Assert.Equal(
            [
                "accepted-relationship-evidence",
                "shared-subject-representative",
                "exact-supported-identity-fields",
                "exact-shared-preferred-product-id",
                "high-confidence-fuzzy-product-identity",
            ],
            rule.ResolutionOrder);
        Assert.Equal(0.92, rule.Resolution?.MinimumFuzzyScore);
        Assert.Equal(0.03, rule.Resolution?.AmbiguityScoreDelta);
        Assert.Equal(
            ["material", "source-representation"],
            rule.Resolution?.TargetCanonicalKinds);
        Assert.Contains(
            rule.Resolution!.ExactIdentityFieldPairs,
            pair => pair.SourceProperty == "esiMaterialNumber" && pair.TargetProperty == "materialNumber");
        Assert.DoesNotContain(
            rule.Resolution.ExactIdentityFieldPairs,
            pair => pair.SourceProperty == "provenance.nativeId" || pair.TargetProperty == "provenance.nativeId");
    }

    private static string SerializeCatalog(WindchillSapRelationshipCatalog catalog)
    {
        return JsonSerializer.Serialize(
            catalog,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }
}
