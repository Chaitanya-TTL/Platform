using Lattice.AI.Runtime.Contracts.FactEvidence;

namespace Lattice.AI.Runtime.Tests.FactEvidence;

public sealed class FactualFieldRegistryTests
{
    [Fact]
    public void Load_UsesTheSharedVersionedFieldCatalog()
    {
        var registry = FactualFieldRegistry.Load();

        Assert.Equal("1.0", registry.Version);
        Assert.Contains(
            registry.FindById("sap.stock.unrestricted"),
            field => field.SourceApplication == "sap" &&
                     field.CanonicalEntityKinds.SequenceEqual(["stock-metric"]) &&
                     field.SourceFieldNames.SequenceEqual(["Unrestricted stock"]) &&
                     field.ValueType is null &&
                     field.UnitPolicy == "preserve-source" &&
                     field.CurrencyPolicy == "preserve-source");
    }

    [Fact]
    public void FindByAlias_ReturnsEveryMatchingDefinitionAndLeavesUnknownAliasesUnresolved()
    {
        var registry = FactualFieldRegistry.Load();

        Assert.Contains(
            registry.FindByAlias("UNRESTRICTED SAP STOCK"),
            field => field.FieldId == "sap.stock.unrestricted");
        Assert.True(registry.FindByAlias("status").Count > 1);
        Assert.Empty(registry.FindByAlias("unknown unsupported field"));
    }
}
