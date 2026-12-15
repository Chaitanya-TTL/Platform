using System.Text.Json;
using Lattice.AI.Runtime.Contracts.FactEvidence;
using Lattice.AI.Runtime.Contracts.Relationships;

namespace Lattice.AI.Runtime.Relationships;

public static class WindchillConfigitRelationshipCatalogProvider
{
    private const string ResourceName =
        "Lattice.AI.Runtime.Relationships.windchill-configit-relationship-catalog.json";
    private const string CatalogVersion = "windchill-configit-v1";
    private const string RuleId = "WC_CONFIGIT_PART_FACT_SCOPE";
    private const string SourceApplication = "windchill";
    private const string TargetApplication = "configit";
    private const string Direction = "windchill-to-configit";
    private const string RelationshipBasis = "approved-field-wiring";
    private static readonly string[] SourceFieldIds =
    [
        "windchill.part.identity",
        "windchill.part.native-id",
        "windchill.part.number"
    ];

    public static WindchillConfigitRelationshipCatalog GetRequired()
    {
        using var stream = typeof(WindchillConfigitRelationshipCatalogProvider).Assembly
            .GetManifestResourceStream(ResourceName)
            ?? throw new InvalidDataException(
                $"The embedded relationship catalog resource '{ResourceName}' was not found.");

        return Parse(stream);
    }

    public static WindchillConfigitRelationshipCatalog Parse(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        WindchillConfigitRelationshipCatalog? catalog;
        try
        {
            catalog = JsonSerializer.Deserialize<WindchillConfigitRelationshipCatalog>(
                stream,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The relationship catalog contains invalid JSON.", exception);
        }

        var configitFieldIds = FactualFieldRegistry.Load().Fields
            .Where(field => string.Equals(
                field.SourceApplication,
                TargetApplication,
                StringComparison.OrdinalIgnoreCase))
            .Select(field => field.FieldId)
            .ToHashSet(StringComparer.Ordinal);
        if (catalog is null ||
            catalog.Version != CatalogVersion ||
            catalog.Rules is null ||
            catalog.Rules.Count != 1)
        {
            throw new InvalidDataException("The relationship catalog has an invalid version or rule count.");
        }

        var rule = catalog.Rules[0];
        if (rule is null ||
            rule.RuleId != RuleId ||
            rule.SourceApplication != SourceApplication ||
            rule.TargetApplication != TargetApplication ||
            rule.Direction != Direction ||
            rule.SourceFieldIds is null ||
            !rule.SourceFieldIds.SequenceEqual(SourceFieldIds, StringComparer.Ordinal) ||
            rule.TargetFieldIds is null ||
            rule.TargetFieldIds.Count != 44 ||
            rule.TargetFieldIds.Distinct(StringComparer.Ordinal).Count() != 44 ||
            rule.TargetFieldIds.Count != configitFieldIds.Count ||
            !rule.TargetFieldIds.ToHashSet(StringComparer.Ordinal).SetEquals(configitFieldIds) ||
            rule.RelationshipBasis != RelationshipBasis)
        {
            throw new InvalidDataException(
                "The relationship catalog must contain only the approved Windchill-to-Configit field wiring.");
        }

        return catalog;
    }
}
