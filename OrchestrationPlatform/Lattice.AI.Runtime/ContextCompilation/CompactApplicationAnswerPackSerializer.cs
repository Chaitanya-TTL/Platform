using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Lattice.AI.Runtime.Contracts.Answers;

namespace Lattice.AI.Runtime.ContextCompilation;

public sealed record CompactApplicationAnswerPack(
    string ApplicationKey,
    JsonElement Payload,
    IReadOnlyList<string> CandidateIds,
    IReadOnlyDictionary<string, string> AliasToOriginalId);

public static class CompactApplicationAnswerPackSerializer
{
    private const string Format = "compact-map-v1";

    private static readonly JsonSerializerOptions PackageJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly HashSet<string> MetadataFields = new(StringComparer.Ordinal)
    {
        "authorizationDecisionId",
        "authority",
        "freshness",
        "provider",
        "retrievalMethod",
        "schemaVersion",
        "sourceApplication",
        "sourceSystem",
        "sourceType"
    };

    private static readonly HashSet<string> ExactJsonFields = new(StringComparer.Ordinal)
    {
        "exactSourceValue",
        "exactValue",
        "normalizedValue"
    };

    private static readonly HashSet<string> PackTableFields = new(StringComparer.Ordinal)
    {
        "claims",
        "engineeringFacts",
        "applicationParticipation",
        "sourceEvidencePassages",
        "sources"
    };

    public static CompactApplicationAnswerPack Encode(ApplicationAnswerPack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);

        var source = JsonSerializer.SerializeToElement(pack.Package, PackageJsonOptions);
        var aliases = CreateAliases(pack, source);
        var fieldNames = new SortedSet<string>(StringComparer.Ordinal);
        CollectFieldNames(source, fieldNames);
        var fieldCodes = fieldNames
            .Select((name, index) => (name, code: "$" + ToBase36(index)))
            .ToDictionary(item => item.name, item => item.code, StringComparer.Ordinal);
        var metadataCatalog = CreateMetadataCatalog(source);
        var metadataFieldCodes = MetadataFields
            .Where(fieldCodes.ContainsKey)
            .Select(name => fieldCodes[name])
            .Order(StringComparer.Ordinal)
            .ToArray();

        var root = new JsonObject
        {
            ["v"] = Format,
            ["a"] = pack.ApplicationKey,
            ["ci"] = new JsonArray(pack.CandidateIds
                .Select(id => JsonValue.Create(aliases.Get("candidate", id)))
                .ToArray()),
            ["k"] = new JsonArray(fieldNames.Select(name => JsonValue.Create(name)).ToArray()),
            ["mc"] = new JsonArray(metadataCatalog.Values
                .Select(value => JsonValue.Create(value))
                .ToArray()),
            ["mk"] = new JsonArray(metadataFieldCodes.Select(code => JsonValue.Create(code)).ToArray()),
            ["cl"] = EncodeRows(source.GetProperty("claims"), "claimId", "claim", aliases, fieldCodes, metadataCatalog),
            ["fa"] = EncodeRows(
                source.GetProperty("engineeringFacts"),
                "factId",
                "fact",
                aliases,
                fieldCodes,
                metadataCatalog,
                pack.Package.EngineeringFacts
                    .Where(fact => fact.NormalizedValue.HasValue &&
                                   fact.NormalizedValue.Value.ValueKind == JsonValueKind.Null)
                    .Select(fact => fact.FactId)
                    .ToHashSet(StringComparer.Ordinal),
                pack.FactIdAliases),
            ["ap"] = EncodeRows(source.GetProperty("applicationParticipation"), "candidateId", "participation", aliases, fieldCodes, metadataCatalog),
            ["pa"] = EncodeRows(
                source.GetProperty("sourceEvidencePassages"),
                "passageId",
                "passage",
                aliases,
                fieldCodes,
                metadataCatalog,
                identityAliasesById: pack.PassageIdAliases),
            ["sr"] = EncodeRows(source.GetProperty("sources"), "evidenceId", "evidence", aliases, fieldCodes, metadataCatalog)
        };
        var packageFields = new JsonObject();
        foreach (var property in source.EnumerateObject())
        {
            if (PackTableFields.Contains(property.Name) || property.Value.ValueKind == JsonValueKind.Null)
                continue;
            packageFields[fieldCodes[property.Name]] =
                EncodeValue(property.Value, property.Name, aliases, fieldCodes, metadataCatalog);
        }
        root["p"] = packageFields;

        using var document = JsonDocument.Parse(root.ToJsonString());
        return new CompactApplicationAnswerPack(
            pack.ApplicationKey,
            document.RootElement.Clone(),
            Array.AsReadOnly(pack.CandidateIds.ToArray()),
            aliases.ToDictionary());
    }

    public static AnswerCandidate RestoreReferences(
        AnswerCandidate candidate,
        CompactApplicationAnswerPack pack)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(pack);

        var aliases = pack.AliasToOriginalId;
        return candidate with
        {
            Impacts = candidate.Impacts.Select(impact => impact with
            {
                ClaimId = Restore(impact.ClaimId, aliases),
                EvidenceIds = Restore(impact.EvidenceIds, aliases),
                SourceIds = Restore(impact.SourceIds, aliases)
            }).ToArray(),
            Facts = candidate.Facts.Select(fact => fact with
            {
                FactId = Restore(fact.FactId, aliases),
                EvidenceIds = Restore(fact.EvidenceIds, aliases),
                SourceIds = Restore(fact.SourceIds, aliases)
            }).ToArray(),
            ApplicationContexts = candidate.ApplicationContexts.Select(context => context with
            {
                CandidateId = Restore(context.CandidateId, aliases),
                EvidenceIds = Restore(context.EvidenceIds, aliases),
                SourceIds = Restore(context.SourceIds, aliases)
            }).ToArray(),
            SourceEvidence = candidate.SourceEvidence.Select(evidence => evidence with
            {
                PassageId = Restore(evidence.PassageId, aliases),
                EvidenceIds = Restore(evidence.EvidenceIds, aliases),
                SourceIds = Restore(evidence.SourceIds, aliases)
            }).ToArray()
        };
    }

    private static JsonArray EncodeRows(
        JsonElement rows,
        string identityField,
        string aliasType,
        AliasRegistry aliases,
        IReadOnlyDictionary<string, string> fieldCodes,
        MetadataCatalog metadataCatalog,
        IReadOnlySet<string>? preserveNullNormalizedValues = null,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? identityAliasesById = null)
    {
        var groupedRows = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        var result = new JsonArray();
        foreach (var row in rows.EnumerateArray())
        {
            var identity = row.GetProperty(identityField).GetString()!;
            var encoded = new JsonObject();
            foreach (var property in row.EnumerateObject())
            {
                if (property.Name == identityField ||
                    (property.Value.ValueKind == JsonValueKind.Null &&
                     !ShouldPreserveJsonNull(property.Name, identity, preserveNullNormalizedValues)))
                    continue;
                encoded[fieldCodes[property.Name]] =
                    EncodeValue(property.Value, property.Name, aliases, fieldCodes, metadataCatalog);
            }

            var contentKey = encoded.ToJsonString();
            if (!groupedRows.TryGetValue(contentKey, out var shared))
            {
                shared = encoded;
                shared["i"] = new JsonArray();
                groupedRows.Add(contentKey, shared);
                result.Add(shared);
            }
            ((JsonArray)shared["i"]!).Add(aliases.Get(aliasType, identity));
            if (identityAliasesById is not null && identityAliasesById.TryGetValue(identity, out var identityAliases))
            {
                foreach (var identityAlias in identityAliases)
                    ((JsonArray)shared["i"]!).Add(aliases.Get(aliasType, identityAlias));
            }
        }

        return result;
    }

    private static JsonNode? EncodeValue(
        JsonElement value,
        string? propertyName,
        AliasRegistry aliases,
        IReadOnlyDictionary<string, string> fieldCodes,
        MetadataCatalog metadataCatalog)
    {
        if (value.ValueKind == JsonValueKind.Null)
            return null;

        if (propertyName is not null && ExactJsonFields.Contains(propertyName))
            return JsonNode.Parse(value.GetRawText());

        if (propertyName is not null && value.ValueKind == JsonValueKind.String)
        {
            var id = value.GetString()!;
            var aliasType = propertyName switch
            {
                "claimId" => "claim",
                "factId" => "fact",
                "candidateId" => "participation",
                "passageId" => "passage",
                "evidenceId" => "evidence",
                "evidenceIds" => "evidence",
                "citationId" or "citationIds" => "citation",
                "recordId" or "parentRecordId" or "sourceRecordId" or "provenanceId" => "source",
                _ => null
            };
            if (aliasType is not null)
                return JsonValue.Create(aliases.Get(aliasType, id));

            if (MetadataFields.Contains(propertyName) &&
                metadataCatalog.TryGetIndex(id, out var metadataIndex))
                return new JsonObject
                {
                    ["@"] = JsonValue.Create(metadataIndex)
                };

            return JsonValue.Create(id);
        }

        if ((propertyName is "evidenceIds" or "citationIds") && value.ValueKind == JsonValueKind.Array)
        {
            var aliasType = propertyName == "evidenceIds" ? "evidence" : "citation";
            return new JsonArray(value.EnumerateArray()
                .Select(item => JsonValue.Create(aliases.Get(aliasType, item.GetString()!)))
                .ToArray());
        }

        return value.ValueKind switch
        {
            JsonValueKind.Object => EncodeObject(value, aliases, fieldCodes, metadataCatalog),
            JsonValueKind.Array => new JsonArray(value.EnumerateArray()
                .Select(item => EncodeValue(item, null, aliases, fieldCodes, metadataCatalog))
                .ToArray()),
            _ => JsonNode.Parse(value.GetRawText())
        };
    }

    private static JsonObject EncodeObject(
        JsonElement value,
        AliasRegistry aliases,
        IReadOnlyDictionary<string, string> fieldCodes,
        MetadataCatalog metadataCatalog)
    {
        var result = new JsonObject();
        foreach (var property in value.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Null &&
                property.Name is not ("exactSourceValue" or "exactValue"))
                continue;
            result[fieldCodes[property.Name]] =
                EncodeValue(property.Value, property.Name, aliases, fieldCodes, metadataCatalog);
        }
        return result;
    }

    private static bool ShouldPreserveJsonNull(
        string propertyName,
        string identity,
        IReadOnlySet<string>? preserveNullNormalizedValues) =>
        propertyName is "exactSourceValue" or "exactValue" ||
        propertyName == "normalizedValue" &&
        preserveNullNormalizedValues?.Contains(identity) == true;

    private static AliasRegistry CreateAliases(ApplicationAnswerPack pack, JsonElement package)
    {
        var ids = AliasRegistry.CreateEmptySets();
        foreach (var candidateId in pack.CandidateIds)
            ids["candidate"].Add(candidateId);

        RegisterRows(package, "claims", "claimId", "claim", ids);
        RegisterRows(package, "engineeringFacts", "factId", "fact", ids);
        foreach (var factAliases in pack.FactIdAliases.Values)
            ids["fact"].UnionWith(factAliases);
        RegisterRows(package, "applicationParticipation", "candidateId", "participation", ids);
        RegisterRows(package, "sourceEvidencePassages", "passageId", "passage", ids);
        foreach (var passageAliases in pack.PassageIdAliases.Values)
            ids["passage"].UnionWith(passageAliases);
        RegisterRows(package, "sources", "evidenceId", "evidence", ids);

        RegisterArrayIds(package, "claims", "evidenceIds", "evidence", ids);
        RegisterArrayIds(package, "engineeringFacts", "evidenceIds", "evidence", ids);
        RegisterArrayIds(package, "applicationParticipation", "evidenceIds", "evidence", ids);
        RegisterArrayIds(package, "sourceEvidencePassages", "evidenceIds", "evidence", ids);
        RegisterArrayIds(package, "engineeringFacts", "citationIds", "citation", ids);
        RegisterArrayIds(package, "applicationParticipation", "citationIds", "citation", ids);
        RegisterArrayIds(package, "sourceEvidencePassages", "citationIds", "citation", ids);
        RegisterArrayIds(package, "sources", "citationId", "citation", ids);
        RegisterSourceFields(package.GetProperty("sources"), ids);
        RegisterSourceFields(package.GetProperty("sourceEvidencePassages"), ids);
        return AliasRegistry.Create(ids);
    }

    private static void RegisterRows(
        JsonElement package,
        string arrayName,
        string idProperty,
        string aliasType,
        IDictionary<string, HashSet<string>> ids)
    {
        foreach (var row in package.GetProperty(arrayName).EnumerateArray())
            ids[aliasType].Add(row.GetProperty(idProperty).GetString()!);
    }

    private static void RegisterArrayIds(
        JsonElement package,
        string arrayName,
        string propertyName,
        string aliasType,
        IDictionary<string, HashSet<string>> ids)
    {
        foreach (var row in package.GetProperty(arrayName).EnumerateArray())
        {
            if (!row.TryGetProperty(propertyName, out var values))
                continue;

            if (values.ValueKind == JsonValueKind.Array)
            {
                foreach (var value in values.EnumerateArray())
                    ids[aliasType].Add(value.GetString()!);
            }
            else if (values.ValueKind == JsonValueKind.String)
            {
                ids[aliasType].Add(values.GetString()!);
            }
        }
    }

    private static void RegisterSourceFields(JsonElement rows, IDictionary<string, HashSet<string>> ids)
    {
        foreach (var row in rows.EnumerateArray())
        {
            foreach (var propertyName in new[] { "recordId", "parentRecordId", "sourceRecordId", "provenanceId" })
            {
                if (row.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String)
                    ids["source"].Add(value.GetString()!);
            }
        }
    }

    private static void CollectFieldNames(JsonElement value, ISet<string> names)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in value.EnumerateObject())
            {
                names.Add(property.Name);
                CollectFieldNames(property.Value, names);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
                CollectFieldNames(item, names);
        }
    }

    private static MetadataCatalog CreateMetadataCatalog(JsonElement package)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        CountMetadata(package, counts);
        return new MetadataCatalog(counts
            .Where(pair => pair.Value > 1)
            .Select(pair => pair.Key)
            .Order(StringComparer.Ordinal)
            .ToArray());
    }

    private static void CountMetadata(JsonElement value, IDictionary<string, int> counts, string? propertyName = null)
    {
        if (propertyName is not null &&
            MetadataFields.Contains(propertyName) &&
            value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString()!;
            counts[text] = counts.TryGetValue(text, out var count) ? count + 1 : 1;
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in value.EnumerateObject())
                CountMetadata(property.Value, counts, property.Name);
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
                CountMetadata(item, counts, propertyName);
        }
    }

    private static string Restore(string value, IReadOnlyDictionary<string, string> aliases) =>
        aliases.TryGetValue(value, out var original) ? original : value;

    private static IReadOnlyList<string> Restore(
        IReadOnlyList<string> values,
        IReadOnlyDictionary<string, string> aliases) =>
        values.Select(value => Restore(value, aliases)).ToArray();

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

    private sealed class MetadataCatalog(IReadOnlyList<string> values)
    {
        private readonly Dictionary<string, int> _indexes = values
            .Select((value, index) => (value, index))
            .ToDictionary(pair => pair.value, pair => pair.index, StringComparer.Ordinal);

        public IReadOnlyList<string> Values { get; } = values;

        public bool TryGetIndex(string value, out int index) => _indexes.TryGetValue(value, out index);
    }

    private sealed class AliasRegistry(IReadOnlyDictionary<string, string> aliases,
        IReadOnlyDictionary<(string Type, string Id), string> aliasesById)
    {
        public string Get(string type, string id) =>
            aliasesById.TryGetValue((type, id), out var alias) ? alias : id;

        public Dictionary<string, string> ToDictionary() =>
            new(aliases, StringComparer.Ordinal);

        public static Dictionary<string, HashSet<string>> CreateEmptySets() =>
            AliasPrefixes.Keys.ToDictionary(
                type => type,
                _ => new HashSet<string>(StringComparer.Ordinal),
                StringComparer.Ordinal);

        public static AliasRegistry Create(IReadOnlyDictionary<string, HashSet<string>> ids)
        {
            var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
            var aliasesById = new Dictionary<(string Type, string Id), string>();
            foreach (var (type, prefix) in AliasPrefixes.OrderBy(pair => pair.Value, StringComparer.Ordinal))
            {
                var index = 0;
                foreach (var id in ids[type].Order(StringComparer.Ordinal))
                {
                    var alias = prefix + ToBase36(index++);
                    aliases.Add(alias, id);
                    aliasesById.Add((type, id), alias);
                }
            }
            return new AliasRegistry(aliases, aliasesById);
        }
    }

    private static readonly IReadOnlyDictionary<string, string> AliasPrefixes =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["candidate"] = "ca",
            ["claim"] = "cl",
            ["fact"] = "fa",
            ["participation"] = "ap",
            ["passage"] = "pa",
            ["evidence"] = "ev",
            ["citation"] = "ci",
            ["source"] = "sr"
        };
}
