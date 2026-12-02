using System.Text.Json;
using Lattice.AI.Runtime.Contracts.Relationships;

namespace Lattice.AI.Runtime.Relationships;

public sealed class WindchillSapRelationshipCatalogProvider
{
    private const string ResourceName =
        "Lattice.AI.Runtime.Relationships.windchill-sap-relationship-catalog.json";

    private static readonly HashSet<string> SupportedRuleIds = new(StringComparer.Ordinal)
    {
        "WC_SAP_PART_MATERIAL",
        "WC_SAP_PREFERRED_PRODUCT_CONTEXT",
        "WC_SAP_PART_TO_STOCK",
        "WC_CHANGE_TO_SAP_MOVEMENT",
        "WC_SAP_MATERIAL_TYPE_TAXONOMY",
    };

    public static WindchillSapRelationshipCatalog GetRequired()
    {
        using var stream = typeof(WindchillSapRelationshipCatalogProvider).Assembly
            .GetManifestResourceStream(ResourceName)
            ?? throw new InvalidDataException(
                $"The embedded relationship catalog resource '{ResourceName}' was not found.");

        return Parse(stream);
    }

    public static WindchillSapRelationshipCatalog Parse(Stream stream)
    {
        WindchillSapRelationshipCatalog? catalog;
        try
        {
            catalog = JsonSerializer.Deserialize<WindchillSapRelationshipCatalog>(
                stream,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The relationship catalog contains invalid JSON.", exception);
        }

        if (catalog is null ||
            catalog.Version != "windchill-sap-v1" ||
            catalog.Rules is null ||
            catalog.Rules.Count != SupportedRuleIds.Count)
        {
            throw new InvalidDataException("The relationship catalog has an invalid version or rule count.");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in catalog.Rules)
        {
            if (rule is null ||
                string.IsNullOrWhiteSpace(rule.RuleId) ||
                !SupportedRuleIds.Contains(rule.RuleId) ||
                !seen.Add(rule.RuleId) ||
                string.IsNullOrWhiteSpace(rule.RelationshipKind) ||
                string.IsNullOrWhiteSpace(rule.SourceApplication) ||
                string.IsNullOrWhiteSpace(rule.TargetApplication) ||
                string.IsNullOrWhiteSpace(rule.Direction) ||
                string.IsNullOrWhiteSpace(rule.Cardinality) ||
                string.IsNullOrWhiteSpace(rule.EvidenceStatus) ||
                string.IsNullOrWhiteSpace(rule.AllowedUse) ||
                string.IsNullOrWhiteSpace(rule.JoinStrategy) ||
                rule.SourceKinds is null || rule.SourceKinds.Count == 0 ||
                rule.TargetKinds is null || rule.TargetKinds.Count == 0 ||
                rule.FactualFieldIds is null || rule.FactualFieldIds.Count == 0 ||
                rule.Path is null || rule.Path.Count == 0 ||
                rule.Limitations is null ||
                rule.Provenance is null ||
                string.IsNullOrWhiteSpace(rule.Provenance.Title) ||
                string.IsNullOrWhiteSpace(rule.Provenance.Revision))
            {
                throw new InvalidDataException("The relationship catalog contains missing or unsupported rule metadata.");
            }

            if (ContainsGraphJoinStrategy(rule.JoinStrategy) ||
                rule.Path.Any(ContainsGraphJoinStrategy))
            {
                throw new InvalidDataException("Relationship catalog entries must not use graph-edge join strategies.");
            }
        }

        if (seen.Count != SupportedRuleIds.Count)
        {
            throw new InvalidDataException("The relationship catalog must contain every supported rule exactly once.");
        }

        return catalog;
    }

    private static bool ContainsGraphJoinStrategy(string value)
    {
        return value.Contains("graph", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("accepted-", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("traverse", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("-edge", StringComparison.OrdinalIgnoreCase);
    }
}
