using System.Text;
using Lattice.AI.Runtime.Relationships;

namespace Lattice.AI.Runtime.Tests.Relationships;

public sealed class WindchillSapRelationshipCatalogTests
{
    [Fact]
    public void GetRequired_ReturnsTheFiveSupportedRulesAndStatuses()
    {
        var catalog = WindchillSapRelationshipCatalogProvider.GetRequired();

        Assert.Equal("windchill-sap-v1", catalog.Version);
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
    [InlineData("""{"version":"windchill-sap-v1","rules":[]}""")]
    [InlineData("""{"version":"windchill-sap-v1","rules":[{"ruleId":"unsupported","relationshipKind":"X","sourceApplication":"windchill","targetApplication":"sap","sourceKinds":["part"],"targetKinds":["material"],"factualFieldIds":["windchill.part.number"],"direction":"windchill-to-sap","path":["windchill-part","sap-material"],"cardinality":"one-to-one","evidenceStatus":"mapping-required","allowedUse":"X","limitations":[],"joinEligible":false,"joinStrategy":"none","provenance":{"title":"SAP-Windchill Relationship Mapping","revision":"Corrected Review Draft - Version 3"}}]}""")]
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
        var json = System.Text.Json.JsonSerializer.Serialize(new
        {
            version = valid.Version,
            rules = new[] { first, first },
        }, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        Assert.Throws<InvalidDataException>(
            () => WindchillSapRelationshipCatalogProvider.Parse(stream));
    }
}
