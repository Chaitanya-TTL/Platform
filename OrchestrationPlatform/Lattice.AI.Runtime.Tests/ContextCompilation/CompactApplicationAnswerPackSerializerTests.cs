using System.Text.Json;
using Lattice.AI.Runtime.ContextCompilation;
using Lattice.AI.Runtime.Contracts.Answers;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Relationships;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;
using Lattice.AI.Runtime.Relationships;

namespace Lattice.AI.Runtime.Tests.ContextCompilation;

public sealed class CompactApplicationAnswerPackSerializerTests
{
    [Fact]
    public void Encode_PreservesTypedValuesAndAllCandidateFields()
    {
        var pack = CreatePack();

        var compact = CompactApplicationAnswerPackSerializer.Encode(pack);
        var values = StringValues(compact.Payload);
        var facts = compact.Payload.GetProperty("fa");

        Assert.Equal("compact-map-v1", compact.Payload.GetProperty("v").GetString());
        Assert.Contains("The claim statement", values);
        Assert.Contains("Synthetic field", values);
        Assert.Contains("Metric", values);
        Assert.Contains("gather", values);
        Assert.Contains("Succeeded", values);
        Assert.Contains("Complete source passage text.", values);
        Assert.Contains("source-provenance", compact.AliasToOriginalId.Values);
        Assert.Equal(JsonValueKind.Number, FindExactValue(facts).GetProperty("amount").ValueKind);
        Assert.Equal(0, FindExactValue(facts).GetProperty("amount").GetInt32());
        Assert.Equal(pack.CandidateIds.Count, compact.Payload.GetProperty("ci").GetArrayLength());
    }

    [Fact]
    public void Encode_AliasesEveryCandidateEvidenceCitationAndSourceReference()
    {
        var pack = CreatePack();

        var compact = CompactApplicationAnswerPackSerializer.Encode(pack);

        var originalIds = new[]
        {
            "claim:claim-1", "fact:fact-1", "application:participation-1", "passage:passage-1",
            "claim-1", "fact-1", "participation-1", "passage-1",
            "fact-evidence", "participation-evidence", "passage-evidence",
            "fact-citation", "participation-citation", "passage-citation",
            "source-reference", "record-4", "reference-provenance"
        };
        var aliasMap = compact.AliasToOriginalId;
        Assert.All(originalIds, id => Assert.Contains(id, aliasMap.Values));
        Assert.Equal(aliasMap.Count, aliasMap.Keys.Distinct(StringComparer.Ordinal).Count());

        var sourceRow = Assert.Single(compact.Payload.GetProperty("sr").EnumerateArray(), row =>
            row.GetProperty("i").EnumerateArray().Any(alias =>
                aliasMap[alias.GetString()!] == "source-reference"));
        var sourceEvidenceAlias = Assert.Single(sourceRow.GetProperty("i").EnumerateArray()).GetString()!;
        Assert.StartsWith("ev", sourceEvidenceAlias);
        Assert.Equal("source-reference", aliasMap[sourceEvidenceAlias]);
        Assert.DoesNotContain(aliasMap, pair =>
            pair.Key.StartsWith("sr", StringComparison.Ordinal) && pair.Value == "source-reference");

        var strings = StringValues(compact.Payload).ToHashSet(StringComparer.Ordinal);
        Assert.All(aliasMap.Keys, alias => Assert.Contains(alias, strings));
        Assert.DoesNotContain(originalIds, id => strings.Contains(id));
        Assert.All(new[] { "ca", "cl", "fa", "ap", "pa", "ev", "ci", "sr" },
            prefix => Assert.Contains(aliasMap.Keys, alias => alias.StartsWith(prefix, StringComparison.Ordinal)));
        Assert.Equal(pack.CandidateIds, compact.CandidateIds);
    }

    [Fact]
    public void Encode_PreservesRelationshipRulesAndAliasesTheirEvidenceReferences()
    {
        var fact = Fact("relationship-fact", "\"3\"") with
        {
            EvidenceIds = ["relationship-fact-evidence"],
            CitationIds = ["relationship-fact-citation"]
        };
        var mapping = new WindchillSapRelationshipMappingEvidence(
            "mapping-1",
            "WC_SAP_PART_TO_STOCK",
            "Windchill",
            "part-1",
            "SAP",
            "material-1",
            ["mapping-evidence"],
            ["mapping-citation"],
            fact.Provenance);
        var rule = WindchillSapRelationshipCatalogProvider.GetRequired().Rules
            .Single(candidate => candidate.RuleId == mapping.RuleId);
        var relationshipContext = new WindchillSapRelationshipContextBlock(
            "windchill-sap-v2",
            [new WindchillSapRelationshipRuleContext(rule, "resolved", [mapping], [fact])]);
        var basePack = CreatePack();
        var package = basePack.Package with
        {
            EngineeringFacts = [fact],
            RelationshipContext = relationshipContext,
            Sources = basePack.Package.Sources.Append(new EvidenceSourceReference(
                "mapping-evidence",
                "relationship-mapping",
                "Windchill-SAP",
                "mapping-1",
                null,
                null,
                null,
                "mapping-provenance",
                "decision-1",
                "mapping-citation")).ToArray()
        };

        var compact = CompactApplicationAnswerPackSerializer.Encode(
            new ApplicationAnswerPack("cross-application", package, ["fact:relationship-fact"]));
        var values = StringValues(compact.Payload);

        Assert.Contains("WC_SAP_PART_TO_STOCK", values);
        Assert.Contains("mapping-1", values);
        Assert.DoesNotContain("relationship-fact", values);
        Assert.DoesNotContain("relationship-fact-evidence", values);
        Assert.DoesNotContain("relationship-fact-citation", values);
        Assert.DoesNotContain("mapping-evidence", values);
        Assert.DoesNotContain("mapping-citation", values);
        Assert.Contains(compact.AliasToOriginalId, pair => pair.Value == "relationship-fact");
        Assert.Contains(compact.AliasToOriginalId, pair => pair.Value == "relationship-fact-evidence");
        Assert.Contains(compact.AliasToOriginalId, pair => pair.Value == "relationship-fact-citation");
        Assert.Contains(compact.AliasToOriginalId, pair => pair.Value == "mapping-evidence");
        Assert.Contains(compact.AliasToOriginalId, pair => pair.Value == "mapping-citation");
        Assert.DoesNotContain(compact.AliasToOriginalId, pair => pair.Value == "WC_SAP_PART_TO_STOCK");
    }

    [Fact]
    public void Encode_SharesOnlyRowsWithEqualNonIdentityContentAndProvenance()
    {
        var first = Fact("fact-a", "\"same-value\"");
        var second = first with { FactId = "fact-b" };
        var pack = CreatePack(facts: [first, second]);

        var compact = CompactApplicationAnswerPackSerializer.Encode(pack);
        var rows = compact.Payload.GetProperty("fa");

        Assert.Equal(1, rows.GetArrayLength());
        var aliases = rows[0].GetProperty("i").EnumerateArray()
            .Select(item => item.GetString()).ToArray();
        Assert.Equal(2, aliases.Length);
        Assert.All(aliases, alias => Assert.Contains(alias!, compact.AliasToOriginalId.Keys));

        var catalog = compact.Payload.GetProperty("mc").EnumerateArray()
            .Select(item => item.GetString()).ToArray();
        var sapIndex = Array.IndexOf(catalog, "SAP");
        Assert.True(sapIndex >= 0);
        Assert.True(ContainsCatalogReference(compact.Payload, sapIndex));
    }

    [Fact]
    public void Encode_KeepsDifferentProvenanceAndConflictingValuesSeparate()
    {
        var first = Fact("fact-a", "10");
        var conflictingValue = Fact("fact-b", "11");
        var conflictingProvenance = first with
        {
            FactId = "fact-c",
            Provenance = first.Provenance with { Provider = "different-provider" }
        };
        var pack = CreatePack(facts: [first, conflictingValue, conflictingProvenance]);

        var compact = CompactApplicationAnswerPackSerializer.Encode(pack);

        Assert.Equal(3, compact.Payload.GetProperty("fa").GetArrayLength());
        Assert.Equal(3, compact.CandidateIds.Count(id => id.StartsWith("fact:", StringComparison.Ordinal)));
        Assert.Equal(3, compact.AliasToOriginalId.Values.Count(id =>
            id is "fact-a" or "fact-b" or "fact-c"));
    }

    [Fact]
    public void Encode_PreservesNullEmptyZeroFalseAndArrayOrder()
    {
        using var value = JsonDocument.Parse("[0,null,false,\"\"]");
        var fact = Fact("fact-types", value.RootElement.GetRawText()) with
        {
            Unit = "",
            NormalizedValue = null
        };
        using var explicitNull = JsonDocument.Parse("null");
        var nullFact = Fact("fact-null", "null") with
        {
            NormalizedValue = explicitNull.RootElement.Clone()
        };

        var compact = CompactApplicationAnswerPackSerializer.Encode(CreatePack(facts: [fact, nullFact]));
        var exactValue = FindExactValue(compact.Payload);

        Assert.Equal(JsonValueKind.Array, exactValue.ValueKind);
        Assert.Equal(
            "[0,null,false,\"\"]",
            exactValue.GetRawText());
        var fieldCodes = FieldCodes(compact.Payload);
        var unitCode = fieldCodes.Single(pair => pair.Value == "unit").Key;
        var exactValueCode = fieldCodes.Single(pair => pair.Value == "exactSourceValue").Key;
        var normalizedValueCode = fieldCodes.Single(pair => pair.Value == "normalizedValue").Key;
        var optionalNullRow = FindFactRow(compact, "fact-types");
        var explicitNullRow = FindFactRow(compact, "fact-null");
        Assert.Equal("", optionalNullRow.GetProperty(unitCode).GetString());
        Assert.False(optionalNullRow.TryGetProperty(normalizedValueCode, out _));
        Assert.Equal(JsonValueKind.Null, explicitNullRow.GetProperty(exactValueCode).ValueKind);
        Assert.Equal(JsonValueKind.Null, explicitNullRow.GetProperty(normalizedValueCode).ValueKind);
    }

    [Fact]
    public void Encode_PreservesCompletePassageTextAndSegmentReferences()
    {
        const string text = "Complete source passage text.\r\nSecond line stays intact: αβγ.";
        var passage = Passage() with { Text = text, SegmentIndex = 2, SegmentCount = 5 };

        var compact = CompactApplicationAnswerPackSerializer.Encode(CreatePack(passages: [passage]));

        Assert.Contains(text, StringValues(compact.Payload));
        Assert.Equal(2, FindIntegerProperty(compact.Payload, "segmentIndex"));
        Assert.Equal(5, FindIntegerProperty(compact.Payload, "segmentCount"));
        Assert.Contains("passage-1", compact.AliasToOriginalId.Values);
    }

    [Fact]
    public void RestoreReferences_RehydratesStructuredIdsWithoutChangingValuesOrText()
    {
        var pack = CreatePack();
        var compact = CompactApplicationAnswerPackSerializer.Encode(pack);
        var claimAlias = AliasFor(compact, "cl", "claim-1");
        var factAlias = AliasFor(compact, "fa", "fact-1");
        var candidateAlias = AliasFor(compact, "ap", "participation-1");
        var passageAlias = AliasFor(compact, "pa", "passage-1");
        var evidenceAlias = AliasFor(compact, "ev", "fact-evidence");
        var participationEvidenceAlias = AliasFor(compact, "ev", "participation-evidence");
        var passageEvidenceAlias = AliasFor(compact, "ev", "passage-evidence");
        var factCitationAlias = AliasFor(compact, "ci", "fact-citation");
        var participationCitationAlias = AliasFor(compact, "ci", "participation-citation");
        var passageCitationAlias = AliasFor(compact, "ci", "passage-citation");
        var sourceAlias = AliasFor(compact, "sr", "record-4");
        var candidate = new AnswerCandidate(
            "Summary containing claim-1 as ordinary text.",
            [
                new AnswerImpact(
                    claimAlias, "Explanation keeps fact-1 as text.",
                    [evidenceAlias], [sourceAlias, "unknown-source-reference"])
            ],
            ["Warning keeps passage-1 unchanged."])
        {
            Facts =
            [
                new AnswerFactAssertion(
                    factAlias, JsonDocument.Parse("{\"value\":0}").RootElement.Clone(),
                    [evidenceAlias], [factCitationAlias])
                {
                    DisplayMetadata = new AnswerFactDisplayMetadata(
                        "Fact label", "SAP", "field.name", "native-id", "", "USD", 0)
                }
            ],
            ApplicationContexts =
            [
                new AnswerApplicationContextAssertion(
                    candidateAlias, [participationEvidenceAlias], [participationCitationAlias])
            ],
            SourceEvidence =
            [
                new AnswerSourceEvidenceAssertion(
                    passageAlias, "Passage explanation remains exact.",
                    [passageEvidenceAlias], [passageCitationAlias])
            ]
        };

        var restored = CompactApplicationAnswerPackSerializer.RestoreReferences(candidate, compact);

        Assert.Equal("Summary containing claim-1 as ordinary text.", restored.Summary);
        Assert.Equal(["Warning keeps passage-1 unchanged."], restored.Warnings);
        Assert.Equal("claim-1", Assert.Single(restored.Impacts).ClaimId);
        Assert.Equal("Explanation keeps fact-1 as text.", Assert.Single(restored.Impacts).Explanation);
        Assert.Equal(["fact-evidence"], Assert.Single(restored.Impacts).EvidenceIds);
        Assert.Equal(["record-4", "unknown-source-reference"], Assert.Single(restored.Impacts).SourceIds);
        Assert.Equal("fact-1", Assert.Single(restored.Facts).FactId);
        Assert.Equal("{\"value\":0}", Assert.Single(restored.Facts).ExactValue.GetRawText());
        Assert.Equal("", Assert.Single(restored.Facts).DisplayMetadata!.Unit);
        Assert.Equal("participation-1", Assert.Single(restored.ApplicationContexts).CandidateId);
        Assert.Equal("passage-1", Assert.Single(restored.SourceEvidence).PassageId);
        Assert.Equal("Passage explanation remains exact.", Assert.Single(restored.SourceEvidence).Explanation);
        Assert.Equal(["passage-evidence"], Assert.Single(restored.SourceEvidence).EvidenceIds);

        var restoredIds = restored.Impacts.Select(impact => impact.ClaimId)
            .Concat(restored.Impacts.SelectMany(impact => impact.EvidenceIds))
            .Concat(restored.Impacts.SelectMany(impact => impact.SourceIds))
            .Concat(restored.Facts.Select(fact => fact.FactId))
            .Concat(restored.Facts.SelectMany(fact => fact.EvidenceIds))
            .Concat(restored.Facts.SelectMany(fact => fact.SourceIds))
            .Concat(restored.ApplicationContexts.Select(context => context.CandidateId))
            .Concat(restored.ApplicationContexts.SelectMany(context => context.EvidenceIds))
            .Concat(restored.ApplicationContexts.SelectMany(context => context.SourceIds))
            .Concat(restored.SourceEvidence.Select(evidence => evidence.PassageId))
            .Concat(restored.SourceEvidence.SelectMany(evidence => evidence.EvidenceIds))
            .Concat(restored.SourceEvidence.SelectMany(evidence => evidence.SourceIds))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
        var expectedIds = new[]
        {
            "claim-1", "fact-1", "fact-evidence", "record-4", "unknown-source-reference", "fact-citation",
            "participation-1", "participation-evidence", "participation-citation",
            "passage-1", "passage-evidence", "passage-citation"
        }.Order(StringComparer.Ordinal);
        Assert.Equal(expectedIds, restoredIds);
    }

    private static ApplicationAnswerPack CreatePack(
        IReadOnlyList<EngineeringFactEvidence>? facts = null,
        IReadOnlyList<SourceEvidencePassage>? passages = null)
    {
        var packFacts = facts ?? [Fact("fact-1", "{\"amount\":0}") with
        {
            EvidenceIds = ["fact-evidence"],
            CitationIds = ["fact-citation"]
        }];
        var packPassages = passages ?? [Passage()];
        var participation = new ApplicationParticipationEvidence(
            "1.0", "participation-1", "investigation-1", 1, "SAP", ["part-1"], "gather",
            SourceOperationStatus.Succeeded, EngineeringFactCompleteness.Complete,
            ["participation-evidence"], ["participation-citation"],
            EngineeringFactAuthority.SourceAuthoritative,
            new EngineeringFactProvenance(
                "SAP", "synthetic-provider", "native-id", "revision-1", "execution-1",
                "artifact-1", "checksum-1", DateTimeOffset.Parse("2026-11-18T10:00:00Z"),
                EngineeringFactAuthority.SourceAuthoritative),
            "decision-1");
        var passage = Passage();
        var sources = new[]
        {
            new EvidenceSourceReference(
                "fact-evidence", "synthetic", "SAP", "record-1", "A", "field/1", null,
                "source-provenance", "decision-1", "fact-citation", "source-authoritative", "provider"),
            new EvidenceSourceReference(
                "participation-evidence", "synthetic", "SAP", "record-2", "A", "field/2", null,
                "participation-provenance", "decision-1", "participation-citation"),
            new EvidenceSourceReference(
                "passage-evidence", "synthetic", "SAP", "record-3", "A", "field/3", null,
                "passage-provenance", "decision-1", "passage-citation"),
            new EvidenceSourceReference(
                "source-reference", "synthetic", "SAP", "record-4", "A", "field/4", null,
                "reference-provenance", "decision-1", "fact-citation")
        };
        var package = new ContextPackage(
            new RuntimeRequestContext("request-1", "trace-1", "parent-1", "conversation-1"),
            "investigation-1", "package-1", "context-v3", "compiler-v3", "decision-1",
            new ResolvedEntity("plm", "Part", "part-1", "Part 1"),
            new ImpactScope(new HashSet<string>(StringComparer.Ordinal), 3,
                new HashSet<string>(StringComparer.Ordinal), null),
            [new ImpactClaim("claim-1", "The claim statement", ["part-1"], ["relationship-1"],
                ["fact-evidence"], "rationale", 0.75)],
            sources,
            [])
        {
            EngineeringFacts = packFacts,
            ApplicationParticipation = [participation],
            SourceEvidencePassages = packPassages
        };

        return Assert.Single(new ApplicationAnswerPackBuilder().Build(package),
            item => item.ApplicationKey == "SAP");
    }

    private static EngineeringFactEvidence Fact(string id, string value)
    {
        using var exactValue = JsonDocument.Parse(value);
        return new EngineeringFactEvidence(
            "1.0", id, "investigation-1", 1, "SAP", "part-1", "Part", "field-id",
            "field.name", "Synthetic field", EngineeringFactRole.Metric,
            exactValue.RootElement.Clone(), EngineeringFactValueType.Structured,
            EngineeringFactValueType.Structured, null, null, "EA", null, 0, [],
            DateTimeOffset.Parse("2026-11-18T10:00:00Z"), null, null, null, null, null,
            EngineeringFactFreshness.Current, EngineeringFactCompleteness.Complete,
            EngineeringFactDerivationStatus.Raw, null, [], ["fact-evidence"], ["fact-citation"],
            false, EngineeringFactAuthority.SourceAuthoritative,
            new EngineeringFactProvenance(
                "SAP", "synthetic-provider", "native-id", "revision-1", "execution-1",
                "artifact-1", "checksum-1", DateTimeOffset.Parse("2026-11-18T10:00:00Z"),
                EngineeringFactAuthority.SourceAuthoritative),
            "decision-1");
    }

    private static SourceEvidencePassage Passage() =>
        new(
            "passage-1", "parent-record", "investigation-1", 1, "SAP", "record-3", ["part-1"],
            "revision-1", "field/3", "Complete source passage text.", ["passage-evidence"],
            "source-provenance", "decision-1", "current", "hybrid", 0.75, "schema-1", "model-1")
        {
            CitationIds = ["passage-citation"],
            SegmentIndex = 0,
            SegmentCount = 1
        };

    private static HashSet<string> StringValues(JsonElement element)
    {
        var values = new HashSet<string>(StringComparer.Ordinal);
        Visit(element);
        return values;

        void Visit(JsonElement current)
        {
            if (current.ValueKind == JsonValueKind.String)
            {
                values.Add(current.GetString()!);
                return;
            }

            if (current.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in current.EnumerateArray())
                    Visit(item);
                return;
            }

            if (current.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in current.EnumerateObject())
                    Visit(property.Value);
            }
        }
    }

    private static string AliasFor(CompactApplicationAnswerPack pack, string prefix, string original) =>
        Assert.Single(pack.AliasToOriginalId, pair =>
            pair.Key.StartsWith(prefix, StringComparison.Ordinal) && pair.Value == original).Key;

    private static bool ContainsCatalogReference(JsonElement element, int index)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("@", out var reference) &&
                reference.ValueKind == JsonValueKind.Number &&
                reference.GetInt32() == index)
                return true;

            return element.EnumerateObject()
                .Any(property => ContainsCatalogReference(property.Value, index));
        }

        return element.ValueKind == JsonValueKind.Array &&
               element.EnumerateArray().Any(item => ContainsCatalogReference(item, index));
    }

    private static string Base36(int value)
    {
        const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
        if (value == 0)
            return "0";
        var result = "";
        while (value > 0)
        {
            result = digits[value % digits.Length] + result;
            value /= digits.Length;
        }
        return result;
    }

    private static JsonElement FindExactValue(JsonElement element)
    {
        if (element.GetRawText() is "{\"amount\":0}" or "[0,null,false,\"\"]")
            return element;

        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                var match = TryFindExactValue(property.Value);
                if (match is { } found)
                    return found;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var match = TryFindExactValue(item);
                if (match is { } found)
                    return found;
            }
        }

        throw new InvalidOperationException("The encoded payload did not contain the expected exact value.");

        static JsonElement? TryFindExactValue(JsonElement element)
        {
            try
            {
                return FindExactValue(element);
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }
    }

    private static int FindIntegerProperty(JsonElement element, string propertyName)
    {
        var codes = FieldCodes(element);
        var result = Find(element);
        return result ?? throw new InvalidOperationException(
            $"The encoded payload did not contain integer property '{propertyName}'.");

        int? Find(JsonElement current)
        {
            if (current.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in current.EnumerateObject())
                {
                    if (codes.TryGetValue(property.Name, out var name) &&
                        name == propertyName && property.Value.ValueKind == JsonValueKind.Number)
                        return property.Value.GetInt32();
                    var match = Find(property.Value);
                    if (match is not null)
                        return match;
                }
            }
            else if (current.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in current.EnumerateArray())
                {
                    var match = Find(item);
                    if (match is not null)
                        return match;
                }
            }
            return null;
        }
    }

    private static IReadOnlyDictionary<string, string> FieldCodes(JsonElement element) =>
        element.GetProperty("k").EnumerateArray()
            .Select((item, index) => (name: item.GetString()!, code: "$" + Base36(index)))
            .ToDictionary(item => item.code, item => item.name, StringComparer.Ordinal);

    private static JsonElement FindFactRow(CompactApplicationAnswerPack pack, string factId)
    {
        var alias = AliasFor(pack, "fa", factId);
        return Assert.Single(pack.Payload.GetProperty("fa").EnumerateArray(), row =>
            row.GetProperty("i").EnumerateArray().Any(item => item.GetString() == alias));
    }
}
