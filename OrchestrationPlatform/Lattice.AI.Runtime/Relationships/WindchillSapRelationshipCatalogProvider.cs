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

    private static readonly IReadOnlyDictionary<string, string> RequiredEvidenceStatuses =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["WC_SAP_PART_MATERIAL"] = "project-assumption",
            ["WC_SAP_PREFERRED_PRODUCT_CONTEXT"] = "unverified-context",
            ["WC_SAP_PART_TO_STOCK"] = "source-authoritative",
            ["WC_CHANGE_TO_SAP_MOVEMENT"] = "non-causal",
            ["WC_SAP_MATERIAL_TYPE_TAXONOMY"] = "mapping-required",
        };

    private static readonly IReadOnlyDictionary<string, string> RequiredJoinStrategies =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["WC_SAP_PART_MATERIAL"] = "bounded-target-record-resolution",
            ["WC_SAP_PREFERRED_PRODUCT_CONTEXT"] = "preferred-product-id-equality",
            ["WC_SAP_PART_TO_STOCK"] = "bounded-target-record-resolution",
            ["WC_CHANGE_TO_SAP_MOVEMENT"] = "bounded-target-record-resolution-after-affected-part-selection",
            ["WC_SAP_MATERIAL_TYPE_TAXONOMY"] = "governed-taxonomy-mapping",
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
            catalog.Version != "windchill-sap-v2" ||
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

            if (!RequiredEvidenceStatuses.TryGetValue(rule.RuleId, out var requiredStatus) ||
                rule.EvidenceStatus != requiredStatus)
            {
                throw new InvalidDataException(
                    $"Relationship rule '{rule.RuleId}' does not preserve its required evidence status.");
            }

            if (!RequiredJoinStrategies.TryGetValue(rule.RuleId, out var requiredJoinStrategy) ||
                rule.JoinStrategy != requiredJoinStrategy)
            {
                throw new InvalidDataException(
                    $"Relationship rule '{rule.RuleId}' does not preserve its required join strategy.");
            }

            if (rule.RuleId == "WC_SAP_PREFERRED_PRODUCT_CONTEXT" && !rule.JoinEligible)
            {
                throw new InvalidDataException("Preferred-product context must remain available for bounded record resolution.");
            }

            if (rule.RuleId == "WC_SAP_PART_MATERIAL")
            {
                var resolution = rule.Resolution;
                var expectedResolutionOrder = new[]
                {
                    "accepted-relationship-evidence",
                    "shared-subject-representative",
                    "exact-supported-identity-fields",
                    "exact-shared-preferred-product-id",
                    "high-confidence-fuzzy-product-identity",
                };
                if (rule.RelationshipKind != "REPRESENTS_SAME_PRODUCT" ||
                    rule.RelationshipBasis != "approved-project-assumption" ||
                    !rule.JoinEligible ||
                    rule.ResolutionOrder is null ||
                    !rule.ResolutionOrder.SequenceEqual(expectedResolutionOrder, StringComparer.Ordinal) ||
                    resolution is null ||
                    resolution.TargetCanonicalKinds is null ||
                    resolution.TargetCanonicalKinds.Count == 0 ||
                    resolution.TargetCanonicalKinds.Any(string.IsNullOrWhiteSpace) ||
                    resolution.ExactIdentityFieldPairs is null ||
                    resolution.ExactIdentityFieldPairs.Count == 0 ||
                    resolution.ExactIdentityFieldPairs.Any(pair =>
                        pair is null ||
                        string.IsNullOrWhiteSpace(pair.SourceProperty) ||
                        string.IsNullOrWhiteSpace(pair.TargetProperty)) ||
                    resolution.FuzzyIdentityFieldPairs is null ||
                    resolution.FuzzyIdentityFieldPairs.Count == 0 ||
                    resolution.FuzzyIdentityFieldPairs.Any(pair =>
                        pair is null ||
                        string.IsNullOrWhiteSpace(pair.SourceProperty) ||
                        string.IsNullOrWhiteSpace(pair.TargetProperty)) ||
                    string.IsNullOrWhiteSpace(resolution.PreferredProductIdProperty) ||
                    resolution.MinimumFuzzyScore is <= 0 or > 1 ||
                    resolution.AmbiguityScoreDelta is < 0 or > 1)
                {
                    throw new InvalidDataException(
                        "The Part-to-Material rule must preserve the approved relationship semantics and configured record-resolution order.");
                }
            }

            if (rule.RuleId == "WC_SAP_MATERIAL_TYPE_TAXONOMY")
            {
                if (rule.JoinEligible ||
                    rule.TaxonomyMappingRequired != true)
                {
                    throw new InvalidDataException(
                        "Material-type taxonomy resolution must require a governed mapping and remain non-join-eligible.");
                }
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
        var normalized = value
            .Replace("-", " ", StringComparison.Ordinal)
            .Replace("_", " ", StringComparison.Ordinal)
            .ToLowerInvariant();

        return normalized.Contains("graph", StringComparison.Ordinal) ||
               normalized.Contains("lattice", StringComparison.Ordinal) ||
               normalized.Contains("accepted", StringComparison.Ordinal) ||
               normalized.Contains("traverse", StringComparison.Ordinal) ||
               normalized.Contains("edge", StringComparison.Ordinal);
    }
}
