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

    [Fact]
    public void BuildBounded_RecordsOmissionsAndNeverSplitsIntoMultipleCalls()
    {
        var ledger = Ledger(
            claims: [Claim("cross-claim", ["evidence-sap", "evidence-configit"])],
            facts:
            [
                Fact("fact-oversized", "SAP", ["oversized-evidence"], ["oversized-citation"], "\"10\""),
                Fact("fact-sap", "SAP", ["evidence-sap"], ["citation-sap"], "\"11\""),
                Fact("fact-configit", "Configit", ["evidence-configit"], ["citation-configit"], "\"20\""),
                Fact("fact-configit-oversized", "Configit", ["configit-oversized-evidence"], ["configit-oversized-citation"], "\"21\""),
                Fact("fact-codebeamer-oversized", "Codebeamer", ["codebeamer-oversized-evidence"], ["codebeamer-oversized-citation"], "\"30\"")
            ],
            sources:
            [
                Source("oversized-evidence", "SAP"),
                Source("evidence-sap", "SAP"),
                Source("evidence-configit", "Configit"),
                Source("configit-oversized-evidence", "Configit"),
                Source("codebeamer-oversized-evidence", "Codebeamer")
            ]);
        var builder = new ApplicationAnswerPackBuilder();
        int Estimate(ApplicationAnswerPack pack) =>
            pack.CandidateIds.Any(candidateId =>
                candidateId is "fact:fact-oversized" or "fact:fact-configit-oversized" or "fact:fact-codebeamer-oversized")
                ? 3
                : pack.CandidateIds.Count;

        var first = builder.BuildBounded(ledger, Estimate, maxInputTokens: 2);
        var second = builder.BuildBounded(ledger, Estimate, maxInputTokens: 2);

        Assert.Equal(
            first.Applications.Select(item =>
                $"{item.Pack.ApplicationKey}|{string.Join(",", item.Pack.CandidateIds)}|{item.OmittedCandidateCount}"),
            second.Applications.Select(item =>
                $"{item.Pack.ApplicationKey}|{string.Join(",", item.Pack.CandidateIds)}|{item.OmittedCandidateCount}"));
        Assert.Equal(3, first.Applications.Count);
        Assert.All(first.Applications, item => Assert.True(Estimate(item.Pack) <= 2));
        Assert.All(
            first.Applications.GroupBy(item => item.Pack.ApplicationKey, StringComparer.Ordinal),
            group => Assert.Single(group));

        var sap = Assert.Single(first.Applications, item => item.Pack.ApplicationKey == "SAP");
        Assert.Equal(1, sap.OmittedCandidateCount);
        Assert.DoesNotContain("fact:fact-oversized", sap.Pack.CandidateIds);
        Assert.Contains("fact:fact-sap", sap.Pack.CandidateIds);
        var configit = Assert.Single(first.Applications, item => item.Pack.ApplicationKey == "Configit");
        Assert.Equal(1, configit.OmittedCandidateCount);
        Assert.Contains("fact:fact-configit", configit.Pack.CandidateIds);
        Assert.DoesNotContain("fact:fact-configit-oversized", configit.Pack.CandidateIds);
        var codebeamer = Assert.Single(first.Applications, item => item.Pack.ApplicationKey == "Codebeamer");
        Assert.Equal(1, codebeamer.OmittedCandidateCount);
        Assert.Empty(codebeamer.Pack.CandidateIds);
        Assert.DoesNotContain(
            first.Applications,
            item => item.Pack.ApplicationKey == ApplicationAnswerPackBuilder.CrossApplicationKey);
        Assert.True(first.CrossApplicationCandidateCount > 0);
    }

    [Fact]
    public void BuildBounded_PrioritizesSubjectAndSelectedRelationshipTargetsBeforeParticipation()
    {
        var subjectFact = Fact("subject-state", "Windchill", ["subject-evidence"], ["subject-citation"], "\"Released\"") with
        {
            FieldId = "windchill.part.state",
            DisplayLabel = "Part state"
        };
        var selectedMaterialFact = Fact("material-id", "SAP", ["material-evidence"], ["material-citation"], "\"MAT-42\"") with
        {
            SourceEntityId = "material-1",
            FieldId = "sap.material.id",
            DisplayLabel = "Material identity"
        };
        var ledger = Ledger(
            facts: [subjectFact, selectedMaterialFact],
            participation: [
                Participation("windchill-process", "Windchill"),
                Participation("sap-process", "SAP")
            ],
            sources: [
                Source("subject-evidence", "Windchill"),
                Source("material-evidence", "SAP")
            ]) with
        {
            RelationshipResults = [SelectedMaterialEnvelope("material-1")]
        };

        var manifest = new ApplicationAnswerPackBuilder().BuildBounded(
            ledger,
            pack => pack.CandidateIds.Count,
            maxInputTokens: 1);

        Assert.Contains(
            "fact:subject-state",
            Assert.Single(manifest.Applications, item => item.Pack.ApplicationKey == "Windchill").Pack.CandidateIds);
        Assert.Contains(
            "fact:material-id",
            Assert.Single(manifest.Applications, item => item.Pack.ApplicationKey == "SAP").Pack.CandidateIds);
    }

    [Fact]
    public void BuildBounded_PrioritizesSapStockAndMaterialFactsOverAccountingAndProcessCandidates()
    {
        var ledger = Ledger(
            facts: [
                Fact("sap-accounting-unit", "SAP", ["accounting-evidence"], ["accounting-citation"], "\"EA\"") with
                {
                    SourceEntityId = "material-1",
                    FieldId = "sap.stock.accounting-unit",
                    DisplayLabel = "Accounting unit"
                },
                Fact("sap-blocked-stock", "SAP", ["blocked-evidence"], ["blocked-citation"], "0") with
                {
                    SourceEntityId = "material-1",
                    FieldId = "sap.stock.blocked",
                    DisplayLabel = "Blocked stock"
                },
                Fact("sap-material-id", "SAP", ["material-evidence"], ["material-citation"], "\"MAT-42\"") with
                {
                    SourceEntityId = "material-1",
                    FieldId = "sap.material.id",
                    DisplayLabel = "Material identity"
                }
            ],
            participation: [Participation("sap-process", "SAP")],
            sources: [
                Source("accounting-evidence", "SAP"),
                Source("blocked-evidence", "SAP"),
                Source("material-evidence", "SAP")
            ]);

        var manifest = new ApplicationAnswerPackBuilder().BuildBounded(
            ledger,
            pack => pack.CandidateIds.Count,
            maxInputTokens: 2);

        var sap = Assert.Single(manifest.Applications).Pack;
        Assert.Contains("fact:sap-blocked-stock", sap.CandidateIds);
        Assert.Contains("fact:sap-material-id", sap.CandidateIds);
        Assert.DoesNotContain("fact:sap-accounting-unit", sap.CandidateIds);
        Assert.DoesNotContain("application:sap-process", sap.CandidateIds);
    }

    [Fact]
    public void BuildBounded_PrioritizesWindchillPartAndChangeFactsOverDuplicateParticipationRecords()
    {
        var firstParticipation = Participation("windchill-participation-a", "Windchill");
        var secondParticipation = firstParticipation with
        {
            CandidateId = "windchill-participation-b",
            EvidenceIds = ["participation-evidence-b"],
            CitationIds = ["participation-citation-b"]
        };
        var ledger = Ledger(
            facts: [
                Fact("windchill-state", "Windchill", ["state-evidence"], ["state-citation"], "\"Released\"") with
                {
                    FieldId = "windchill.part.state",
                    DisplayLabel = "Part state"
                },
                Fact("windchill-change", "Windchill", ["change-evidence"], ["change-citation"], "\"A.2\"") with
                {
                    FieldId = "windchill.part.revision",
                    DisplayLabel = "Part revision"
                }
            ],
            participation: [firstParticipation, secondParticipation],
            sources: [
                Source("state-evidence", "Windchill"),
                Source("change-evidence", "Windchill"),
                Source("participation-evidence-a", "Windchill"),
                Source("participation-evidence-b", "Windchill")
            ]);

        var manifest = new ApplicationAnswerPackBuilder().BuildBounded(
            ledger,
            pack => pack.CandidateIds.Count,
            maxInputTokens: 2);

        var windchill = Assert.Single(manifest.Applications).Pack;
        Assert.Contains("fact:windchill-state", windchill.CandidateIds);
        Assert.Contains("fact:windchill-change", windchill.CandidateIds);
        Assert.DoesNotContain(windchill.CandidateIds, id => id.StartsWith("application:", StringComparison.Ordinal));
    }

    [Fact]
    public void BuildBounded_PrioritizesConfigitConfigurationFactsBeforeParticipation()
    {
        var ledger = Ledger(
            facts: [
                Fact("configit-participation-metadata", "Configit", ["metadata-evidence"], ["metadata-citation"], "\"gather\"") with
                {
                    FieldId = "configit.application.participation",
                    DisplayLabel = "Application participation"
                },
                Fact("configit-feature", "Configit", ["feature-evidence"], ["feature-citation"], "\"sport\"") with
                {
                    FieldId = "configit.configuration.feature",
                    DisplayLabel = "Configuration feature"
                }
            ],
            participation: [Participation("configit-process", "Configit")],
            sources: [
                Source("metadata-evidence", "Configit"),
                Source("feature-evidence", "Configit")
            ]);

        var manifest = new ApplicationAnswerPackBuilder().BuildBounded(
            ledger,
            pack => pack.CandidateIds.Count,
            maxInputTokens: 1);

        var configit = Assert.Single(manifest.Applications).Pack;
        Assert.Contains("fact:configit-feature", configit.CandidateIds);
        Assert.DoesNotContain("fact:configit-participation-metadata", configit.CandidateIds);
        Assert.DoesNotContain("application:configit-process", configit.CandidateIds);
    }

    [Fact]
    public void BuildBounded_PrioritizesCodebeamerRequirementFactsBeforeStructureProcesses()
    {
        var ledger = Ledger(
            facts: [
                Fact("codebeamer-structure-process", "Codebeamer", ["process-evidence"], ["process-citation"], "\"resolve\"") with
                {
                    SourceEntityId = "structure-record",
                    FieldId = "codebeamer.runtime.structure-resolution",
                    DisplayLabel = "Resolve structure"
                },
                Fact("codebeamer-requirement", "Codebeamer", ["requirement-evidence"], ["requirement-citation"], "\"REQ-42\"") with
                {
                    SourceEntityId = "requirement-1",
                    FieldId = "codebeamer.requirement.id",
                    DisplayLabel = "Requirement identifier"
                },
                Fact("codebeamer-work-item", "Codebeamer", ["work-item-evidence"], ["work-item-citation"], "\"Open\"") with
                {
                    SourceEntityId = "work-item-1",
                    FieldId = "codebeamer.work-item.status",
                    DisplayLabel = "Work item status"
                }
            ],
            participation: [Participation("codebeamer-process", "Codebeamer")],
            sources: [
                Source("process-evidence", "Codebeamer"),
                Source("requirement-evidence", "Codebeamer"),
                Source("work-item-evidence", "Codebeamer")
            ]);

        var manifest = new ApplicationAnswerPackBuilder().BuildBounded(
            ledger,
            pack => pack.CandidateIds.Count,
            maxInputTokens: 2);

        var codebeamer = Assert.Single(manifest.Applications).Pack;
        Assert.Contains("fact:codebeamer-requirement", codebeamer.CandidateIds);
        Assert.Contains("fact:codebeamer-work-item", codebeamer.CandidateIds);
        Assert.DoesNotContain("fact:codebeamer-structure-process", codebeamer.CandidateIds);
        Assert.DoesNotContain("application:codebeamer-process", codebeamer.CandidateIds);
    }

    [Fact]
    public void Build_DeduplicatesEquivalentFactsAndMergesTheirEvidenceReferences()
    {
        var ledger = Ledger(
            facts: [
                Fact("fact-a", "SAP", ["evidence-a"], ["citation-a"], "\"10\"") with
                {
                    FieldId = "sap.stock.blocked",
                    DisplayLabel = "Blocked stock"
                },
                Fact("fact-b", "SAP", ["evidence-b"], ["citation-b"], "\"10\"") with
                {
                    FieldId = "sap.stock.blocked",
                    DisplayLabel = "Blocked stock"
                }
            ],
            sources: [
                Source("evidence-a", "SAP"),
                Source("evidence-b", "SAP")
            ]);

        var sap = Assert.Single(new ApplicationAnswerPackBuilder().Build(ledger),
            pack => pack.ApplicationKey == "SAP");

        Assert.Equal(["fact:fact-a"], sap.CandidateIds);
        var fact = Assert.Single(sap.Package.EngineeringFacts);
        Assert.Equal(["evidence-a", "evidence-b"], fact.EvidenceIds.Order(StringComparer.Ordinal));
        Assert.Equal(["citation-a", "citation-b"], fact.CitationIds.Order(StringComparer.Ordinal));
        Assert.Equal(2, sap.Package.Sources.Count);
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

    private static RelationshipResultEnvelope SelectedMaterialEnvelope(string materialId)
    {
        var target = new RelationshipEntityReference("SAP", "Material", materialId);
        return new RelationshipResultEnvelope(
            new RelationshipEntityReference("Windchill", "Part", "part-1"),
            new RelationshipResultMetadata(
                "REPRESENTS_SAME_PRODUCT",
                "source-to-target",
                "WC_SAP_PART_MATERIAL",
                "windchill-sap-v2",
                "approved-project-assumption",
                []),
            [target],
            new RelationshipRecordResolution(
                "exact-identity-field",
                [materialId],
                [],
                1.0,
                [],
                "not-ambiguous",
                "windchill-sap-v2"),
            new RelationshipTraversal(
                "selected-material",
                [],
                [],
                "investigation-1",
                1,
                "decision-1"),
            [],
            new RelationshipResultCompleteness("complete", 1, 1, 0, 0, false, null),
            1.0);
    }
}
