using System.Text;
using System.Text.Json;
using Lattice.AI.Runtime.Contracts.Generation;
using Lattice.AI.Runtime.Generation;

namespace Lattice.AI.Runtime.Prompts;

public sealed record PromptRepetitionMetrics(
    int RepeatedContentCount,
    long RepeatedContentUtf8Bytes,
    int RepeatedContentEstimatedTokens,
    int RepeatedEnvelopeCount,
    long RepeatedEnvelopeUtf8Bytes,
    int RepeatedEnvelopeEstimatedTokens,
    int RepeatedContextMetadataCount,
    long RepeatedContextMetadataUtf8Bytes,
    int RepeatedContextMetadataEstimatedTokens,
    int RepeatedSourceMetadataCount,
    long RepeatedSourceMetadataUtf8Bytes,
    int RepeatedSourceMetadataEstimatedTokens,
    int RepeatedProvenanceCount,
    long RepeatedProvenanceUtf8Bytes,
    int RepeatedProvenanceEstimatedTokens);

public sealed class PromptStageRepetitionTracker(string? tokenizerModelName)
{
    private static readonly string[] ContentArrays =
    [
        "claims",
        "engineeringFacts",
        "applicationParticipation",
        "sourceEvidencePassages"
    ];

    private static readonly HashSet<string> ContextArrays = new(StringComparer.Ordinal)
    {
        "claims",
        "sources",
        "engineeringFacts",
        "applicationParticipation",
        "sourceEvidencePassages"
    };

    private static readonly HashSet<string> SourceReferenceFields = new(StringComparer.Ordinal)
    {
        "evidenceId",
        "sourceType",
        "sourceSystem",
        "recordId",
        "revision",
        "location",
        "deepLink",
        "authority",
        "provider",
        "observedAt"
    };

    private static readonly HashSet<string> PassageSourceFields = new(StringComparer.Ordinal)
    {
        "parentRecordId",
        "sourceApplication",
        "sourceRecordId",
        "canonicalEntityIds",
        "sourceRevision",
        "sourceFieldName",
        "location",
        "deepLink",
        "sourceTimestamp",
        "capturedAt",
        "effectiveAt",
        "validFrom",
        "validTo",
        "freshness",
        "snapshotLifecycle",
        "snapshotCompleteness",
        "sourceExtractionStatuses",
        "sourceOperations"
    };

    private readonly HashSet<string> _contentPayloads = new(StringComparer.Ordinal);
    private readonly HashSet<string> _envelopePayloads = new(StringComparer.Ordinal);
    private readonly HashSet<string> _contextMetadataPayloads = new(StringComparer.Ordinal);
    private readonly HashSet<string> _sourceMetadataPayloads = new(StringComparer.Ordinal);
    private readonly HashSet<string> _provenancePayloads = new(StringComparer.Ordinal);
    private int _repeatedContentCount;
    private long _repeatedContentUtf8Bytes;
    private int _repeatedContentEstimatedTokens;
    private int _repeatedEnvelopeCount;
    private long _repeatedEnvelopeUtf8Bytes;
    private int _repeatedEnvelopeEstimatedTokens;
    private int _repeatedContextMetadataCount;
    private long _repeatedContextMetadataUtf8Bytes;
    private int _repeatedContextMetadataEstimatedTokens;
    private int _repeatedSourceMetadataCount;
    private long _repeatedSourceMetadataUtf8Bytes;
    private int _repeatedSourceMetadataEstimatedTokens;
    private int _repeatedProvenanceCount;
    private long _repeatedProvenanceUtf8Bytes;
    private int _repeatedProvenanceEstimatedTokens;

    public PromptRepetitionMetrics Observe(ModelRequest modelRequest)
    {
        ArgumentNullException.ThrowIfNull(modelRequest);
        ArgumentNullException.ThrowIfNull(modelRequest.Messages);
        var userMessage = modelRequest.Messages.LastOrDefault(message => message.Role == "user")
            ?? throw new ArgumentException("The model request must contain a user message.", nameof(modelRequest));

        using var document = JsonDocument.Parse(userMessage.Content);
        var root = document.RootElement;
        if (root.TryGetProperty("compactPack", out var compactPack))
            return ObserveCompactMap(root, compactPack);

        var contextPackage = root.GetProperty("contextPackage");
        RecordRepeated(
            SerializeObjectProperties(
                root,
                propertyName => propertyName is not "contextPackage" and not "packageId"),
            new HashSet<string>(StringComparer.Ordinal),
            _envelopePayloads,
            ref _repeatedEnvelopeCount,
            ref _repeatedEnvelopeUtf8Bytes,
            ref _repeatedEnvelopeEstimatedTokens);
        RecordRepeated(
            SerializeObjectProperties(
                contextPackage,
                propertyName => propertyName != "packageId" && !ContextArrays.Contains(propertyName)),
            new HashSet<string>(StringComparer.Ordinal),
            _contextMetadataPayloads,
            ref _repeatedContextMetadataCount,
            ref _repeatedContextMetadataUtf8Bytes,
            ref _repeatedContextMetadataEstimatedTokens);
        var contentInStage = new HashSet<string>(StringComparer.Ordinal);
        foreach (var arrayName in ContentArrays)
        {
            if (!contextPackage.TryGetProperty(arrayName, out var array) ||
                array.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var item in array.EnumerateArray())
            {
                RecordRepeated(
                    item.GetRawText(),
                    contentInStage,
                    _contentPayloads,
                    ref _repeatedContentCount,
                    ref _repeatedContentUtf8Bytes,
                    ref _repeatedContentEstimatedTokens);
            }
        }

        var sourceMetadataInStage = new HashSet<string>(StringComparer.Ordinal);
        if (contextPackage.TryGetProperty("sources", out var sources) &&
            sources.ValueKind == JsonValueKind.Array)
        {
            foreach (var source in sources.EnumerateArray())
            {
                RecordRepeated(
                    SerializeObjectProperties(source, SourceReferenceFields.Contains),
                    sourceMetadataInStage,
                    _sourceMetadataPayloads,
                    ref _repeatedSourceMetadataCount,
                    ref _repeatedSourceMetadataUtf8Bytes,
                    ref _repeatedSourceMetadataEstimatedTokens);
            }
        }

        if (contextPackage.TryGetProperty("sourceEvidencePassages", out var passages) &&
            passages.ValueKind == JsonValueKind.Array)
        {
            foreach (var passage in passages.EnumerateArray())
            {
                    RecordRepeated(
                        SerializeObjectProperties(passage, PassageSourceFields.Contains),
                        sourceMetadataInStage,
                        _sourceMetadataPayloads,
                        ref _repeatedSourceMetadataCount,
                        ref _repeatedSourceMetadataUtf8Bytes,
                        ref _repeatedSourceMetadataEstimatedTokens);
            }
        }

        var provenanceInStage = new HashSet<string>(StringComparer.Ordinal);
        RecordProvenance(
            contextPackage,
            provenanceInStage,
            _provenancePayloads,
            ref _repeatedProvenanceCount,
            ref _repeatedProvenanceUtf8Bytes,
            ref _repeatedProvenanceEstimatedTokens);

        return new PromptRepetitionMetrics(
            _repeatedContentCount,
            _repeatedContentUtf8Bytes,
            _repeatedContentEstimatedTokens,
            _repeatedEnvelopeCount,
            _repeatedEnvelopeUtf8Bytes,
            _repeatedEnvelopeEstimatedTokens,
            _repeatedContextMetadataCount,
            _repeatedContextMetadataUtf8Bytes,
            _repeatedContextMetadataEstimatedTokens,
            _repeatedSourceMetadataCount,
            _repeatedSourceMetadataUtf8Bytes,
            _repeatedSourceMetadataEstimatedTokens,
            _repeatedProvenanceCount,
            _repeatedProvenanceUtf8Bytes,
            _repeatedProvenanceEstimatedTokens);
    }

    private PromptRepetitionMetrics ObserveCompactMap(JsonElement root, JsonElement compactPack)
    {
        RecordRepeated(
            SerializeObjectProperties(root, propertyName => propertyName != "compactPack"),
            new HashSet<string>(StringComparer.Ordinal),
            _envelopePayloads,
            ref _repeatedEnvelopeCount,
            ref _repeatedEnvelopeUtf8Bytes,
            ref _repeatedEnvelopeEstimatedTokens);

        var fieldCodes = compactPack.GetProperty("k")
            .EnumerateArray()
            .Select((field, index) => (Name: field.GetString()!, Code: "$" + ToBase36(index)))
            .ToDictionary(item => item.Name, item => item.Code, StringComparer.Ordinal);
        fieldCodes.TryGetValue("packageId", out var packageIdCode);
        var compactMetadata = SerializeObjectProperties(
                compactPack,
                propertyName => propertyName is not ("ci" or "cl" or "fa" or "ap" or "pa" or "sr" or "p"))
            + SerializeObjectProperties(compactPack.GetProperty("p"), propertyName => propertyName != packageIdCode);
        RecordRepeated(
            compactMetadata,
            new HashSet<string>(StringComparer.Ordinal),
            _contextMetadataPayloads,
            ref _repeatedContextMetadataCount,
            ref _repeatedContextMetadataUtf8Bytes,
            ref _repeatedContextMetadataEstimatedTokens);

        var contentInStage = new HashSet<string>(StringComparer.Ordinal);
        foreach (var arrayName in new[] { "cl", "fa", "ap", "pa" })
        {
            if (!compactPack.TryGetProperty(arrayName, out var array) ||
                array.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var item in array.EnumerateArray())
            {
                RecordRepeated(
                    item.GetRawText(),
                    contentInStage,
                    _contentPayloads,
                    ref _repeatedContentCount,
                    ref _repeatedContentUtf8Bytes,
                    ref _repeatedContentEstimatedTokens);
            }
        }

        var namesByCode = fieldCodes.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);
        var sourceReferenceCodes = SourceReferenceFields
            .Where(fieldCodes.ContainsKey)
            .Select(field => fieldCodes[field])
            .ToHashSet(StringComparer.Ordinal);
        var passageSourceCodes = PassageSourceFields
            .Where(fieldCodes.ContainsKey)
            .Select(field => fieldCodes[field])
            .ToHashSet(StringComparer.Ordinal);
        var sourceMetadataInStage = new HashSet<string>(StringComparer.Ordinal);
        RecordCompactSourceMetadata(
            compactPack,
            "sr",
            sourceReferenceCodes,
            sourceMetadataInStage);
        RecordCompactSourceMetadata(
            compactPack,
            "pa",
            passageSourceCodes,
            sourceMetadataInStage);

        var provenanceInStage = new HashSet<string>(StringComparer.Ordinal);
        RecordCompactProvenance(
            compactPack,
            namesByCode,
            provenanceInStage,
            _provenancePayloads,
            ref _repeatedProvenanceCount,
            ref _repeatedProvenanceUtf8Bytes,
            ref _repeatedProvenanceEstimatedTokens);

        return new PromptRepetitionMetrics(
            _repeatedContentCount,
            _repeatedContentUtf8Bytes,
            _repeatedContentEstimatedTokens,
            _repeatedEnvelopeCount,
            _repeatedEnvelopeUtf8Bytes,
            _repeatedEnvelopeEstimatedTokens,
            _repeatedContextMetadataCount,
            _repeatedContextMetadataUtf8Bytes,
            _repeatedContextMetadataEstimatedTokens,
            _repeatedSourceMetadataCount,
            _repeatedSourceMetadataUtf8Bytes,
            _repeatedSourceMetadataEstimatedTokens,
            _repeatedProvenanceCount,
            _repeatedProvenanceUtf8Bytes,
            _repeatedProvenanceEstimatedTokens);
    }

    private void RecordCompactSourceMetadata(
        JsonElement compactPack,
        string arrayName,
        IReadOnlySet<string> includedCodes,
        HashSet<string> sourceMetadataInStage)
    {
        if (!compactPack.TryGetProperty(arrayName, out var rows) ||
            rows.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var row in rows.EnumerateArray())
        {
            RecordRepeated(
                SerializeObjectProperties(row, includedCodes.Contains),
                sourceMetadataInStage,
                _sourceMetadataPayloads,
                ref _repeatedSourceMetadataCount,
                ref _repeatedSourceMetadataUtf8Bytes,
                ref _repeatedSourceMetadataEstimatedTokens);
        }
    }

    private void RecordCompactProvenance(
        JsonElement element,
        IReadOnlyDictionary<string, string> namesByCode,
        HashSet<string> provenanceInStage,
        HashSet<string> provenanceAcrossStages,
        ref int count,
        ref long utf8Bytes,
        ref int estimatedTokens)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (namesByCode.TryGetValue(property.Name, out var name) &&
                    name is "provenance" or "provenanceId")
                {
                    RecordRepeated(
                        property.Value.GetRawText(),
                        provenanceInStage,
                        provenanceAcrossStages,
                        ref count,
                        ref utf8Bytes,
                        ref estimatedTokens);
                }

                RecordCompactProvenance(
                    property.Value,
                    namesByCode,
                    provenanceInStage,
                    provenanceAcrossStages,
                    ref count,
                    ref utf8Bytes,
                    ref estimatedTokens);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                RecordCompactProvenance(
                    item,
                    namesByCode,
                    provenanceInStage,
                    provenanceAcrossStages,
                    ref count,
                    ref utf8Bytes,
                    ref estimatedTokens);
            }
        }
    }

    private static string ToBase36(int value)
    {
        const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
        if (value == 0)
            return "0";
        var builder = new StringBuilder();
        while (value > 0)
        {
            builder.Insert(0, digits[value % digits.Length]);
            value /= digits.Length;
        }
        return builder.ToString();
    }

    private static string SerializeObjectProperties(
        JsonElement element,
        Func<string, bool> includeProperty)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in element.EnumerateObject())
                {
                    if (!includeProperty(property.Name))
                    {
                        continue;
                    }

                    writer.WritePropertyName(property.Name);
                    property.Value.WriteTo(writer);
                }
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private void RecordProvenance(
        JsonElement element,
        HashSet<string> provenanceInStage,
        HashSet<string> provenanceAcrossStages,
        ref int count,
        ref long utf8Bytes,
        ref int estimatedTokens)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.Name is "provenance" or "provenanceId")
                {
                    RecordRepeated(
                        property.Value.GetRawText(),
                        provenanceInStage,
                        provenanceAcrossStages,
                        ref count,
                        ref utf8Bytes,
                        ref estimatedTokens);
                }

                RecordProvenance(
                    property.Value,
                    provenanceInStage,
                    provenanceAcrossStages,
                    ref count,
                    ref utf8Bytes,
                    ref estimatedTokens);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                RecordProvenance(
                    item,
                    provenanceInStage,
                    provenanceAcrossStages,
                    ref count,
                    ref utf8Bytes,
                    ref estimatedTokens);
            }
        }
    }

    private void RecordRepeated(
        string payload,
        HashSet<string> payloadsInStage,
        HashSet<string> payloadsAcrossStages,
        ref int count,
        ref long utf8Bytes,
        ref int estimatedTokens)
    {
        if (!payloadsInStage.Add(payload))
        {
            return;
        }

        if (payloadsAcrossStages.Add(payload))
        {
            return;
        }

        count++;
        utf8Bytes += Encoding.UTF8.GetByteCount(payload);
        estimatedTokens += ModelInputTokenBudget.EstimateTextTokens(payload, tokenizerModelName);
    }
}
