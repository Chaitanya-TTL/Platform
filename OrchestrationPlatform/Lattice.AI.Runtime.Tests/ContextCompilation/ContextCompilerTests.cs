using System.Text.Json;
using Lattice.AI.Runtime.ContextCompilation;
using Lattice.AI.Runtime.Contracts.Authorization;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;

namespace Lattice.AI.Runtime.Tests.ContextCompilation;

public sealed class ContextCompilerTests
{
    [Fact]
    public void Compile_PreservesEveryAuthorizedClaimAcrossTheModelContextBudget()
    {
        var relationships = Enumerable.Range(1, 30)
            .Select(index => new RelationshipEvidence(
                $"relationship-{index}",
                "part-1",
                $"part-{index + 1}",
                "depends-on",
                $"PLM Brain relationship explanation {index}.",
                [$"evidence-{index}"]))
            .ToArray();
        var evidence = Evidence() with
        {
            Relationships = relationships,
            Paths = [],
            Chains = [],
            Sources = Enumerable.Range(1, 30)
                .Select(index => Source($"evidence-{index}"))
                .ToArray()
        };

        var result = new ContextCompiler().Compile(Input(
            evidence,
            new ContextBudget(800, "gpt-4o")));
        var package = Assert.IsType<ContextPackage>(result.Package);
        var plan = Assert.IsType<ApprovedContextPlan>(result.ApprovedPlan);

        Assert.Equal(30, package.Claims.Count);
        Assert.Empty(package.Omissions);
        Assert.Empty(plan.OversizedCandidateIds);
        Assert.True(plan.Stages.Count > 1);
        Assert.False(result.NarrowWorkloadSatisfied);
        Assert.Equal(
            package.Claims.Select(claim => $"claim:{claim.ClaimId}").Order(StringComparer.Ordinal),
            plan.Stages.SelectMany(stage => stage.CandidateIds).Order(StringComparer.Ordinal));
        Assert.All(plan.Stages, stage =>
        {
            Assert.True(stage.EstimatedContextTokens <= 800);
            Assert.Equal(
                Lattice.AI.Runtime.Generation.ModelInputTokenBudget.EstimateTextTokens(
                    JsonSerializer.Serialize(stage.Package),
                    "gpt-4o"),
                stage.EstimatedContextTokens);
            Assert.All(stage.Package.Claims, claim =>
                Assert.All(claim.EvidenceIds, evidenceId =>
                    Assert.Contains(stage.Package.Sources, source => source.EvidenceId == evidenceId)));
        });
    }

    [Fact]
    public void Compile_UsesRequestedFactInsteadOfInvestigationWideClaimsWhenFactIsAvailable()
    {
        var relationships = Enumerable.Range(1, 30)
            .Select(index => new RelationshipEvidence(
                $"relationship-{index}",
                "part-1",
                $"part-{index + 1}",
                "depends-on",
                $"PLM Brain relationship explanation {index}.",
                [$"evidence-{index}"]))
            .ToArray();
        var evidence = Evidence() with
        {
            Relationships = relationships,
            Paths = [],
            Chains = [],
            Sources = Enumerable.Range(1, 30)
                .Select(index => Source($"evidence-{index}"))
                .ToArray()
        };
        var input = Input(
            evidence,
            new ContextBudget(800, "gpt-4o"),
            factEvidence: FactEvidence([
                Fact() with
                {
                    FieldId = "windchill.part.weight",
                    SourceFieldName = "Weight"
                }
            ])) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["windchill.part.weight"],
                ["Windchill"],
                [],
                [],
                false)
        };

        var result = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(result.Package);
        var plan = Assert.IsType<ApprovedContextPlan>(result.ApprovedPlan);

        Assert.Equal(CompilationDisposition.Ready, result.Disposition);
        Assert.Empty(package.Claims);
        Assert.Single(package.EngineeringFacts);
        Assert.Single(plan.Stages);
        Assert.True(result.NarrowWorkloadSatisfied);
    }

    [Fact]
    public void Compile_IncludesBoundRelationshipProofForNarrowSapFacts()
    {
        var fact = SapStockFact("sap-stock") with
        {
            EvidenceIds = ["sap-stock-evidence"],
            CitationIds = ["sap-stock-citation"]
        };
        var mapping = RelationshipMapping(
            "part-1",
            "MAT-1",
            ["sap-stock-evidence"],
            ["sap-stock-citation"]);
        var relationshipResolution = new WindchillSapRelationshipResolutionEvidence(
            "resolved",
            ["MAT-1"],
            [],
            "windchill-sap-v2",
            "windchill-sap-relationship-resolver-v1");
        var factEvidence = FactEvidence([fact]) with
        {
            AuthoritativeEntityIds = ["MAT-1"],
            RelationshipMappings = [mapping],
            RelationshipResolution = relationshipResolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: factEvidence) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["sap.stock.unrestricted"],
                ["Windchill", "SAP"],
                [],
                [],
                false),
            RelationshipMappings = [mapping],
            RelationshipResolution = relationshipResolution
        };

        var result = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(result.Package);
        var relationshipContext = Assert.IsType<WindchillSapRelationshipContextBlock>(
            package.RelationshipContext);
        var stockRule = Assert.Single(relationshipContext.Rules, rule =>
            rule.Rule.RuleId == "WC_SAP_PART_TO_STOCK");

        Assert.True(result.NarrowWorkloadSatisfied);
        Assert.Single(package.EngineeringFacts);
        Assert.Equal("resolved", stockRule.ResolutionStatus);
        Assert.Equal("MAT-1", Assert.Single(stockRule.Mappings).TargetEntityId);
        Assert.Equal("resolved", package.RelationshipResolution?.ResolutionState);
    }

    [Fact]
    public void Compile_ExplainsUnresolvedRelationshipWithoutIncludingUnlinkedSapFacts()
    {
        var fact = SapStockFact("unlinked-sap-stock");
        var factEvidence = FactEvidence([fact]) with
        {
            AuthoritativeEntityIds = ["MAT-1"],
            RelationshipResolution = new WindchillSapRelationshipResolutionEvidence(
                "ambiguous",
                ["MAT-1", "MAT-2"],
                [],
                "windchill-sap-v2",
                "windchill-sap-relationship-resolver-v1")
        };
        var input = Input(
            Evidence(),
            factEvidence: factEvidence) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["sap.stock.unrestricted"],
                ["Windchill", "SAP"],
                [],
                [],
                false),
            RelationshipResolution = factEvidence.RelationshipResolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);
        var stockRule = Assert.Single(
            Assert.IsType<WindchillSapRelationshipContextBlock>(package.RelationshipContext).Rules,
            rule => rule.Rule.RuleId == "WC_SAP_PART_TO_STOCK");

        Assert.Empty(package.EngineeringFacts);
        Assert.Equal("ambiguous", stockRule.ResolutionStatus);
        Assert.Equal(["MAT-1", "MAT-2"], stockRule.CandidateEntityIds);
        Assert.Empty(stockRule.Mappings);
    }

    [Fact]
    public void Compile_RejectsRelationshipMappingWithMismatchedRequestBinding()
    {
        var fact = SapStockFact("unbound-sap-stock");
        var mapping = RelationshipMapping(
            "part-1",
            "MAT-1",
            fact.EvidenceIds,
            fact.CitationIds) with
        {
            RequestId = "other-request"
        };
        var resolution = new WindchillSapRelationshipResolutionEvidence(
            "resolved",
            ["MAT-1"],
            [],
            "windchill-sap-v2",
            "windchill-sap-relationship-resolver-v1");
        var factEvidence = FactEvidence([fact]) with
        {
            AuthoritativeEntityIds = ["MAT-1"],
            RelationshipMappings = [mapping],
            RelationshipResolution = resolution
        };
        var input = Input(
            Evidence(),
            factEvidence: factEvidence) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["sap.stock.unrestricted"],
                ["Windchill", "SAP"],
                [],
                [],
                false),
            RelationshipMappings = [mapping],
            RelationshipResolution = resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);
        var stockRule = Assert.Single(
            Assert.IsType<WindchillSapRelationshipContextBlock>(package.RelationshipContext).Rules,
            rule => rule.Rule.RuleId == "WC_SAP_PART_TO_STOCK");

        Assert.Empty(package.EngineeringFacts);
        Assert.Empty(stockRule.Mappings);
        Assert.Equal("unresolved", stockRule.ResolutionStatus);
    }

    [Fact]
    public void Compile_PreservesAssumedCodebeamerCandidatesWithoutUriMappings()
    {
        var fixture = CodebeamerEvidence("assumed");
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: fixture.Result) with
        {
            WorkloadPlan = CodebeamerWorkload(),
            WindchillCodebeamerRelationshipMappings = [],
            WindchillCodebeamerRelationshipResolution = fixture.Resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);
        var relationshipContext = Assert.IsType<WindchillCodebeamerRelationshipContextBlock>(
            package.WindchillCodebeamerRelationshipContext);

        Assert.Equal(["codebeamer-title"], relationshipContext.Facts.Select(fact => fact.FactId));
        Assert.Empty(relationshipContext.Mappings);
        Assert.Equal(["REQ-123"], relationshipContext.Resolution.TargetEntityIds);
        Assert.Equal("assumed", relationshipContext.Resolution.ResolutionState);
        Assert.DoesNotContain(package.Sources, source => source.SourceType == "relationship-mapping");
        Assert.Null(package.RelationshipContext);
        Assert.Empty(package.RelationshipMappings);
    }

    [Fact]
    public void ContextCompiler_IncludesAllRequestedWindchillPairContextsForAllApplicationWorkload()
    {
        var codebeamer = CodebeamerEvidence("assumed");
        var configitResolution = ConfigitResolution("assumed", ["configit-rule-1"]);
        var configitFact = CodebeamerFact(
            "configit-expression",
            "configit",
            "configit-rule-1",
            "configit.rule.expression",
            "rule.text",
            "RULE-EXPRESSION",
            "configit-expression-evidence",
            "configit-expression-citation");
        var sapFact = SapStockFact("sap-stock");
        var sapResolution = new WindchillSapRelationshipResolutionEvidence(
            "resolved",
            ["MAT-1"],
            [],
            "windchill-sap-v2",
            "windchill-sap-relationship-resolver-v1");
        var sapMapping = RelationshipMapping(
            "part-1",
            "MAT-1",
            sapFact.EvidenceIds,
            sapFact.CitationIds);
        var workload = new QuestionWorkloadPlan(
            [QuestionWorkloadCategory.ExactStructuredFact],
            [
                "windchill.part.identity",
                "windchill.part.number",
                "codebeamer.requirement.requirement-id",
                "requirement.title",
                "requirement.status",
                "configit.rule.identity",
                "configit.rule.expression",
                "configit.rule.enabled",
                "sap.material.material-number",
                "sap.stock.unrestricted",
                "sap.stock.plant",
                "sap.stock.unit"
            ],
            ["windchill", "codebeamer", "configit", "sap"],
            [],
            [],
            false);
        var factEvidence = FactEvidence([
            .. codebeamer.Result.Facts,
            configitFact,
            sapFact
        ]) with
        {
            AuthoritativeEntityIds = ["PART-1", "REQ-123", "configit-rule-1", "MAT-1"],
            RelationshipMappings = [sapMapping],
            RelationshipResolution = sapResolution,
            WindchillCodebeamerRelationshipResolution = codebeamer.Resolution,
            WindchillConfigitRelationshipResolution = configitResolution,
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: factEvidence) with
        {
            WorkloadPlan = workload,
            RelationshipMappings = [sapMapping],
            RelationshipResolution = sapResolution,
            WindchillCodebeamerRelationshipResolution = codebeamer.Resolution,
            WindchillConfigitRelationshipResolution = configitResolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);
        var codebeamerContext = Assert.IsType<WindchillCodebeamerRelationshipContextBlock>(
            package.WindchillCodebeamerRelationshipContext);
        var configitContext = Assert.IsType<WindchillConfigitRelationshipContextBlock>(
            package.WindchillConfigitRelationshipContext);
        var sapContext = Assert.IsType<WindchillSapRelationshipContextBlock>(
            package.RelationshipContext);
        var sapFacts = sapContext.Rules.SelectMany(rule => rule.Facts).ToArray();

        Assert.NotEmpty(codebeamerContext.Facts);
        Assert.All(codebeamerContext.Facts, fact =>
        {
            Assert.Equal("codebeamer", fact.SourceApplication, ignoreCase: true);
            Assert.NotEmpty(fact.EvidenceIds);
            Assert.NotEmpty(fact.CitationIds);
        });
        Assert.NotEmpty(configitContext.Facts);
        Assert.All(configitContext.Facts, fact =>
        {
            Assert.Equal("configit", fact.SourceApplication, ignoreCase: true);
            Assert.NotEmpty(fact.EvidenceIds);
            Assert.NotEmpty(fact.CitationIds);
        });
        Assert.NotEmpty(sapFacts);
        Assert.Contains(sapFacts, fact =>
            string.Equals(fact.SourceApplication, "SAP", StringComparison.OrdinalIgnoreCase));
        Assert.All(sapFacts, fact =>
        {
            Assert.Contains(
                fact.SourceApplication,
                ["windchill", "sap"],
                StringComparer.OrdinalIgnoreCase);
            Assert.NotEmpty(fact.EvidenceIds);
            Assert.NotEmpty(fact.CitationIds);
        });
    }

    [Fact]
    public void Compile_PreservesSuppliedCodebeamerCandidatesWithoutUriMappings()
    {
        var fixture = CodebeamerEvidence("assumed");
        var assumedResolution = fixture.Resolution with
        {
            ResolutionState = "assumed",
            TargetEntityIds = ["REQ-123"],
            CandidateEntityIds = ["REQ-123"]
        };
        var result = fixture.Result with
        {
            Facts = fixture.Result.Facts
                .Where(fact => fact.FieldId == "requirement.title")
                .ToArray(),
            WindchillCodebeamerRelationshipMappings = [],
            WindchillCodebeamerRelationshipResolution = assumedResolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: result) with
        {
            WorkloadPlan = CodebeamerWorkload(),
            WindchillCodebeamerRelationshipMappings = [],
            WindchillCodebeamerRelationshipResolution = assumedResolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);
        var relationshipContext = Assert.IsType<WindchillCodebeamerRelationshipContextBlock>(
            package.WindchillCodebeamerRelationshipContext);

        Assert.Equal("assumed", relationshipContext.Resolution.ResolutionState);
        Assert.Empty(relationshipContext.Mappings);
        Assert.Contains(package.EngineeringFacts, fact => fact.FactId == "codebeamer-title");
        Assert.Equal(["codebeamer-title"], relationshipContext.Facts.Select(fact => fact.FactId));
    }

    [Fact]
    public void Compile_PreservesCodebeamerFactsForUnresolvedWindchillLinks()
    {
        var fixture = CodebeamerEvidence("unresolved");
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: fixture.Result) with
        {
            WorkloadPlan = CodebeamerWorkload(),
            WindchillCodebeamerRelationshipResolution = fixture.Resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Contains(package.EngineeringFacts, fact => fact.SourceApplication == "codebeamer");
        Assert.Equal("unresolved", package.WindchillCodebeamerRelationshipContext?.Resolution.ResolutionState);
        Assert.Equal("partial", package.WindchillCodebeamerRelationshipContext?.FactCoverage);
    }

    [Fact]
    public void Compile_PreservesCodebeamerFactsForNonPairDualApplicationWorkload()
    {
        var fixture = CodebeamerEvidence("not-applicable");
        var priority = CodebeamerFact(
            "codebeamer-priority",
            "codebeamer",
            "REQ-123",
            "codebeamer.requirement.priority",
            "priority",
            "High",
            "codebeamer-priority-evidence",
            "codebeamer-priority-citation");
        var retrievalResult = fixture.Result with
        {
            Facts = [.. fixture.Result.Facts, priority]
        };
        var unrelatedWorkload = new QuestionWorkloadPlan(
            [QuestionWorkloadCategory.ExactStructuredFact],
            ["windchill.part.number", "codebeamer.requirement.priority"],
            ["windchill", "codebeamer"],
            [],
            [],
            false);
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: retrievalResult) with
        {
            WorkloadPlan = unrelatedWorkload,
            WindchillCodebeamerRelationshipResolution = fixture.Resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Contains(package.EngineeringFacts, fact => fact.FactId == "codebeamer-priority");
        Assert.Null(package.WindchillCodebeamerRelationshipContext);
    }

    [Fact]
    public void Compile_DoesNotRequireWindchillUriFactToUseAssumedRequirementCandidates()
    {
        var fixture = CodebeamerEvidence("assumed");
        var mismatchedFacts = fixture.Result.Facts
            .Select(fact => fact.FactId == "windchill-uri-fact"
                ? fact with
                {
                    Provenance = fact.Provenance! with { Source = "codebeamer" }
                }
                : fact)
            .ToArray();
        var factEvidence = fixture.Result with { Facts = mismatchedFacts };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: factEvidence) with
        {
            WorkloadPlan = CodebeamerWorkload(),
            WindchillCodebeamerRelationshipMappings = [],
            WindchillCodebeamerRelationshipResolution = fixture.Resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Empty(package.WindchillCodebeamerRelationshipContext?.Mappings ?? []);
        Assert.Contains(package.EngineeringFacts, fact => fact.FactId == "codebeamer-title");
    }

    [Fact]
    public void Compile_BindsAssumedConfigitCandidatesAndKeepsSelectedWindchillFacts()
    {
        var resolution = ConfigitResolution("assumed", ["configit-rule-1"]);
        var partFact = CodebeamerFact(
            "windchill-number",
            "windchill",
            "WT-PART-1",
            "windchill.part.number",
            "number",
            "0000003874",
            "windchill-number-evidence",
            "windchill-number-citation");
        var configitFact = CodebeamerFact(
            "configit-expression",
            "configit",
            "configit-rule-1",
            "configit.rule.expression",
            "rule.text",
            "RULE-EXPRESSION",
            "configit-expression-evidence",
            "configit-expression-citation");
        var result = FactEvidence([partFact, configitFact]) with
        {
            AuthoritativeEntityIds = ["WT-PART-1", "configit-rule-1"],
            WindchillConfigitRelationshipResolution = resolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: result) with
        {
            WorkloadPlan = ConfigitWorkload(),
            WindchillConfigitRelationshipResolution = resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);
        var relationshipContext = Assert.IsType<WindchillConfigitRelationshipContextBlock>(
            package.WindchillConfigitRelationshipContext);

        Assert.Contains(package.EngineeringFacts, fact => fact.FactId == "windchill-number");
        Assert.Equal(["configit-expression"], relationshipContext.Facts.Select(fact => fact.FactId));
        Assert.Equal("assumed", relationshipContext.Resolution.ResolutionState);
    }

    [Fact]
    public void Compile_KeepsSelectedWindchillFactsWhenConfigitCandidatesAreUnresolved()
    {
        var resolution = ConfigitResolution("unresolved", []);
        var partFact = CodebeamerFact(
            "windchill-number",
            "windchill",
            "WT-PART-1",
            "windchill.part.number",
            "number",
            "0000003874",
            "windchill-number-evidence",
            "windchill-number-citation");
        var result = FactEvidence([partFact]) with
        {
            AuthoritativeEntityIds = ["WT-PART-1"],
            WindchillConfigitRelationshipResolution = resolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: result) with
        {
            WorkloadPlan = ConfigitWorkload(),
            WindchillConfigitRelationshipResolution = resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Contains(package.EngineeringFacts, fact => fact.FactId == "windchill-number");
        Assert.Equal("unresolved", package.WindchillConfigitRelationshipContext?.Resolution.ResolutionState);
        Assert.Empty(package.WindchillConfigitRelationshipContext?.Facts ?? []);
    }

    [Fact]
    public void Compile_FallsBackWhenNarrowFactsDoNotMatchRequestedField()
    {
        var input = Input(
            Evidence(),
            factEvidence: FactEvidence([
                Fact() with { FieldId = "windchill.part.mass" }
            ])) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["windchill.part.weight"],
                ["Windchill"],
                [],
                [],
                false)
        };

        var result = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.False(result.NarrowWorkloadSatisfied);
        Assert.Contains(package.Claims, claim => claim.ClaimId == "relationship:relationship-1");
        Assert.Contains(package.EngineeringFacts, fact => fact.FieldId == "windchill.part.mass");
    }

    [Fact]
    public void Compile_ExplicitOnePerApplicationRequiresFactCoverageForEveryRequestedApplication()
    {
        var input = Input(
            Evidence(),
            factEvidence: FactEvidence([Fact()])) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["windchill.part.weight", "sap.stock.unrestricted"],
                ["Windchill", "SAP"],
                [],
                [],
                true)
        };

        var result = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.False(result.NarrowWorkloadSatisfied);
        Assert.Contains(package.Claims, claim => claim.ClaimId == "relationship:relationship-1");
        Assert.Single(package.EngineeringFacts);
    }

    [Fact]
    public void Compile_ExplicitOnePerApplicationRequiresEachRequestedCategoryForEveryApplication()
    {
        var sapParticipation = Participation() with
        {
            CandidateId = "participation-sap",
            SourceApplication = "SAP",
            Provenance = Participation().Provenance with
            {
                Provider = "sap-synthetic",
                Source = "SAP",
                NativeId = "MAT-1",
                ArtifactReference = "MAT-1"
            }
        };
        var input = Input(
            Evidence(),
            factEvidence: FactEvidence([Fact(), SapStockFact("sap-stock")]),
            applicationContext: ApplicationContext([Participation()])) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [
                    QuestionWorkloadCategory.ExactStructuredFact,
                    QuestionWorkloadCategory.ApplicationInventory
                ],
                ["windchill.part.weight", "sap.stock.unrestricted"],
                ["Windchill", "SAP"],
                [],
                [],
                true)
        };
        var incompleteInput = input with
        {
            ApplicationContext = ApplicationContext([Participation()])
        };

        var incompleteResult = new ContextCompiler().Compile(incompleteInput);
        var incompletePackage = Assert.IsType<ContextPackage>(incompleteResult.Package);

        Assert.False(incompleteResult.NarrowWorkloadSatisfied);
        Assert.Contains(incompletePackage.Claims, claim => claim.ClaimId == "relationship:relationship-1");
        Assert.Single(incompletePackage.ApplicationParticipation);

        var completeInput = input with
        {
            ApplicationContext = ApplicationContext([Participation(), sapParticipation])
        };
        var completeResult = new ContextCompiler().Compile(completeInput);
        var completePackage = Assert.IsType<ContextPackage>(completeResult.Package);

        Assert.True(completeResult.NarrowWorkloadSatisfied);
        Assert.Equal(2, completePackage.ApplicationParticipation.Count);
    }

    [Fact]
    public void Compile_RetainsInvestigationWideClaimsWhenRequestedFactIsUnavailable()
    {
        var input = Input(Evidence()) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["windchill.part.weight"],
                ["Windchill"],
                [],
                [],
                false)
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Contains(package.Claims, claim => claim.ClaimId == "relationship:relationship-1");
    }

    [Fact]
    public void Compile_BroadensExactFactWorkloadWhenNoFieldWasResolved()
    {
        var input = Input(
            Evidence(),
            factEvidence: FactEvidence([Fact()])) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                [],
                ["Windchill"],
                [],
                [],
                false)
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Contains(package.Claims, claim => claim.ClaimId == "relationship:relationship-1");
        Assert.Single(package.EngineeringFacts);
    }

    [Fact]
    public void Compile_UsesRequestedPassagesInsteadOfFactsAndGraphWhenPassagesAreAvailable()
    {
        var input = Input(
            Evidence(),
            sourceEvidence: SourceEvidence([Passage()]),
            factEvidence: FactEvidence([Fact()]),
            applicationContext: ApplicationContext([Participation()])) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.SourcePassage],
                [],
                ["Windchill"],
                ["dimensional requirements"],
                [],
                false)
        };

        var result = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.Empty(package.Claims);
        Assert.Empty(package.EngineeringFacts);
        Assert.Empty(package.ApplicationParticipation);
        Assert.Single(package.SourceEvidencePassages);
        Assert.True(result.NarrowWorkloadSatisfied);
    }

    [Fact]
    public void Compile_UsesApplicationParticipationInsteadOfFactsAndGraphWhenAvailable()
    {
        var input = Input(
            Evidence(),
            sourceEvidence: SourceEvidence([Passage()]),
            factEvidence: FactEvidence([Fact()]),
            applicationContext: ApplicationContext([Participation()])) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ApplicationInventory],
                [],
                [],
                [],
                [],
                false)
        };

        var result = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.Empty(package.Claims);
        Assert.Empty(package.EngineeringFacts);
        Assert.Empty(package.SourceEvidencePassages);
        Assert.Single(package.ApplicationParticipation);
        Assert.True(result.NarrowWorkloadSatisfied);
    }

    [Fact]
    public void Compile_MixedNarrowWorkloadMissingCategoryRetainsFullCompilationFallback()
    {
        var input = Input(
            Evidence(),
            sourceEvidence: SourceEvidence([Passage()]),
            applicationContext: ApplicationContext([])) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [
                    QuestionWorkloadCategory.SourcePassage,
                    QuestionWorkloadCategory.ApplicationInventory
                ],
                [],
                ["Windchill"],
                ["dimensional requirements"],
                [],
                false)
        };

        var result = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.Equal(CompilationDisposition.Ready, result.Disposition);
        Assert.False(result.NarrowWorkloadSatisfied);
        Assert.Contains(package.Claims, claim => claim.ClaimId == "relationship:relationship-1");
        Assert.Single(package.SourceEvidencePassages);
        Assert.Empty(package.ApplicationParticipation);
    }

    [Theory]
    [InlineData(QuestionWorkloadCategory.SourcePassage)]
    [InlineData(QuestionWorkloadCategory.ApplicationInventory)]
    public void Compile_BroadensWhenRequestedPassageOrParticipationIsUnavailable(
        QuestionWorkloadCategory category)
    {
        var sourceEvidence = category == QuestionWorkloadCategory.SourcePassage
            ? SourceEvidence([])
            : SourceEvidence([Passage()]);
        var applicationContext = category == QuestionWorkloadCategory.ApplicationInventory
            ? ApplicationContext([])
            : ApplicationContext([Participation()]);
        var input = Input(
            Evidence(),
            sourceEvidence: sourceEvidence,
            factEvidence: FactEvidence([Fact()]),
            applicationContext: applicationContext) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [category],
                [],
                ["Windchill"],
                category == QuestionWorkloadCategory.SourcePassage
                    ? ["dimensional requirements"]
                    : [],
                [],
                false)
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Contains(package.Claims, claim => claim.ClaimId == "relationship:relationship-1");
        Assert.Single(package.EngineeringFacts);
        Assert.Equal(category == QuestionWorkloadCategory.SourcePassage, package.SourceEvidencePassages.Count == 0);
        Assert.Equal(category == QuestionWorkloadCategory.ApplicationInventory, package.ApplicationParticipation.Count == 0);
    }

    [Fact]
    public void Compile_PreservesStableClaimEvidencePathAndChainReferences()
    {
        var evidence = Evidence();
        var result = new ContextCompiler().Compile(Input(evidence));
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.Equal(CompilationDisposition.Ready, result.Disposition);
        Assert.Contains(package.Claims, claim => claim.ClaimId == "chain-1");
        Assert.Contains(package.Claims, claim => claim.ClaimId == "path:path-1");
        Assert.Contains(package.Claims, claim => claim.ClaimId == "relationship:relationship-1");
        var chainClaim = package.Claims.Single(claim => claim.ClaimId == "chain-1");
        Assert.Equal("PLM Brain explanation", chainClaim.Statement);
        Assert.Equal("PLM Brain rationale", chainClaim.Rationale);
        Assert.Equal(0.875, chainClaim.Confidence);
        Assert.Equal(new[] { "relationship-1" }, chainClaim.RelationshipIds);
        Assert.All(package.Claims, claim =>
            Assert.All(claim.EvidenceIds, id => Assert.Contains(package.Sources, source => source.EvidenceId == id)));
        Assert.Equal("path-1", evidence.Paths.Single().PathId);
        Assert.Equal("chain-1", evidence.Chains.Single().ChainId);
        Assert.Equal(0.875, evidence.Chains.Single().Confidence);
    }

    [Fact]
    public void Compile_DeduplicatesIdenticalEvidenceSourcesByStableId()
    {
        var evidence = Evidence() with
        {
            Sources = [Source("evidence-1"), Source("evidence-1")]
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(Input(evidence)).Package);

        Assert.Single(package.Sources);
        Assert.Equal("evidence-1", package.Sources[0].EvidenceId);
    }

    [Fact]
    public void Compile_OmitsClaimsWithPartialProvenance()
    {
        var evidence = Evidence() with
        {
            Sources = [Source("evidence-1") with { ProvenanceId = "" }]
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(Input(evidence)).Package);

        Assert.Empty(package.Claims);
        Assert.Contains(package.Omissions, omission =>
            omission.ClaimId == "chain-1" && omission.Reason.Contains("complete source provenance", StringComparison.Ordinal));
        Assert.Empty(package.Sources);
    }

    [Fact]
    public void Compile_OmitsClaimsWhenEvidenceIdHasConflictingSources()
    {
        var evidence = Evidence() with
        {
            Sources = [Source("evidence-1"), Source("evidence-1") with { RecordId = "different-record" }]
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(Input(evidence)).Package);

        Assert.Empty(package.Claims);
        Assert.Contains(package.Omissions, omission =>
            omission.ClaimId == "chain-1" && omission.Reason.Contains("conflicting", StringComparison.Ordinal));
        Assert.Empty(package.Sources);
    }

    [Fact]
    public void Compile_DeniesEvidenceFromAnotherInvestigation()
    {
        var result = new ContextCompiler().Compile(Input(Evidence() with { InvestigationId = "investigation-2" }));

        Assert.Equal(CompilationDisposition.Denied, result.Disposition);
        Assert.Null(result.Package);
        Assert.All(result.CandidateDecisions, decision =>
        {
            Assert.False(decision.Approved);
            Assert.Equal("INVESTIGATION_MISMATCH", decision.ReasonCode);
            Assert.Contains("investigation does not match", decision.Reason, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Compile_DeniesEvidenceFromAnotherAuthorizationDecision()
    {
        var result = new ContextCompiler().Compile(Input(Evidence() with { AuthorizationDecisionId = "decision-2" }));

        Assert.Equal(CompilationDisposition.Denied, result.Disposition);
        Assert.Null(result.Package);
    }

    [Fact]
    public void Compile_ReportsCandidatesThatCannotFitInAnyContextStage()
    {
        var evidence = Evidence();
        var result = new ContextCompiler().Compile(Input(evidence, new ContextBudget(1)));
        var package = Assert.IsType<ContextPackage>(result.Package);
        var plan = Assert.IsType<ApprovedContextPlan>(result.ApprovedPlan);

        Assert.Equal(CompilationDisposition.ContextWindowExceeded, result.Disposition);
        Assert.Equal(3, package.Claims.Count);
        Assert.Empty(package.Omissions);
        Assert.Empty(plan.Stages);
        Assert.Equal(3, plan.OversizedCandidateIds.Count);
        Assert.Equal(plan.OversizedCandidateIds, result.Diagnostics
            .Select(diagnostic => diagnostic.Split('\'')[1]));
    }

    [Fact]
    public void Compile_PreservesRequestCorrelationAndCreatesStablePackageId()
    {
        var input = Input(Evidence());
        var first = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);
        var second = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Same(input.RequestContext, first.RequestContext);
        Assert.Equal(input.RequestContext.RequestId, first.RequestContext.RequestId);
        Assert.Equal(input.RequestContext.TraceId, first.RequestContext.TraceId);
        Assert.Equal(first.PackageId, second.PackageId);
    }

    [Fact]
    public void Compile_DeniesEvidenceWithMismatchedRequestCorrelation()
    {
        var result = new ContextCompiler().Compile(Input(Evidence() with { TraceId = "other-trace" }));

        Assert.Equal(CompilationDisposition.Denied, result.Disposition);
        Assert.Null(result.Package);
    }

    [Fact]
    public void Compile_AddsCurrentSourcePassagesWithoutChangingAuthoritativeGraphClaims()
    {
        var sourcePassage = Passage() with { RetrievalScore = -3.5 };
        var compiler = new ContextCompiler();
        var result = compiler.Compile(Input(Evidence(), sourceEvidence: SourceEvidence([sourcePassage])));
        var package = Assert.IsType<ContextPackage>(result.Package);
        var changedPackage = Assert.IsType<ContextPackage>(compiler.Compile(Input(
            Evidence(),
            sourceEvidence: SourceEvidence([sourcePassage with { Text = "Changed source text." }]))).Package);

        Assert.Equal(CompilationDisposition.Ready, result.Disposition);
        Assert.Equal("context-v3", package.SchemaVersion);
        Assert.Equal("compiler-v3", package.CompilerVersion);
        Assert.Equal(3, package.Claims.Count);
        Assert.Equal(1, package.SourceEvidencePassages.Count);
        Assert.Equal(sourcePassage, package.SourceEvidencePassages[0]);
        Assert.NotEqual(package.PackageId, changedPackage.PackageId);
        Assert.Empty(package.Omissions);
    }

    [Fact]
    public void Compile_ApprovesSourceEvidenceWhenNoGraphClaimsAreAvailable()
    {
        var evidenceWithoutGraphClaims = Evidence() with
        {
            Relationships = Array.Empty<RelationshipEvidence>(),
            Paths = Array.Empty<ImpactPathEvidence>(),
            Chains = Array.Empty<ImpactChainEvidence>()
        };

        var result = new ContextCompiler().Compile(Input(
            evidenceWithoutGraphClaims,
            sourceEvidence: SourceEvidence([Passage()])));

        var package = Assert.IsType<ContextPackage>(result.Package);
        Assert.Equal(CompilationDisposition.Ready, result.Disposition);
        Assert.Empty(package.Claims);
        Assert.Single(package.SourceEvidencePassages);
        Assert.Contains(
            "passage:SYNTH-PASSAGE-001",
            Assert.Single(Assert.IsType<ApprovedContextPlan>(result.ApprovedPlan).Stages).CandidateIds);
    }

    [Fact]
    public void Compile_ApprovesFactsAndParticipationAlongsideGraphAndPassageWithoutPromotingRelationships()
    {
        var result = new ContextCompiler().Compile(Input(
            Evidence(),
            sourceEvidence: SourceEvidence([Passage()]),
            factEvidence: FactEvidence([Fact()]),
            applicationContext: ApplicationContext([Participation()])));
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.Equal(3, package.Claims.Count);
        Assert.Equal("2.5", Assert.Single(package.EngineeringFacts)
            .ExactSourceValue.GetString());
        var participation = Assert.Single(package.ApplicationParticipation);
        Assert.Equal(SourceOperationStatus.Partial, participation.SourceOperationStatus);
        Assert.Contains("part-1", participation.CanonicalEntityIds);
        Assert.DoesNotContain(package.Claims, claim => claim.ClaimId == participation.CandidateId);
        Assert.Single(package.SourceEvidencePassages);
        Assert.Contains(result.CandidateDecisions, decision =>
            decision.CandidateType == "Graph" &&
            decision.CandidateId == "relationship:relationship-1" &&
            decision.Approved &&
            decision.Reason is null);
        Assert.Contains(result.CandidateDecisions, decision =>
            decision.CandidateType == "Fact" &&
            decision.CandidateId == "fact-1" &&
            decision.Approved);
        Assert.Contains(result.CandidateDecisions, decision =>
            decision.CandidateType == "Digest" &&
            decision.CandidateId == "participation-1" &&
            decision.Approved);
        Assert.Contains(result.CandidateDecisions, decision =>
            decision.CandidateType == "Evidence" &&
            decision.CandidateId == "SYNTH-PASSAGE-001" &&
            decision.Approved);
    }

    [Fact]
    public void Compile_ApprovesCandidatesBoundToPlmBrainEntitiesWithoutRelationshipsOrResolvedSubject()
    {
        var factEvidence = FactEvidence([Fact() with { SubjectId = "investigation-subject" }]) with
        {
            AuthoritativeEntityIds = ["WT-PART-1"]
        };
        var applicationContext = ApplicationContext([
            Participation() with { CanonicalEntityIds = ["orphan-entity"] }
        ]) with
        {
            AuthoritativeEntityIds = ["orphan-entity"]
        };
        var graphEvidence = Evidence() with
        {
            Relationships = [],
            Paths = [],
            Chains = []
        };
        var input = Input(
            graphEvidence,
            factEvidence: factEvidence,
            applicationContext: applicationContext) with
        {
            Subject = null
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Empty(package.Claims);
        Assert.Single(package.EngineeringFacts);
        Assert.Single(package.ApplicationParticipation);
        Assert.Empty(package.Omissions);
    }

    [Fact]
    public void Compile_ComparativeEvidenceVariantsPreserveGraphAndKeepEvidenceTypesDistinct()
    {
        var compiler = new ContextCompiler();
        var graph = Evidence();
        var fact = Fact();
        var passage = Passage();
        var participation = Participation();
        var plmOnly = Assert.IsType<ContextPackage>(compiler.Compile(Input(graph)).Package);
        var plmWithFacts = Assert.IsType<ContextPackage>(compiler.Compile(Input(
            graph,
            factEvidence: FactEvidence([fact]))).Package);
        var plmWithRag = Assert.IsType<ContextPackage>(compiler.Compile(Input(
            graph,
            sourceEvidence: SourceEvidence([passage]))).Package);
        var combined = Assert.IsType<ContextPackage>(compiler.Compile(Input(
            graph,
            sourceEvidence: SourceEvidence([passage]),
            factEvidence: FactEvidence([fact]),
            applicationContext: ApplicationContext([participation]))).Package);

        var expectedGraphClaims = plmOnly.Claims.Select(claim => claim.ClaimId).ToArray();
        Assert.Equal(expectedGraphClaims, plmWithFacts.Claims.Select(claim => claim.ClaimId));
        Assert.Equal(expectedGraphClaims, plmWithRag.Claims.Select(claim => claim.ClaimId));
        Assert.Equal(expectedGraphClaims, combined.Claims.Select(claim => claim.ClaimId));
        Assert.Empty(plmOnly.EngineeringFacts);
        Assert.Single(plmWithFacts.EngineeringFacts);
        Assert.Empty(plmWithFacts.SourceEvidencePassages);
        Assert.Empty(plmWithRag.EngineeringFacts);
        Assert.Single(plmWithRag.SourceEvidencePassages);
        Assert.Equal("2.5", Assert.Single(combined.EngineeringFacts).ExactSourceValue.GetString());
        Assert.Equal(["fact-citation-1"], combined.EngineeringFacts.Single().CitationIds);
        Assert.Single(combined.SourceEvidencePassages);
        Assert.Equal(["participation-1"], combined.ApplicationParticipation
            .Select(candidate => candidate.CandidateId));
        Assert.DoesNotContain(combined.Claims, claim => claim.ClaimId == participation.CandidateId);
    }

    [Fact]
    public void Compile_ReducesPerApplicationOnlyForAnExplicitCardinalityAndApplicationSet()
    {
        var secondFact = Fact("fact-2") with
        {
            FieldId = "part.status",
            SourceFieldName = "status",
            DisplayLabel = "Status",
            FactRole = EngineeringFactRole.EntityAttribute,
            ExactSourceValue = JsonDocument.Parse("\"Released\"").RootElement.Clone(),
            EvidenceIds = ["fact-evidence-2"],
            CitationIds = ["fact-citation-2"]
        };
        var workload = new QuestionWorkloadPlan(
            [QuestionWorkloadCategory.ApplicationInventory],
            [],
            ["Windchill"],
            [],
            [],
            true);

        var result = new ContextCompiler().Compile(Input(
            Evidence(),
            factEvidence: FactEvidence([Fact(), secondFact]),
            applicationContext: ApplicationContext([
                Participation(),
                Participation() with { CandidateId = "participation-2" }
            ])) with
        {
            WorkloadPlan = workload
        });
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.Single(package.EngineeringFacts);
        Assert.Single(package.ApplicationParticipation);
        Assert.True(result.NarrowWorkloadSatisfied);
        Assert.Contains(package.Omissions, omission =>
            omission.ClaimId == "fact-2" &&
            omission.Reason.Contains("per-application fact set", StringComparison.Ordinal));
    }

    [Fact]
    public void Compile_DoesNotReduceWhenTheExplicitApplicationSetIsEmpty()
    {
        var secondFact = Fact("fact-2") with
        {
            FieldId = "part.status",
            SourceFieldName = "status",
            DisplayLabel = "Status",
            FactRole = EngineeringFactRole.EntityAttribute,
            ExactSourceValue = JsonDocument.Parse("\"Released\"").RootElement.Clone(),
            EvidenceIds = ["fact-evidence-2"],
            CitationIds = ["fact-citation-2"]
        };
        var workload = new QuestionWorkloadPlan(
            [QuestionWorkloadCategory.ExactStructuredFact],
            [],
            [],
            [],
            [],
            true);

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(Input(
            Evidence(),
            factEvidence: FactEvidence([Fact(), secondFact])) with
        {
            WorkloadPlan = workload
        }).Package);

        Assert.Equal(2, package.EngineeringFacts.Count);
        Assert.Empty(package.Omissions);
    }

    [Fact]
    public void Compile_PreservesEveryExactSapStockValueAcrossPlantAndCaptureTime()
    {
        var firstStock = SapStockFact("sap-stock-plant-1000") with
        {
            ExactSourceValue = JsonDocument.Parse("12.5").RootElement.Clone(),
            Dimensions = [Dimension("plant", "1000")],
            CapturedAt = DateTimeOffset.Parse("2026-11-18T10:00:00Z")
        };
        var secondStock = SapStockFact("sap-stock-plant-2000") with
        {
            ExactSourceValue = JsonDocument.Parse("8.25").RootElement.Clone(),
            Dimensions = [Dimension("plant", "2000")],
            CapturedAt = DateTimeOffset.Parse("2026-11-19T10:00:00Z")
        };
        var workload = new QuestionWorkloadPlan(
            [QuestionWorkloadCategory.ExactStructuredFact],
            ["sap.stock.unrestricted"],
            ["sap"],
            [],
            ["snapshotCapturedAt"],
            false);

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(Input(
            Evidence(),
            factEvidence: FactEvidence([firstStock, secondStock])) with
        {
            WorkloadPlan = workload
        }).Package);

        Assert.Equal(
            ["sap-stock-plant-1000", "sap-stock-plant-2000"],
            package.EngineeringFacts.Select(fact => fact.FactId).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["1000", "2000"],
            package.EngineeringFacts
                .Select(fact => fact.Dimensions.Single().ExactValue.GetString())
                .Order(StringComparer.Ordinal));
        Assert.Equal(
            ["2026-11-18T10:00:00.0000000+00:00", "2026-11-19T10:00:00.0000000+00:00"],
            package.EngineeringFacts
                .Select(fact => fact.CapturedAt?.ToString("O"))
                .Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(QuestionWorkloadCategory.SubjectImpact)]
    [InlineData(QuestionWorkloadCategory.ExhaustiveInvestigation)]
    [InlineData(QuestionWorkloadCategory.FollowUpOrClarification)]
    public void Compile_PreservesBroadWorkloadsAcrossFactsPassagesAndParticipation(
        QuestionWorkloadCategory category)
    {
        var secondFact = Fact("fact-2") with
        {
            FieldId = "part.status",
            SourceFieldName = "status",
            DisplayLabel = "Status",
            FactRole = EngineeringFactRole.EntityAttribute,
            ExactSourceValue = JsonDocument.Parse("\"Released\"").RootElement.Clone(),
            EvidenceIds = ["fact-evidence-2"],
            CitationIds = ["fact-citation-2"]
        };
        var secondPassage = Passage("SYNTH-PASSAGE-002") with
        {
            EvidenceIds = ["SYNTH-EVIDENCE-002"],
            CitationIds = ["SYNTH-CITATION-002"]
        };
        var workload = new QuestionWorkloadPlan(
            [category],
            [],
            ["Windchill"],
            [],
            [],
            false);

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(Input(
            Evidence(),
            sourceEvidence: SourceEvidence([Passage(), secondPassage]),
            factEvidence: FactEvidence([Fact(), secondFact]),
            applicationContext: ApplicationContext([
                Participation(),
                Participation() with { CandidateId = "participation-2" }
            ])) with
        {
            WorkloadPlan = workload
        }).Package);

        Assert.Equal(2, package.EngineeringFacts.Count);
        Assert.Equal(2, package.SourceEvidencePassages.Count);
        Assert.Equal(2, package.ApplicationParticipation.Count);
        Assert.Empty(package.Omissions);
    }

    [Theory]
    [InlineData("revision")]
    [InlineData("decision")]
    [InlineData("investigation")]
    [InlineData("request")]
    public void Compile_OmitsFactsWithMismatchedBindingsAndPreservesGraphClaims(string mismatch)
    {
        var result = FactEvidence([Fact()]) with
        {
            SnapshotRevision = mismatch == "revision" ? 2 : 1,
            AuthorizationDecisionId = mismatch == "decision" ? "decision-other" : "decision-1",
            InvestigationId = mismatch == "investigation" ? "investigation-2" : "investigation-1",
            RequestId = mismatch == "request" ? "request-other" : "request-1"
        };
        var compilation = new ContextCompiler().Compile(Input(
            Evidence(),
            factEvidence: result));
        var package = Assert.IsType<ContextPackage>(compilation.Package);

        Assert.Equal(3, package.Claims.Count);
        Assert.Empty(package.EngineeringFacts);
        Assert.Contains(package.Omissions, omission =>
            omission.Kind == ContextOmissionKind.EngineeringFact);
        var decision = Assert.Single(compilation.CandidateDecisions, candidate =>
            candidate.CandidateType == "Fact" && candidate.CandidateId == "fact-1");
        Assert.False(decision.Approved);
        Assert.Equal("COMPILER_REJECTION", decision.ReasonCode);
        Assert.Contains(
            mismatch == "revision"
                ? "snapshot revision does not match the fact retrieval result"
                : mismatch switch
                {
                    "decision" => "authorization decision does not match the active decision",
                    "investigation" => "investigation ID does not match the active investigation",
                    "request" => "request ID does not match the active request",
                    _ => throw new ArgumentOutOfRangeException(nameof(mismatch))
                },
            decision.Reason,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Compile_OmitsConflictingFactValuesWithoutDroppingIndependentGraphClaims()
    {
        var facts = FactEvidence(
        [
            Fact("fact-1"),
            Fact("fact-2") with
            {
                ExactSourceValue = JsonDocument.Parse("\"3.0\"").RootElement.Clone(),
                EvidenceIds = ["fact-evidence-2"],
                CitationIds = ["fact-citation-2"]
            }
        ]);
        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(Input(
            Evidence(),
            factEvidence: facts)).Package);

        Assert.Equal(3, package.Claims.Count);
        Assert.Empty(package.EngineeringFacts);
        Assert.Equal(2, package.Omissions.Count(omission =>
            omission.Kind == ContextOmissionKind.EngineeringFact));
    }

    [Fact]
    public void Compile_OmitsPassageWhoseIdConflictsWithAnIncludedGraphSourceId()
    {
        var graphEvidence = Evidence() with
        {
            Sources = Evidence().Sources
                .Select(source => source.EvidenceId == "evidence-1"
                    ? source with { CitationId = "SYNTH-PASSAGE-001" }
                    : source)
                .ToArray()
        };

        var package = Assert.IsType<ContextPackage>(
            new ContextCompiler().Compile(Input(
                graphEvidence,
                sourceEvidence: SourceEvidence([Passage()]))).Package);

        Assert.Equal(3, package.Claims.Count);
        Assert.Empty(package.SourceEvidencePassages);
        Assert.Contains(package.Omissions, omission =>
            omission.Kind == ContextOmissionKind.SourceEvidencePassage &&
            omission.ClaimId == "SYNTH-PASSAGE-001" &&
            omission.Reason.Contains("conflicts", StringComparison.Ordinal));
    }

    [Fact]
    public void Compile_DoesNotCreateGraphClaimsFromSourcePassages()
    {
        var graphEvidence = Evidence() with
        {
            Relationships = [],
            Paths = [],
            Chains = [],
            Sources = []
        };

        var result = new ContextCompiler().Compile(Input(
            graphEvidence,
            sourceEvidence: SourceEvidence([Passage()])));
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.Equal(CompilationDisposition.Ready, result.Disposition);
        Assert.Empty(package.Claims);
        Assert.Single(package.SourceEvidencePassages);
    }

    [Theory]
    [InlineData("investigation")]
    [InlineData("decision")]
    [InlineData("request")]
    [InlineData("trace")]
    [InlineData("snapshot")]
    [InlineData("version")]
    public void Compile_OmitsSourceEvidenceWithMismatchedResultBindingWithoutDroppingGraphClaims(string mismatch)
    {
        var sourceEvidence = SourceEvidence([Passage()]) with
        {
            InvestigationId = mismatch == "investigation" ? "investigation-2" : "investigation-1",
            AuthorizationDecisionId = mismatch == "decision" ? "decision-2" : "decision-1",
            RequestId = mismatch == "request" ? "request-2" : "request-1",
            TraceId = mismatch == "trace" ? "trace-2" : "trace-1",
            SnapshotRevision = mismatch == "snapshot" ? -1 : 1,
            SourceVersion = mismatch == "version" ? "" : "source-evidence-v1"
        };

        var package = Assert.IsType<ContextPackage>(
            new ContextCompiler().Compile(Input(Evidence(), sourceEvidence: sourceEvidence)).Package);

        Assert.Equal(3, package.Claims.Count);
        Assert.Empty(package.SourceEvidencePassages);
        Assert.Contains(package.Omissions, omission =>
            omission.Kind == ContextOmissionKind.SourceEvidencePassage &&
            omission.ClaimId == "SYNTH-PASSAGE-001" &&
            omission.Reason.Contains("binding", StringComparison.Ordinal));
    }

    [Fact]
    public void Compile_OmitsPassagesWithMismatchedInvestigationOrAuthorizationDecision()
    {
        var passages = new[]
        {
            Passage("SYNTH-PASSAGE-INVESTIGATION") with { InvestigationId = "investigation-2" },
            Passage("SYNTH-PASSAGE-DECISION") with { AuthorizationDecisionId = "decision-2" }
        };

        var package = Assert.IsType<ContextPackage>(
            new ContextCompiler().Compile(Input(Evidence(), sourceEvidence: SourceEvidence(passages))).Package);

        Assert.Equal(3, package.Claims.Count);
        Assert.Empty(package.SourceEvidencePassages);
        Assert.Equal(2, package.Omissions.Count(omission =>
            omission.Kind == ContextOmissionKind.SourceEvidencePassage));
    }

    [Fact]
    public void Compile_OmitsPassagesWithoutCompleteSourceProvenance()
    {
        var incompletePassage = Passage() with
        {
            CanonicalEntityIds = [],
            SourceRecordId = "",
            EvidenceIds = [],
            ProvenanceId = ""
        };

        var package = Assert.IsType<ContextPackage>(
            new ContextCompiler().Compile(Input(
                Evidence(),
                sourceEvidence: SourceEvidence([incompletePassage]))).Package);

        Assert.Equal(3, package.Claims.Count);
        Assert.Empty(package.SourceEvidencePassages);
        Assert.Contains(package.Omissions, omission =>
            omission.Kind == ContextOmissionKind.SourceEvidencePassage &&
            omission.Reason.Contains("provenance", StringComparison.Ordinal));
    }

    [Fact]
    public void Compile_PreservesBoundProjectionDiagnosticsWhenTheSnapshotHasNoPassages()
    {
        var diagnostics = new SourceEvidenceRetrievalDiagnostics(
            "partial",
            "partial",
            new SourceEvidenceProjectionDiagnostics(
                246,
                0,
                new Dictionary<string, int> { ["sap"] = 0 },
                new Dictionary<string, int> { ["missingFieldLineage"] = 3 },
                new Dictionary<string, int> { ["partial"] = 1 }));
        var sourceEvidence = SourceEvidence([]) with { Diagnostics = diagnostics };

        var result = new ContextCompiler().Compile(Input(Evidence(), sourceEvidence: sourceEvidence));
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.Equal(diagnostics, package.SourceEvidenceDiagnostics);
        Assert.Empty(package.SourceEvidencePassages);
    }

    [Fact]
    public void Compile_PreservesStaleAndUnknownPassagesButRejectsMismatchedSnapshotPassages()
    {
        var passages = new[]
        {
            Passage("SYNTH-PASSAGE-CURRENT") with { RetrievalScore = -3.5 },
            Passage("SYNTH-PASSAGE-STALE") with { Freshness = "stale" },
            Passage("SYNTH-PASSAGE-UNKNOWN") with { Freshness = "unknown" },
            Passage("SYNTH-PASSAGE-OTHER-REVISION") with { SnapshotRevision = 2 },
            Passage("SYNTH-PASSAGE-NONFINITE-SCORE") with { RetrievalScore = double.PositiveInfinity }
        };

        var package = Assert.IsType<ContextPackage>(
            new ContextCompiler().Compile(Input(Evidence(), sourceEvidence: SourceEvidence(passages))).Package);

        Assert.Equal(3, package.Claims.Count);
        Assert.Equal(
            ["SYNTH-PASSAGE-CURRENT", "SYNTH-PASSAGE-STALE", "SYNTH-PASSAGE-UNKNOWN"],
            package.SourceEvidencePassages.Select(passage => passage.PassageId));
        Assert.Equal(2, package.Omissions.Count(omission =>
            omission.Kind == ContextOmissionKind.SourceEvidencePassage));
        Assert.Contains(package.SourceEvidencePassages, passage =>
            passage.PassageId == "SYNTH-PASSAGE-STALE" && passage.Freshness == "stale");
        Assert.Contains(package.Omissions, omission =>
            omission.ClaimId == "SYNTH-PASSAGE-NONFINITE-SCORE" &&
            omission.Reason.Contains("cannot be serialized", StringComparison.Ordinal));
    }

    [Fact]
    public void Compile_DeduplicatesIdenticalPassagesAndOmitsConflictingStablePassageIds()
    {
        var repeatedPassage = Passage("SYNTH-PASSAGE-DUPLICATE");
        var conflictingPassage = repeatedPassage with { Text = "Conflicting passage text." };
        var sourceEvidence = SourceEvidence(
        [
            repeatedPassage,
            repeatedPassage,
            Passage("SYNTH-PASSAGE-CONFLICT"),
            conflictingPassage with { PassageId = "SYNTH-PASSAGE-CONFLICT" }
        ]);

        var package = Assert.IsType<ContextPackage>(
            new ContextCompiler().Compile(Input(Evidence(), sourceEvidence: sourceEvidence)).Package);

        Assert.Equal(["SYNTH-PASSAGE-DUPLICATE"], package.SourceEvidencePassages
            .Select(passage => passage.PassageId));
        Assert.Contains(package.Omissions, omission =>
            omission.Kind == ContextOmissionKind.SourceEvidencePassage &&
            omission.ClaimId == "SYNTH-PASSAGE-DUPLICATE" &&
            omission.Reason.Contains("duplicate", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(package.Omissions, omission =>
            omission.Kind == ContextOmissionKind.SourceEvidencePassage &&
            omission.ClaimId == "SYNTH-PASSAGE-CONFLICT" &&
            omission.Reason.Contains("conflicting", StringComparison.Ordinal));
        Assert.Equal(3, package.Claims.Count);
    }

    [Fact]
    public void Compile_PreservesEquivalentPassagesWithDifferentStableIds()
    {
        var first = Passage("SYNTH-PASSAGE-FIRST");
        var duplicate = first with { PassageId = "SYNTH-PASSAGE-SECOND" };

        var package = Assert.IsType<ContextPackage>(
            new ContextCompiler().Compile(Input(
                Evidence(),
                sourceEvidence: SourceEvidence([first, duplicate]))).Package);

        Assert.Equal(["SYNTH-PASSAGE-FIRST", "SYNTH-PASSAGE-SECOND"], package.SourceEvidencePassages
            .Select(passage => passage.PassageId));
        Assert.DoesNotContain(package.Omissions, omission =>
            omission.Kind == ContextOmissionKind.SourceEvidencePassage &&
            omission.ClaimId == "SYNTH-PASSAGE-SECOND");
    }

    [Fact]
    public void Compile_StagesPassagesWithoutDroppingAuthorizedGraphClaims()
    {
        var result = new ContextCompiler().Compile(Input(
            Evidence(),
            new ContextBudget(1_000),
            SourceEvidence([Passage() with { Text = new string('x', 4_000) }])));
        var package = Assert.IsType<ContextPackage>(result.Package);
        var plan = Assert.IsType<ApprovedContextPlan>(result.ApprovedPlan);

        Assert.Equal(3, package.Claims.Count);
        Assert.True(package.SourceEvidencePassages.Count > 1);
        Assert.Empty(plan.OversizedCandidateIds);
        Assert.Equal(
            new string('x', 4_000),
            string.Concat(package.SourceEvidencePassages
                .OrderBy(passage => passage.SegmentIndex)
                .Select(passage => passage.Text)));
        Assert.Equal(
            package.Claims.Select(claim => $"claim:{claim.ClaimId}")
                .Concat(package.SourceEvidencePassages.Select(passage => $"passage:{passage.PassageId}"))
                .Order(StringComparer.Ordinal),
            plan.Stages.SelectMany(stage => stage.CandidateIds).Order(StringComparer.Ordinal));
        Assert.Empty(package.Omissions);
    }

    [Fact]
    public void Compile_StagesEveryApplicationPassageAndPreservesItsCitation()
    {
        var applications = new[] { "Codebeamer", "Configit", "SAP", "Teamcenter", "Windchill" };
        var passages = applications.Select((application, index) =>
        {
            var passageId = $"SYNTH-PASSAGE-APPLICATION-{index}";
            return Passage(passageId) with
            {
                SourceApplication = application,
                SourceRecordId = $"SYNTH-NATIVE-{index}",
                Text = new string((char)('a' + index), 2_000),
                EvidenceIds = [$"SYNTH-EVIDENCE-{index}"],
                CitationIds = [$"SYNTH-CITATION-{index}"],
                SourceFieldName = "description",
                SourceTimestamp = "2026-11-18T10:00:00Z"
            };
        }).ToArray();

        var result = new ContextCompiler().Compile(Input(
            Evidence(),
            new ContextBudget(800),
            SourceEvidence(passages)));
        var package = Assert.IsType<ContextPackage>(result.Package);
        var plan = Assert.IsType<ApprovedContextPlan>(result.ApprovedPlan);
        var stagedPassages = plan.Stages
            .SelectMany(stage => stage.Package.SourceEvidencePassages)
            .ToArray();

        Assert.True(plan.Stages.Count > 1);
        Assert.Equal(passages.Length, stagedPassages.Select(passage => passage.SourceRecordId).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(applications.Order(StringComparer.Ordinal),
            package.SourceEvidencePassages.Select(passage => passage.SourceApplication)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        foreach (var original in passages)
        {
            var segments = stagedPassages
                .Where(passage => passage.SourceRecordId == original.SourceRecordId)
                .OrderBy(passage => passage.SegmentIndex)
                .ToArray();
            Assert.Equal(original.Text, string.Concat(segments.Select(passage => passage.Text)));
            Assert.Equal(segments.Length, segments[0].SegmentCount);
            Assert.All(segments, passage =>
            {
                Assert.NotEmpty(passage.CitationIds);
                Assert.Equal("description", passage.SourceFieldName);
                Assert.Equal("2026-11-18T10:00:00Z", passage.SourceTimestamp);
                Assert.Equal(segments.Length, passage.SegmentCount);
            });
        }
    }

    private static ContextCompilationInput Input(
        EvidenceRetrievalResult evidence,
        ContextBudget? budget = null,
        SourceEvidenceRetrievalResult? sourceEvidence = null,
        FactEvidenceRetrievalResult? factEvidence = null,
        ApplicationContextRetrievalResult? applicationContext = null) =>
        new(
            RequestContext(),
            "investigation-1",
            new ResolvedEntity("plm", "Part", "part-1", "Part 1"),
            new ImpactScope(new HashSet<string>(StringComparer.Ordinal), 3, new HashSet<string>(StringComparer.Ordinal), null),
            new AuthorizationScope(
                "tenant-1",
                "subject-1",
                "policy-1",
                "decision-1",
                new HashSet<string>(["investigation:read-impact-evidence"], StringComparer.Ordinal),
                DateTimeOffset.UtcNow.AddMinutes(1)),
            evidence,
            budget ?? new ContextBudget(10_000),
            sourceEvidence,
            factEvidence,
            applicationContext);

    private static SourceEvidenceRetrievalResult SourceEvidence(
        IReadOnlyList<SourceEvidencePassage> passages) =>
        new("investigation-1", 1, "source-evidence-v1", "decision-1", "request-1", "trace-1", passages);

    private static FactEvidenceRetrievalResult FactEvidence(
        IReadOnlyList<EngineeringFactEvidence> facts) =>
        new("investigation-1", 1, "source-v1", "ontology-v1", "decision-1", "request-1", "trace-1", facts);

    private static QuestionWorkloadPlan CodebeamerWorkload() =>
        new(
            [QuestionWorkloadCategory.ExactStructuredFact],
            [
                "windchill.part.identity",
                "windchill.part.native-id",
                "windchill.part.number",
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
                "codebeamer.requirement.stale"
            ],
            ["windchill", "codebeamer"],
            [],
            [],
            false);

    private static QuestionWorkloadPlan ConfigitWorkload() =>
        new(
            [QuestionWorkloadCategory.ExactStructuredFact],
            [
                "windchill.part.identity",
                "windchill.part.number",
                "configit.rule.identity",
                "configit.rule.expression"
            ],
            ["windchill", "configit"],
            [],
            [],
            false);

    private static WindchillConfigitRelationshipResolutionEvidence ConfigitResolution(
        string state,
        IReadOnlyList<string> targetIds) =>
        new(
            state,
            targetIds,
            targetIds,
            "windchill-configit-v1",
            "windchill-configit-relationship-resolver-v1")
        {
            InvestigationId = "investigation-1",
            SnapshotRevision = 1,
            AuthorizationDecisionId = "decision-1",
            RequestId = "request-1",
            TraceId = "trace-1"
        };

    private static (
        FactEvidenceRetrievalResult Result,
        WindchillCodebeamerRelationshipResolutionEvidence Resolution) CodebeamerEvidence(string state)
    {
        var uri = "https://windchill.example/part/PART-1";
        var sourceUri = CodebeamerFact(
            "windchill-uri-fact",
            "windchill",
            "PART-1",
            "windchill.part.identity",
            "properties.windchillResourceUri",
            uri,
            "windchill-uri-evidence",
            "windchill-uri-citation");
        var targetUri = CodebeamerFact(
            "codebeamer-uri-fact",
            "codebeamer",
            "REQ-123",
            "relationship.uri",
            "properties.oslcTraceLinkTargetUris",
            uri,
            "codebeamer-uri-evidence",
            "codebeamer-uri-citation");
        var targetFact = CodebeamerFact(
            "codebeamer-title",
            "codebeamer",
            "REQ-123",
            "requirement.title",
            "title",
            "Seal validation requirement",
            "codebeamer-title-evidence",
            "codebeamer-title-citation");
        var resolution = new WindchillCodebeamerRelationshipResolutionEvidence(
            state,
            state == "assumed" ? ["REQ-123"] : [],
            state is "assumed" or "unresolved" ? ["REQ-123"] : [],
            "windchill-codebeamer-v2",
            "windchill-codebeamer-relationship-resolver-v2")
        {
            InvestigationId = "investigation-1",
            SnapshotRevision = 1,
            AuthorizationDecisionId = "decision-1",
            RequestId = "request-1",
            TraceId = "trace-1"
        };
        var result = FactEvidence([sourceUri, targetUri, targetFact]) with
        {
            AuthoritativeEntityIds = ["PART-1", "REQ-123"],
            WindchillCodebeamerRelationshipMappings = [],
            WindchillCodebeamerRelationshipResolution = resolution
        };
        return (result, resolution);
    }

    private static EngineeringFactEvidence CodebeamerFact(
        string factId,
        string application,
        string entityId,
        string fieldId,
        string sourceFieldName,
        string value,
        string evidenceId,
        string citationId) =>
        new(
            "1.0",
            factId,
            "investigation-1",
            1,
            application,
            entityId,
            application == "windchill" ? "Part" : "requirement",
            fieldId,
            sourceFieldName,
            sourceFieldName,
            EngineeringFactRole.EntityAttribute,
            JsonDocument.Parse(JsonSerializer.Serialize(value)).RootElement.Clone(),
            EngineeringFactValueType.Text,
            EngineeringFactValueType.Text,
            null,
            null,
            null,
            null,
            null,
            [],
            DateTimeOffset.Parse("2026-12-01T10:00:00Z"),
            null,
            null,
            null,
            null,
            null,
            EngineeringFactFreshness.Current,
            EngineeringFactCompleteness.Complete,
            EngineeringFactDerivationStatus.Raw,
            null,
            [],
            [evidenceId],
            [citationId],
            true,
            EngineeringFactAuthority.SourceAuthoritative,
            new EngineeringFactProvenance(
                application,
                $"{application}-provider",
                factId,
                "A",
                "execution-1",
                factId,
                null,
                DateTimeOffset.Parse("2026-12-01T10:00:00Z"),
                EngineeringFactAuthority.SourceAuthoritative),
            "decision-1")
        {
            SubjectId = "part-1"
        };

    private static WindchillSapRelationshipMappingEvidence RelationshipMapping(
        string sourceEntityId,
        string targetEntityId,
        IReadOnlyList<string> evidenceIds,
        IReadOnlyList<string> citationIds) =>
        new(
            "mapping-part-to-material",
            "WC_SAP_PART_TO_STOCK",
            "Windchill",
            sourceEntityId,
            "SAP",
            targetEntityId,
            evidenceIds,
            citationIds,
            new EngineeringFactProvenance(
                "Windchill/SAP",
                "relationship-resolver",
                sourceEntityId,
                "A",
                null,
                null,
                null,
                DateTimeOffset.Parse("2026-12-02T00:00:00Z"),
                EngineeringFactAuthority.SourceAuthoritative))
        {
            ResolutionMethod = "identity-exact",
            SourceFieldPath = "properties.partNumber",
            TargetFieldPath = "properties.materialNumber",
            SourceValue = "P-100",
            TargetValue = "P-100",
            CatalogVersion = "windchill-sap-v2",
            ResolverVersion = "windchill-sap-relationship-resolver-v1",
            SourceEvidenceIds = evidenceIds,
            TargetEvidenceIds = evidenceIds,
            SourceCitationIds = citationIds,
            TargetCitationIds = citationIds,
            InvestigationId = "investigation-1",
            SnapshotRevision = 1,
            SourceVersion = "source-v1",
            OntologyVersion = "ontology-v1",
            AuthorizationDecisionId = "decision-1",
            RequestId = "request-1",
            TraceId = "trace-1"
        };

    private static ApplicationContextRetrievalResult ApplicationContext(
        IReadOnlyList<ApplicationParticipationEvidence> participations) =>
        new("investigation-1", 1, "source-v1", "ontology-v1", "decision-1", "request-1", "trace-1", participations);

    private static EngineeringFactEvidence Fact(string factId = "fact-1") =>
        new(
            "1.0",
            factId,
            "investigation-1",
            1,
            "Windchill",
            "WT-PART-1",
            "Part",
            "part.weight",
            "weight",
            "Weight",
            EngineeringFactRole.Metric,
            JsonDocument.Parse("\"2.5\"").RootElement.Clone(),
            EngineeringFactValueType.Quantity,
            EngineeringFactValueType.Quantity,
            null,
            null,
            "kg",
            null,
            1,
            [],
            DateTimeOffset.Parse("2026-11-18T10:00:00Z"),
            null,
            null,
            null,
            null,
            null,
            EngineeringFactFreshness.Current,
            EngineeringFactCompleteness.Complete,
            EngineeringFactDerivationStatus.Raw,
            null,
            [],
            ["fact-evidence-1"],
            ["fact-citation-1"],
            true,
            EngineeringFactAuthority.SourceAuthoritative,
            new EngineeringFactProvenance(
                "Windchill",
                "windchill-synthetic",
                "WT-PART-1",
                "A",
                "execution-1",
                "WT-PART-1",
                null,
                DateTimeOffset.Parse("2026-11-18T10:00:00Z"),
                EngineeringFactAuthority.SourceAuthoritative),
            "decision-1")
        {
            SubjectId = "part-1",
            SourceNativeId = "WT-PART-1"
        };

    private static EngineeringFactEvidence SapStockFact(string factId) =>
        Fact(factId) with
        {
            SourceApplication = "SAP",
            SourceEntityId = "MAT-1",
            CanonicalEntityKind = "stock-metric",
            FieldId = "sap.stock.unrestricted",
            SourceFieldName = "Unrestricted stock",
            DisplayLabel = "Unrestricted stock",
            SourceValueType = EngineeringFactValueType.Quantity,
            ValueType = EngineeringFactValueType.Quantity,
            Unit = "EA",
            EvidenceIds = [$"evidence-{factId}"],
            CitationIds = [$"citation-{factId}"],
            Provenance = new EngineeringFactProvenance(
                "SAP",
                "sap-synthetic",
                "MAT-1",
                "A",
                "execution-1",
                "MAT-1",
                null,
                DateTimeOffset.Parse("2026-11-18T10:00:00Z"),
                EngineeringFactAuthority.SourceAuthoritative),
            SubjectId = "part-1",
            SourceNativeId = "MAT-1",
            NativeRecordKind = "stock-metric"
        };

    private static EngineeringFactDimension Dimension(string name, string value) =>
        new(
            name,
            name,
            JsonDocument.Parse(JsonSerializer.Serialize(value)).RootElement.Clone(),
            EngineeringFactValueType.Identifier,
            null);

    private static ApplicationParticipationEvidence Participation() =>
        new(
            "1.0",
            "participation-1",
            "investigation-1",
            1,
            "Windchill",
            ["part-1"],
            "gather-intelligence",
            SourceOperationStatus.Partial,
            EngineeringFactCompleteness.Partial,
            ["participation-evidence-1"],
            ["participation-citation-1"],
            EngineeringFactAuthority.SourceAuthoritative,
            new EngineeringFactProvenance(
                "Windchill",
                "windchill-synthetic",
                "WT-PART-1",
                "A",
                "execution-1",
                "WT-PART-1",
                null,
                DateTimeOffset.Parse("2026-11-18T10:00:00Z"),
                EngineeringFactAuthority.SourceAuthoritative),
            "decision-1");

    private static SourceEvidencePassage Passage(string passageId = "SYNTH-PASSAGE-001") =>
        new(
            passageId,
            "SYNTH-RECORD-001",
            "investigation-1",
            1,
            "Windchill",
            "SYNTH-NATIVE-RECORD-001",
            ["part-1"],
            "revision-1",
            "requirements[0].description",
            "Synthetic source-authored description with engineering detail.",
            ["SYNTH-EVIDENCE-001"],
            "SYNTH-PROVENANCE-001",
            "decision-1",
            "current",
            "hybrid",
            0.75,
            "source-index-v1",
            "synthetic-embedding-v1");

    private static EvidenceRetrievalResult Evidence() =>
        new(
            "investigation-1",
            [
                new RelationshipEvidence(
                    "relationship-1",
                    "part-1",
                    "part-2",
                    "depends-on",
                    "PLM Brain relationship explanation",
                    ["evidence-1"])
            ],
            [
                new ImpactPathEvidence(
                    "path-1",
                    ["part-1", "part-2"],
                    ["relationship-1"],
                    Meanings: ["PLM Brain path meaning"])
            ],
            [
                new ImpactChainEvidence(
                    "chain-1",
                    "part-1",
                    "part-2",
                    ["relationship-1"],
                    [new ImpactPathStep("relationship-1", "part-1", "part-2", "forward", "depends-on", "meaning")],
                    ["evidence-1"],
                    [],
                    "PLM Brain explanation",
                    0.875,
                    "PLM Brain rationale",
                    "active",
                    "strong")
            ],
            [Source("evidence-1")],
            "source-v1",
            "ontology-v1",
            "decision-1",
            "request-1",
            "trace-1");

    private static EvidenceSourceReference Source(string evidenceId) =>
        new(
            evidenceId,
            "relationship",
            "plm",
            "record-1",
            "revision-1",
            null,
            null,
            "provenance-1",
            "decision-1",
            Authority: "source-authoritative",
            Provider: "plm");

    private static RuntimeRequestContext RequestContext() =>
        new("request-1", "trace-1", "parent-1", "conversation-1");
}
