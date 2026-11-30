using System.Text.Json;

namespace Lattice.AI.Runtime.Contracts.FactEvidence;

public sealed record FactualFieldDefinition(
    string FieldId,
    string SourceApplication,
    IReadOnlyList<string> CanonicalEntityKinds,
    IReadOnlyList<string> NativeRecordKinds,
    IReadOnlyList<string> SourceFieldNames,
    IReadOnlyList<string> SourceDisplayLabels,
    string DisplayLabel,
    IReadOnlyList<string> Aliases,
    string? ValueType,
    string UnitPolicy,
    string CurrencyPolicy,
    IReadOnlyList<string> TemporalFields,
    bool EvidenceRequired,
    bool CitationRequired)
{
    public string? FactRole { get; init; }
    public bool? Repeatable { get; init; }
    public bool? NormalizationAllowed { get; init; }
    public IReadOnlyList<string>? RequiredContextDimensions { get; init; }
    public string? FreshnessRequirement { get; init; }
    public IReadOnlyList<string>? ConflictScope { get; init; }
}

public sealed record FactualRecordLabels(
    string SourceApplication,
    string CanonicalEntityKind,
    IReadOnlyList<string> Labels);

public sealed record FactualFieldRegistryDocument(
    string Version,
    IReadOnlyList<FactualFieldDefinition> Fields,
    IReadOnlyList<FactualRecordLabels> RecordLabels);

public sealed class FactualFieldRegistry(FactualFieldRegistryDocument document)
{
    private const string ResourceName =
        "Lattice.AI.Runtime.Contracts.FactEvidence.factual-field-registry.v1.json";

    public string Version => document.Version;

    public IReadOnlyList<FactualFieldDefinition> Fields => document.Fields;

    public IReadOnlyList<FactualRecordLabels> RecordLabels => document.RecordLabels;

    public static FactualFieldRegistry Load()
    {
        using var stream = typeof(FactualFieldRegistry).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"The embedded factual field registry resource '{ResourceName}' was not found.");

        var document = JsonSerializer.Deserialize<FactualFieldRegistryDocument>(
            stream,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("The embedded factual field registry is empty.");

        if (string.IsNullOrWhiteSpace(document.Version) ||
            document.Fields.Count == 0 ||
            document.RecordLabels.Count == 0 ||
            document.Fields.Any(field =>
                field is null ||
                string.IsNullOrWhiteSpace(field.FieldId) ||
                string.IsNullOrWhiteSpace(field.SourceApplication) ||
                field.CanonicalEntityKinds is null ||
                field.NativeRecordKinds is null ||
                field.SourceFieldNames is null ||
                field.SourceDisplayLabels is null ||
                string.IsNullOrWhiteSpace(field.DisplayLabel) ||
                field.Aliases is null ||
                field.UnitPolicy is null ||
                field.CurrencyPolicy is null ||
                field.TemporalFields is null) ||
            document.RecordLabels.Any(record =>
                record is null ||
                string.IsNullOrWhiteSpace(record.SourceApplication) ||
                string.IsNullOrWhiteSpace(record.CanonicalEntityKind) ||
                record.Labels is null) ||
            document.Fields.Select(field => field.FieldId).Distinct(StringComparer.Ordinal).Count() !=
                document.Fields.Count)
        {
            throw new InvalidOperationException("The embedded factual field registry is incomplete.");
        }

        return new FactualFieldRegistry(document);
    }

    public IReadOnlyList<FactualFieldDefinition> FindByAlias(string alias)
    {
        if (string.IsNullOrWhiteSpace(alias))
        {
            return [];
        }

        return document.Fields
            .Where(field =>
                field.Aliases
                    .Concat(field.SourceFieldNames)
                    .Concat(field.SourceDisplayLabels)
                    .Append(field.DisplayLabel)
                    .Contains(alias.Trim(), StringComparer.OrdinalIgnoreCase))
            .ToArray();
    }

    public IReadOnlyList<FactualFieldDefinition> FindById(string fieldId) =>
        document.Fields
            .Where(field => string.Equals(field.FieldId, fieldId, StringComparison.Ordinal))
            .ToArray();
}
