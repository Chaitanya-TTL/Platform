using System.Text.Json;
using Lattice.AI.Runtime.ContextCompilation;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;

namespace Lattice.AI.Runtime.Tests.ContextCompilation;

public sealed class ApplicationAnswerPackBuilderTests
{
    [Fact]
    public void Build_AssignsEveryLedgerCandidateToAtLeastOnePack()
    {
        var ledger = Ledger(
            claims: [Claim("claim-1", ["evidence-sap"])],
            facts: [Fact("fact-1", "SAP", ["fact-evidence-1"], ["fact-citation-1"], "\"10\"")],
            participation: [Participation("participation-1", "Windchill")],
            passages: [Passage("passage-1", "Configit")],
            sources: [Source("evidence-sap", "SAP"), Source("fact-evidence-1", "SAP")]);

        var packs = new ApplicationAnswerPackBuilder().Build(ledger);
        var candidateIds = packs.SelectMany(pack => pack.CandidateIds).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        var ledgerCandidateIds = LedgerCandidateIds(ledger).Order(StringComparer.Ordinal);

        Assert.Equal(ledgerCandidateIds, candidateIds);
    }

    [Fact]
    public void Build_PlacesMultiApplicationClaimsInSharedPackWithAllSources()
    {
        var ledger = Ledger(
            claims: [Claim("cross-claim", ["evidence-sap", "evidence-configit"])],
            facts: [
                Fact("sap-fact", "SAP", ["evidence-sap"], ["sap-citation"], "\"10\""),
                Fact("configit-fact", "Configit", ["evidence-configit"], ["configit-citation"], "\"20\"")
            ],
            sources: [Source("evidence-sap", "SAP"), Source("evidence-configit", "Configit")]);

        var shared = Assert.Single(new ApplicationAnswerPackBuilder().Build(ledger),
            pack => pack.ApplicationKey == "cross-application");

        Assert.Contains("claim:cross-claim", shared.CandidateIds);
        Assert.Contains(shared.Package.EngineeringFacts, fact => fact.FactId == "sap-fact");
        Assert.Contains(shared.Package.EngineeringFacts, fact => fact.FactId == "configit-fact");
        Assert.Contains(shared.Package.Sources, source => source.EvidenceId == "evidence-sap");
        Assert.Contains(shared.Package.Sources, source => source.EvidenceId == "evidence-configit");
    }

    [Fact]
    public void Build_RoutesClaimWithoutResolvableSourceApplicationToSharedPack()
    {
        var ledger = Ledger(
            claims: [Claim("unresolved-claim", ["unknown-evidence-id"])]);

        var shared = Assert.Single(new ApplicationAnswerPackBuilder().Build(ledger),
            pack => pack.ApplicationKey == "cross-application");

        Assert.Contains("claim:unresolved-claim", shared.CandidateIds);
        Assert.Contains(shared.Package.Claims, claim => claim.ClaimId == "unresolved-claim");
    }

    [Fact]
    public void Build_PreservesFactAndParticipationEvidenceSourceAndCitationReferences()
    {
        var fact = Fact("fact-1", "SAP", ["fact-evidence"], ["fact-citation"], "\"10\"");
        var participation = Participation("participation-1", "Windchill") with
        {
            EvidenceIds = ["participation-evidence"],
            CitationIds = ["participation-citation"]
        };
        var ledger = Ledger(
            facts: [fact],
            participation: [participation],
            sources: [
                Source("fact-evidence", "SAP") with
                {
                    RecordId = "sap-stock-record",
                    ProvenanceId = "sap-stock-provenance",
                    CitationId = "fact-citation"
                },
                Source("participation-evidence", "Windchill") with
                {
                    RecordId = "windchill-participation-record",
                    ProvenanceId = "windchill-participation-provenance",
                    CitationId = "participation-citation"
                }
            ]);

        var packs = new ApplicationAnswerPackBuilder().Build(ledger);
        var factPack = Assert.Single(packs, pack => pack.ApplicationKey == "SAP");
        var participationPack = Assert.Single(packs, pack => pack.ApplicationKey == "Windchill");

        Assert.Contains("fact:fact-1", factPack.CandidateIds);
        Assert.Contains(factPack.Package.EngineeringFacts, item =>
            item.FactId == "fact-1" &&
            item.EvidenceIds.Contains("fact-evidence") &&
            item.CitationIds.Contains("fact-citation"));
        Assert.Contains(factPack.Package.Sources, source =>
            source.EvidenceId == "fact-evidence" &&
            source.CitationId == "fact-citation" &&
            source.RecordId == "sap-stock-record" &&
            source.ProvenanceId == "sap-stock-provenance");

        Assert.Contains("application:participation-1", participationPack.CandidateIds);
        Assert.Contains(participationPack.Package.ApplicationParticipation, item =>
            item.CandidateId == "participation-1" &&
            item.EvidenceIds.Contains("participation-evidence") &&
            item.CitationIds.Contains("participation-citation"));
        Assert.Contains(participationPack.Package.Sources, source =>
            source.EvidenceId == "participation-evidence" &&
            source.CitationId == "participation-citation" &&
            source.RecordId == "windchill-participation-record" &&
            source.ProvenanceId == "windchill-participation-provenance");
    }

    [Fact]
    public void Build_PreservesConflictingFactsAsSeparateCandidates()
    {
        var ledger = Ledger(
            facts: [
                Fact("fact-a", "SAP", ["sap-a"], ["citation-a"], "\"10\""),
                Fact("fact-b", "SAP", ["sap-b"], ["citation-b"], "\"11\"")
            ],
            sources: [Source("sap-a", "SAP"), Source("sap-b", "SAP")]);

        var packs = new ApplicationAnswerPackBuilder().Build(ledger);
        var sap = Assert.Single(packs, pack => pack.ApplicationKey == "SAP");

        Assert.Contains("fact:fact-a", sap.CandidateIds);
        Assert.Contains("fact:fact-b", sap.CandidateIds);
        Assert.Equal(2, sap.Package.EngineeringFacts.Count);
    }

    [Fact]
    public void Build_PreservesPassageEvidenceAndCitationIds()
    {
        var ledger = Ledger(
            passages: [Passage("passage-1", "Windchill") with
            {
                EvidenceIds = ["passage-evidence"],
                CitationIds = ["passage-citation"]
            }],
            sources: [Source("passage-evidence", "Windchill") with { CitationId = "passage-citation" }]);

        var pack = Assert.Single(new ApplicationAnswerPackBuilder().Build(ledger));

        var passage = Assert.Single(pack.Package.SourceEvidencePassages);
        Assert.Equal(["passage-evidence"], passage.EvidenceIds);
        Assert.Equal(["passage-citation"], passage.CitationIds);
        Assert.Contains(pack.Package.Sources, source =>
            source.EvidenceId == "passage-evidence" &&
            source.CitationId == "passage-citation");
    }

    [Fact]
    public void Partition_SplitsAnOversizedPackWithoutDroppingCandidates()
    {
        var ledger = Ledger(
            facts: Enumerable.Range(1, 5)
                .Select(index => Fact($"fact-{index}", "SAP", [$"evidence-{index}"], [$"citation-{index}"], "\"10\""))
                .ToArray(),
            sources: Enumerable.Range(1, 5)
                .Select(index => Source($"evidence-{index}", "SAP"))
                .ToArray());

        var pack = Assert.Single(new ApplicationAnswerPackBuilder().Build(ledger));
        var partitions = new ApplicationAnswerPackBuilder().Partition(
            pack,
            candidatePack => candidatePack.CandidateIds.Count,
            2);

        Assert.True(partitions.Count > 1);
        Assert.All(partitions, partition => Assert.True(partition.CandidateIds.Count <= 2));
        Assert.Equal(
            pack.CandidateIds.Order(StringComparer.Ordinal),
            partitions.SelectMany(partition => partition.CandidateIds).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    private static IEnumerable<string> LedgerCandidateIds(ContextPackage ledger) =>
        ledger.Claims.Select(claim => $"claim:{claim.ClaimId}")
            .Concat(ledger.EngineeringFacts.Select(fact => $"fact:{fact.FactId}"))
            .Concat(ledger.ApplicationParticipation.Select(participation => $"application:{participation.CandidateId}"))
            .Concat(ledger.SourceEvidencePassages.Select(passage => $"passage:{passage.PassageId}"));

    private static ContextPackage Ledger(
        IReadOnlyList<ImpactClaim>? claims = null,
        IReadOnlyList<EngineeringFactEvidence>? facts = null,
        IReadOnlyList<ApplicationParticipationEvidence>? participation = null,
        IReadOnlyList<SourceEvidencePassage>? passages = null,
        IReadOnlyList<EvidenceSourceReference>? sources = null) =>
        new(
            new RuntimeRequestContext("request-1", "trace-1", "parent-1", "conversation-1"),
            "investigation-1",
            "package-1",
            "context-v3",
            "compiler-v3",
            "decision-1",
            new ResolvedEntity("plm", "Part", "part-1", "Part 1"),
            new ImpactScope(new HashSet<string>(StringComparer.Ordinal), 3, new HashSet<string>(StringComparer.Ordinal), null),
            claims ?? [],
            sources ?? [],
            [])
        {
            EngineeringFacts = facts ?? [],
            ApplicationParticipation = participation ?? [],
            SourceEvidencePassages = passages ?? []
        };

    private static ImpactClaim Claim(string id, IReadOnlyList<string> evidenceIds) =>
        new(id, $"Statement {id}", ["part-1"], ["relationship-1"], evidenceIds, null);

    private static EngineeringFactEvidence Fact(
        string factId,
        string application,
        IReadOnlyList<string> evidenceIds,
        IReadOnlyList<string> citationIds,
        string value) =>
        new(
            "1.0", factId, "investigation-1", 1, application, "part-1", "Part",
            $"field.{factId}", "field", $"Field {factId}", EngineeringFactRole.Metric,
            JsonDocument.Parse(value).RootElement.Clone(), EngineeringFactValueType.Quantity,
            EngineeringFactValueType.Quantity, null, null, "EA", null, 1, [],
            DateTimeOffset.Parse("2026-11-18T10:00:00Z"), null, null, null, null, null,
            EngineeringFactFreshness.Current, EngineeringFactCompleteness.Complete,
            EngineeringFactDerivationStatus.Raw, null, [], evidenceIds, citationIds, true,
            EngineeringFactAuthority.SourceAuthoritative,
            new EngineeringFactProvenance(application, $"{application}-synthetic", factId, "A",
                "execution-1", factId, null, DateTimeOffset.Parse("2026-11-18T10:00:00Z"),
                EngineeringFactAuthority.SourceAuthoritative),
            "decision-1");

    private static ApplicationParticipationEvidence Participation(string candidateId, string application) =>
        new(
            "1.0", candidateId, "investigation-1", 1, application, ["part-1"], "gather",
            SourceOperationStatus.Succeeded, EngineeringFactCompleteness.Complete,
            [$"{candidateId}-evidence"], [$"{candidateId}-citation"],
            EngineeringFactAuthority.SourceAuthoritative,
            new EngineeringFactProvenance(application, $"{application}-synthetic", candidateId, "A",
                "execution-1", candidateId, null, DateTimeOffset.Parse("2026-11-18T10:00:00Z"),
                EngineeringFactAuthority.SourceAuthoritative),
            "decision-1");

    private static SourceEvidencePassage Passage(string passageId, string application) =>
        new(
            passageId, $"record-{passageId}", "investigation-1", 1, application,
            $"native-{passageId}", ["part-1"], "A", $"location/{passageId}",
            $"Text {passageId}", [$"{passageId}-evidence"], $"provenance-{passageId}",
            "decision-1", "current", "hybrid", 0.75, null, null)
        {
            CitationIds = [$"{passageId}-citation"]
        };

    private static EvidenceSourceReference Source(string evidenceId, string sourceSystem) =>
        new(
            evidenceId, "synthetic", sourceSystem, $"record-{evidenceId}", "A",
            $"location/{evidenceId}", null, $"provenance-{evidenceId}", "decision-1",
            CitationId: $"{evidenceId}-citation",
            Authority: "source-authoritative",
            Provider: sourceSystem.ToLowerInvariant());
}
