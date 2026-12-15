using System.Text.Json;
using Lattice.AI.Runtime.Contracts.Relationships;

namespace Lattice.AI.Runtime.Relationships;

public static class WindchillCodebeamerRelationshipCatalogProvider
{
    private const string ResourceName =
        "Lattice.AI.Runtime.Relationships.windchill-codebeamer-relationship-catalog.json";
    private const string CatalogVersion = "windchill-codebeamer-v2";
    private const string RuleId = "WC_CODEBEAMER_PART_REQUIREMENT";
    private const string CanonicalType = "ENGINEERING_PART_GOVERNED_BY_REQUIREMENT";
    private const string SourceApplication = "windchill";
    private const string TargetApplication = "codebeamer";
    private const string Direction = "windchill-to-codebeamer";
    private const string RelationshipBasis = "approved-field-wiring";
    private static readonly string[] SourceFieldIds =
    [
        "windchill.part.identity",
        "windchill.part.native-id",
        "windchill.part.number",
    ];
    private static readonly string[] TargetFieldIds =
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
        "codebeamer.requirement.stale",
    ];

    public static WindchillCodebeamerRelationshipCatalog GetRequired()
    {
        using var stream = typeof(WindchillCodebeamerRelationshipCatalogProvider).Assembly
            .GetManifestResourceStream(ResourceName)
            ?? throw new InvalidDataException(
                $"The embedded relationship catalog resource '{ResourceName}' was not found.");

        return Parse(stream);
    }

    public static WindchillCodebeamerRelationshipCatalog Parse(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        WindchillCodebeamerRelationshipCatalog? catalog;
        try
        {
            catalog = JsonSerializer.Deserialize<WindchillCodebeamerRelationshipCatalog>(
                stream,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The relationship catalog contains invalid JSON.", exception);
        }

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
            rule.CanonicalType != CanonicalType ||
            rule.SourceApplication != SourceApplication ||
            rule.TargetApplication != TargetApplication ||
            rule.Direction != Direction ||
            rule.SourceFieldIds is null ||
            !rule.SourceFieldIds.SequenceEqual(SourceFieldIds, StringComparer.Ordinal) ||
            rule.TargetFieldIds is null ||
            !rule.TargetFieldIds.SequenceEqual(TargetFieldIds, StringComparer.Ordinal) ||
            rule.RelationshipBasis != RelationshipBasis)
        {
            throw new InvalidDataException(
                "The relationship catalog must contain only the approved Windchill-to-Codebeamer field wiring.");
        }

        return catalog;
    }
}
