using System.Text;
using System.Text.Json;
using Lattice.AI.Runtime.Relationships;

namespace Lattice.AI.Runtime.Tests.Relationships;

public sealed class WindchillConfigitRelationshipCatalogTests
{
    [Fact]
    public void GetRequired_ReturnsAllApprovedWindchillConfigitFieldMappings()
    {
        var catalog = WindchillConfigitRelationshipCatalogProvider.GetRequired();

        Assert.Equal("windchill-configit-v1", catalog.Version);
        var rule = Assert.Single(catalog.Rules);
        Assert.Equal("WC_CONFIGIT_PART_FACT_SCOPE", rule.RuleId);
        Assert.Equal("windchill", rule.SourceApplication);
        Assert.Equal("configit", rule.TargetApplication);
        Assert.Equal("windchill-to-configit", rule.Direction);
        Assert.Equal(
            ["windchill.part.identity", "windchill.part.native-id", "windchill.part.number"],
            rule.SourceFieldIds);
        Assert.Equal(44, rule.TargetFieldIds.Count);
        Assert.Equal(44, rule.TargetFieldIds.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal("approved-field-wiring", rule.RelationshipBasis);
        Assert.Equal(132, rule.SourceFieldIds.Count * rule.TargetFieldIds.Count);
    }

    [Fact]
    public void Parse_RejectsCatalogRulesForAnotherApplicationPair()
    {
        var catalog = WindchillConfigitRelationshipCatalogProvider.GetRequired();
        var rule = Assert.Single(catalog.Rules);
        var modifiedCatalog = catalog with
        {
            Rules = [rule with { TargetApplication = "sap" }]
        };
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
            modifiedCatalog,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))));

        Assert.Throws<InvalidDataException>(
            () => WindchillConfigitRelationshipCatalogProvider.Parse(stream));
    }
}
