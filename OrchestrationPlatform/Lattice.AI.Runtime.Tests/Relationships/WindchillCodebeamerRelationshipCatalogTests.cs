using System.Text;
using System.Text.Json;
using Lattice.AI.Runtime.Contracts.Relationships;
using Lattice.AI.Runtime.Relationships;

namespace Lattice.AI.Runtime.Tests.Relationships;

public sealed class WindchillCodebeamerRelationshipCatalogTests
{
    [Fact]
    public void GetRequired_ReturnsTheApprovedFieldWiring()
    {
        var catalog = WindchillCodebeamerRelationshipCatalogProvider.GetRequired();

        Assert.Equal("windchill-codebeamer-v2", catalog.Version);
        var rule = Assert.Single(catalog.Rules);
        Assert.Equal("ENGINEERING_PART_GOVERNED_BY_REQUIREMENT", rule.CanonicalType);
        Assert.Equal("windchill", rule.SourceApplication);
        Assert.Equal("codebeamer", rule.TargetApplication);
        Assert.Equal("windchill-to-codebeamer", rule.Direction);
        Assert.Equal(
            ["windchill.part.identity", "windchill.part.native-id", "windchill.part.number"],
            rule.SourceFieldIds);
        Assert.Equal(
            [
                "requirement.native-id",
                "requirement.title",
                "requirement.status",
                "requirement.description",
                "codebeamer.requirement.priority",
                "codebeamer.requirement.requirement-id",
                "codebeamer.requirement.version",
                "codebeamer.requirement.project-id",
                "codebeamer.requirement.project-name",
                "codebeamer.requirement.tracker-id",
                "codebeamer.requirement.tracker-name",
                "codebeamer.requirement.catalog-revision",
                "codebeamer.requirement.catalog-status",
                "codebeamer.requirement.categories",
                "codebeamer.requirement.child-names",
                "codebeamer.requirement.severities",
                "codebeamer.requirement.source-execution-id",
                "codebeamer.requirement.stale"
            ],
            rule.TargetFieldIds);
        Assert.Equal("approved-field-wiring", rule.RelationshipBasis);
    }

    [Fact]
    public void Parse_RejectsCatalogRulesForAnotherApplicationPair()
    {
        var catalog = WindchillCodebeamerRelationshipCatalogProvider.GetRequired();
        var rule = Assert.Single(catalog.Rules);
        var modifiedCatalog = catalog with
        {
            Rules = [rule with { TargetApplication = "sap" }],
        };
        var json = JsonSerializer.Serialize(
            modifiedCatalog,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        Assert.Throws<InvalidDataException>(
            () => WindchillCodebeamerRelationshipCatalogProvider.Parse(stream));
    }
}
