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
    public void Compile_StagesWindchillSapFactsWithoutDuplicatingAllFactsInEveryRuleContext()
    {
        var sourceFieldLabel = string.Concat(
            Enumerable.Repeat("Unrestricted stock source field metadata ", 160));
        var facts = Enumerable.Range(1, 20)
            .Select(index => SapStockFact($"stock-{index}") with
            {
                SourceFieldName = sourceFieldLabel,
                DisplayLabel = sourceFieldLabel
            })
            .ToArray();
        var relationshipResolution = new WindchillSapRelationshipResolutionEvidence(
            "resolved",
            ["MAT-1"],
            [],
            "windchill-sap-v2",
            "windchill-sap-relationship-resolver-v1");
        var mapping = RelationshipMapping(
            "part-1",
            "MAT-1",
            facts.SelectMany(fact => fact.EvidenceIds).ToArray(),
            facts.SelectMany(fact => fact.CitationIds).ToArray());
        var factEvidence = FactEvidence(facts) with
        {
            AuthoritativeEntityIds = ["MAT-1"],
            RelationshipMappings = [mapping],
            WindchillSapRelationshipResolution = relationshipResolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            new ContextBudget(16_128, "gpt-4o"),
            factEvidence: factEvidence) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExhaustiveInvestigation],
                ["sap.stock.unrestricted"],
                ["Windchill", "SAP"],
                [],
                [],
                false),
            RelationshipMappings = [mapping],
            WindchillSapRelationshipResolution = relationshipResolution
        };

        var result = new ContextCompiler().Compile(input);
        var plan = Assert.IsType<ApprovedContextPlan>(result.ApprovedPlan);

        Assert.Equal(CompilationDisposition.Ready, result.Disposition);
        Assert.Empty(plan.OversizedCandidateIds);
        Assert.True(plan.Stages.Count > 1);
        Assert.All(plan.Stages, stage =>
        {
            var stagedFactIds = stage.Package.EngineeringFacts
                .Select(fact => fact.FactId)
                .ToHashSet(StringComparer.Ordinal);
            var relationshipFacts = Assert.IsType<WindchillSapRelationshipContextBlock>(
                    stage.Package.RelationshipContext)
                .Rules
                .SelectMany(rule => rule.Facts);

            Assert.All(relationshipFacts, fact => Assert.Contains(fact.FactId, stagedFactIds));
        });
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
            WindchillSapRelationshipResolution = relationshipResolution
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
            WindchillSapRelationshipResolution = relationshipResolution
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
        Assert.Equal("resolved", package.WindchillSapRelationshipResolution?.ResolutionState);
    }

    [Fact]
    public void Compile_RequiresEveryRequestedExactField()
    {
        var input = Input(
            Evidence(),
            factEvidence: FactEvidence([
                Fact() with { FieldId = "windchill.part.weight" }
            ])) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["windchill.part.weight", "windchill.part.number"],
                ["Windchill"],
                [],
                [],
                false)
        };

        var result = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.False(result.NarrowWorkloadSatisfied);
        Assert.Single(package.EngineeringFacts);
        Assert.Contains(package.EngineeringFacts, fact => fact.FieldId == "windchill.part.weight");
        Assert.DoesNotContain(package.EngineeringFacts, fact => fact.FieldId == "windchill.part.number");
    }

    [Fact]
    public void Compile_ExplainsUnresolvedRelationshipWithoutIncludingUnlinkedSapFacts()
    {
        var fact = SapStockFact("unlinked-sap-stock");
        var factEvidence = FactEvidence([fact]) with
        {
            AuthoritativeEntityIds = ["MAT-1"],
            WindchillSapRelationshipResolution = new WindchillSapRelationshipResolutionEvidence(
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
            WindchillSapRelationshipResolution = factEvidence.WindchillSapRelationshipResolution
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
            WindchillSapRelationshipResolution = resolution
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
            WindchillSapRelationshipResolution = resolution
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
            WindchillSapRelationshipResolution = sapResolution,
            WindchillCodebeamerRelationshipResolution = codebeamer.Resolution,
            WindchillConfigitRelationshipResolution = configitResolution,
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: factEvidence) with
        {
            WorkloadPlan = workload,
            RelationshipMappings = [sapMapping],
            WindchillSapRelationshipResolution = sapResolution,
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
    public void Compile_DoesNotPromoteAssumedCodebeamerCandidatesWithMappingEvidence()
    {
        var fixture = CodebeamerEvidence("assumed");
        var source = fixture.Result.Facts.Single(fact => fact.FactId == "windchill-uri-fact");
        var target = fixture.Result.Facts.Single(fact => fact.FactId == "codebeamer-uri-fact");
        var resolution = fixture.Resolution;
        var mapping = CodebeamerMapping(source, target, "candidate-map");
        var result = fixture.Result with
        {
            WindchillCodebeamerRelationshipMappings = [mapping],
            WindchillCodebeamerRelationshipResolution = resolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: result) with
        {
            WorkloadPlan = CodebeamerWorkload(),
            WindchillCodebeamerRelationshipMappings = [mapping],
            WindchillCodebeamerRelationshipResolution = resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Equal("assumed", package.WindchillCodebeamerRelationshipResolution?.ResolutionState);
        Assert.Empty(package.WindchillCodebeamerRelationshipMappings);
        Assert.Empty(package.WindchillCodebeamerRelationshipContext?.Mappings ?? []);
    }

    [Theory]
    [InlineData("resolved")]
    [InlineData("ambiguous")]
    public void Compile_BindsCodebeamerMappingsForVerifiedRelationshipStates(string state)
    {
        var fixture = CodebeamerEvidence(state);
        var source = fixture.Result.Facts.Single(fact => fact.FactId == "windchill-uri-fact");
        var target = fixture.Result.Facts.Single(fact => fact.FactId == "codebeamer-uri-fact");
        var targets = state == "ambiguous"
            ? new[]
            {
                target,
                CodebeamerFact(
                    "codebeamer-uri-fact-2",
                    "codebeamer",
                    "REQ-456",
                    "relationship.uri",
                    "properties.oslcTraceLinkTargetUris",
                    JsonSerializer.Deserialize<string>(target.ExactSourceValue.GetRawText())!,
                    "codebeamer-uri-evidence-2",
                    "codebeamer-uri-citation-2")
            }
            : [target];
        var resolution = fixture.Resolution with
        {
            ResolutionState = state,
            TargetEntityIds = targets.Select(fact => fact.SourceEntityId).ToArray(),
            CandidateEntityIds = targets.Select(fact => fact.SourceEntityId).ToArray()
        };
        var mappings = targets.Select((targetFact, index) =>
            CodebeamerMapping(source, targetFact, $"mapping-{index + 1}") with
            {
                SourceValue = $" {source.ExactSourceValue.GetString()} ",
                TargetValue = $" {targetFact.ExactSourceValue.GetString()} "
            }).ToArray();
        var result = fixture.Result with
        {
            Facts = [.. fixture.Result.Facts, .. targets.Skip(1)],
            AuthoritativeEntityIds = ["PART-1", .. targets.Select(fact => fact.SourceEntityId)],
            WindchillCodebeamerRelationshipMappings = mappings,
            WindchillCodebeamerRelationshipResolution = resolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: result) with
        {
            WorkloadPlan = CodebeamerWorkload(),
            Subject = new ResolvedEntity("plm", "Part", "PART-1", "Part PART-1"),
            WindchillCodebeamerRelationshipMappings = mappings,
            WindchillCodebeamerRelationshipResolution = resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);
        var context = Assert.IsType<WindchillCodebeamerRelationshipContextBlock>(
            package.WindchillCodebeamerRelationshipContext);

        Assert.Equal(state, context.Resolution.ResolutionState);
        Assert.Equal(mappings.Select(mapping => mapping.MappingId), context.Mappings.Select(mapping => mapping.MappingId));
        Assert.Equal(targets.Select(fact => fact.SourceEntityId).Order(StringComparer.Ordinal),
            context.Mappings.Select(mapping => mapping.TargetEntityId).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Compile_BindsCodebeamerMappingToSelectedPartnerEndpoint()
    {
        var fixture = CodebeamerEvidence("resolved");
        var source = fixture.Result.Facts.Single(fact => fact.FactId == "windchill-uri-fact");
        var target = fixture.Result.Facts.Single(fact => fact.FactId == "codebeamer-uri-fact");
        var mapping = CodebeamerMapping(source, target, "mapping-1");
        var resolution = fixture.Resolution with
        {
            ResolutionState = "resolved",
            TargetEntityIds = ["REQ-123"],
            CandidateEntityIds = ["REQ-123"]
        };
        var result = fixture.Result with
        {
            WindchillCodebeamerRelationshipMappings = [mapping],
            WindchillCodebeamerRelationshipResolution = resolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: result) with
        {
            WorkloadPlan = CodebeamerWorkload(),
            Subject = new ResolvedEntity("Codebeamer", "Requirement", "REQ-123", "REQ-123"),
            WindchillCodebeamerRelationshipMappings = [mapping],
            WindchillCodebeamerRelationshipResolution = resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Equal([mapping], package.WindchillCodebeamerRelationshipMappings);
    }

    [Theory]
    [InlineData("windchill", "PART-OTHER")]
    [InlineData("codebeamer", "REQ-OTHER")]
    [InlineData("unknown", "PART-1")]
    [InlineData(null, null)]
    public void Compile_RejectsCodebeamerMappingNotBoundToSelectedEndpoint(
        string? selectedSystem,
        string? selectedEntityId)
    {
        var fixture = CodebeamerEvidence("resolved");
        var source = fixture.Result.Facts.Single(fact => fact.FactId == "windchill-uri-fact");
        var target = fixture.Result.Facts.Single(fact => fact.FactId == "codebeamer-uri-fact");
        var mapping = CodebeamerMapping(source, target, "mapping-1");
        var resolution = fixture.Resolution with
        {
            ResolutionState = "resolved",
            TargetEntityIds = ["REQ-123"],
            CandidateEntityIds = ["REQ-123"]
        };
        var result = fixture.Result with
        {
            WindchillCodebeamerRelationshipMappings = [mapping],
            WindchillCodebeamerRelationshipResolution = resolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: result) with
        {
            WorkloadPlan = CodebeamerWorkload(),
            Subject = selectedSystem is null
                ? null
                : new ResolvedEntity(selectedSystem, "Part", selectedEntityId!, selectedEntityId!),
            WindchillCodebeamerRelationshipMappings = [mapping],
            WindchillCodebeamerRelationshipResolution = resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Empty(package.WindchillCodebeamerRelationshipMappings);
        Assert.Null(package.WindchillCodebeamerRelationshipResolution);
    }

    [Theory]
    [InlineData("investigation")]
    [InlineData("snapshot")]
    [InlineData("authorization")]
    [InlineData("request")]
    [InlineData("trace")]
    [InlineData("endpoint")]
    [InlineData("source-application")]
    [InlineData("target-application")]
    [InlineData("source-value")]
    [InlineData("target-value")]
    [InlineData("source-fact-application")]
    [InlineData("target-fact-application")]
    [InlineData("source-provenance")]
    [InlineData("target-provenance")]
    public void Compile_RejectsInvalidlyBoundCodebeamerMappings(string invalidBinding)
    {
        var fixture = CodebeamerEvidence("resolved");
        var source = fixture.Result.Facts.Single(fact => fact.FactId == "windchill-uri-fact");
        var target = fixture.Result.Facts.Single(fact => fact.FactId == "codebeamer-uri-fact");
        var resolution = fixture.Resolution with
        {
            ResolutionState = "resolved",
            TargetEntityIds = ["REQ-123"],
            CandidateEntityIds = ["REQ-123"]
        };
        var mapping = CodebeamerMapping(source, target, "mapping-1");
        mapping = invalidBinding switch
        {
            "investigation" => mapping with { InvestigationId = "other-investigation" },
            "snapshot" => mapping with { SnapshotRevision = 2 },
            "authorization" => mapping with { AuthorizationDecisionId = "other-decision" },
            "request" => mapping with { RequestId = "other-request" },
            "trace" => mapping with { TraceId = "other-trace" },
            "endpoint" => mapping with { TargetEvidenceIds = ["missing-target-evidence"] },
            "source-application" => mapping with { SourceApplication = "Windchill" },
            "target-application" => mapping with { TargetApplication = "Codebeamer" },
            "source-value" => mapping with { SourceValue = "different-uri" },
            "target-value" => mapping with { TargetValue = "different-uri" },
            _ => mapping
        };
        var facts = fixture.Result.Facts.Select(fact => invalidBinding switch
        {
            "source-fact-application" when fact.FactId == source.FactId =>
                fact with { SourceApplication = "Windchill" },
            "target-fact-application" when fact.FactId == target.FactId =>
                fact with { SourceApplication = "Codebeamer" },
            "source-provenance" when fact.FactId == source.FactId =>
                fact with { Provenance = fact.Provenance! with { Source = "Windchill" } },
            "target-provenance" when fact.FactId == target.FactId =>
                fact with { Provenance = fact.Provenance! with { Source = "Codebeamer" } },
            _ => fact
        }).ToArray();
        var result = fixture.Result with
        {
            Facts = facts,
            WindchillCodebeamerRelationshipMappings = [mapping],
            WindchillCodebeamerRelationshipResolution = resolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: result) with
        {
            WorkloadPlan = CodebeamerWorkload(),
            WindchillCodebeamerRelationshipMappings = [mapping],
            WindchillCodebeamerRelationshipResolution = resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Empty(package.WindchillCodebeamerRelationshipMappings);
        Assert.Null(package.WindchillCodebeamerRelationshipResolution);
    }

    [Fact]
    public void FactEvidenceRetrievalResult_ExposesConfigitRelationshipMappings()
    {
        Assert.NotNull(typeof(FactEvidenceRetrievalResult)
            .GetProperty("WindchillConfigitRelationshipMappings"));
    }

    [Theory]
    [InlineData("resolved")]
    [InlineData("ambiguous")]
    public void Compile_BindsConfigitMappingsForVerifiedRelationshipStates(string state)
    {
        var targetIds = state == "ambiguous"
            ? new[] { "configit-rule-1", "configit-rule-2" }
            : ["configit-rule-1"];
        var source = CodebeamerFact(
            "windchill-identity",
            "windchill",
            "WT-PART-1",
            "windchill.part.identity",
            "properties.number",
            "P-100",
            "windchill-identity-evidence",
            "windchill-identity-citation");
        var targetFacts = targetIds.Select((targetId, index) =>
        new EngineeringFactEvidence[]
        {
            CodebeamerFact(
                $"configit-identity-{index + 1}",
                "configit",
                targetId,
                "configit.rule.identity",
                "properties.partNumber",
                "P-100",
                $"configit-identity-evidence-{index + 1}",
                $"configit-identity-citation-{index + 1}"),
            CodebeamerFact(
                $"configit-expression-{index + 1}",
                "configit",
                targetId,
                "configit.rule.expression",
                "properties.ruleText",
                $"RULE-{index + 1}",
                $"configit-expression-evidence-{index + 1}",
                $"configit-expression-citation-{index + 1}")
        }).SelectMany(facts => facts).ToArray();
        var mappings = targetFacts
            .Where(fact => fact.FieldId == "configit.rule.identity")
            .Select((target, index) => ConfigitMapping(source, target, $"configit-mapping-{index + 1}") with
            {
                SourceValue = $" {source.ExactSourceValue.GetString()} ",
                TargetValue = $" {target.ExactSourceValue.GetString()} "
            })
            .ToArray();
        var resolution = ConfigitResolution(state, targetIds);
        var result = FactEvidence([source, .. targetFacts]) with
        {
            AuthoritativeEntityIds = ["WT-PART-1", .. targetIds],
            WindchillConfigitRelationshipMappings = mappings,
            WindchillConfigitRelationshipResolution = resolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: result) with
        {
            WorkloadPlan = ConfigitWorkload(),
            Subject = new ResolvedEntity("plm", "Part", "WT-PART-1", "WT-PART-1"),
            WindchillConfigitRelationshipMappings = mappings,
            WindchillConfigitRelationshipResolution = resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);
        var context = Assert.IsType<WindchillConfigitRelationshipContextBlock>(
            package.WindchillConfigitRelationshipContext);

        Assert.Equal(state, context.Resolution.ResolutionState);
        Assert.Equal(mappings.Select(mapping => mapping.MappingId), context.Mappings.Select(mapping => mapping.MappingId));
        Assert.Equal(mappings.Select(mapping => mapping.TargetEntityId).Order(StringComparer.Ordinal),
            context.Mappings.Select(mapping => mapping.TargetEntityId).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Compile_BindsConfigitMappingToSelectedPartnerEndpoint()
    {
        var source = CodebeamerFact(
            "windchill-identity",
            "windchill",
            "WT-PART-1",
            "windchill.part.identity",
            "properties.number",
            "P-100",
            "windchill-identity-evidence",
            "windchill-identity-citation");
        var target = CodebeamerFact(
            "configit-identity",
            "configit",
            "configit-rule-1",
            "configit.rule.identity",
            "properties.partNumber",
            "P-100",
            "configit-identity-evidence",
            "configit-identity-citation");
        var mapping = ConfigitMapping(source, target, "configit-mapping-1");
        var resolution = ConfigitResolution("resolved", ["configit-rule-1"]);
        var result = FactEvidence([source, target]) with
        {
            AuthoritativeEntityIds = ["WT-PART-1", "configit-rule-1"],
            WindchillConfigitRelationshipMappings = [mapping],
            WindchillConfigitRelationshipResolution = resolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: result) with
        {
            WorkloadPlan = ConfigitWorkload(),
            Subject = new ResolvedEntity("Configit", "ConfigurationRule", "configit-rule-1", "Rule"),
            WindchillConfigitRelationshipMappings = [mapping],
            WindchillConfigitRelationshipResolution = resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Equal([mapping], package.WindchillConfigitRelationshipMappings);
    }

    [Theory]
    [InlineData("windchill", "WT-PART-OTHER")]
    [InlineData("configit", "configit-rule-other")]
    [InlineData("unknown", "WT-PART-1")]
    [InlineData(null, null)]
    public void Compile_RejectsConfigitMappingNotBoundToSelectedEndpoint(
        string? selectedSystem,
        string? selectedEntityId)
    {
        var source = CodebeamerFact(
            "windchill-identity",
            "windchill",
            "WT-PART-1",
            "windchill.part.identity",
            "properties.number",
            "P-100",
            "windchill-identity-evidence",
            "windchill-identity-citation");
        var target = CodebeamerFact(
            "configit-identity",
            "configit",
            "configit-rule-1",
            "configit.rule.identity",
            "properties.partNumber",
            "P-100",
            "configit-identity-evidence",
            "configit-identity-citation");
        var mapping = ConfigitMapping(source, target, "configit-mapping-1");
        var resolution = ConfigitResolution("resolved", ["configit-rule-1"]);
        var result = FactEvidence([source, target]) with
        {
            AuthoritativeEntityIds = ["WT-PART-1", "configit-rule-1"],
            WindchillConfigitRelationshipMappings = [mapping],
            WindchillConfigitRelationshipResolution = resolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: result) with
        {
            WorkloadPlan = ConfigitWorkload(),
            Subject = selectedSystem is null
                ? null
                : new ResolvedEntity(selectedSystem, "Part", selectedEntityId!, selectedEntityId!),
            WindchillConfigitRelationshipMappings = [mapping],
            WindchillConfigitRelationshipResolution = resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Empty(package.WindchillConfigitRelationshipMappings);
        Assert.Null(package.WindchillConfigitRelationshipResolution);
    }

    [Theory]
    [InlineData("investigation")]
    [InlineData("snapshot")]
    [InlineData("authorization")]
    [InlineData("request")]
    [InlineData("trace")]
    [InlineData("endpoint")]
    [InlineData("source-application")]
    [InlineData("target-application")]
    [InlineData("source-value")]
    [InlineData("target-value")]
    [InlineData("source-fact-application")]
    [InlineData("target-fact-application")]
    [InlineData("source-provenance")]
    [InlineData("target-provenance")]
    public void Compile_RejectsInvalidlyBoundConfigitMappings(string invalidBinding)
    {
        var source = CodebeamerFact(
            "windchill-identity",
            "windchill",
            "WT-PART-1",
            "windchill.part.identity",
            "properties.number",
            "P-100",
            "windchill-identity-evidence",
            "windchill-identity-citation");
        var target = CodebeamerFact(
            "configit-identity",
            "configit",
            "configit-rule-1",
            "configit.rule.identity",
            "properties.partNumber",
            "P-100",
            "configit-identity-evidence",
            "configit-identity-citation");
        var mapping = ConfigitMapping(source, target, "configit-mapping-1");
        mapping = invalidBinding switch
        {
            "investigation" => mapping with { InvestigationId = "other-investigation" },
            "snapshot" => mapping with { SnapshotRevision = 2 },
            "authorization" => mapping with { AuthorizationDecisionId = "other-decision" },
            "request" => mapping with { RequestId = "other-request" },
            "trace" => mapping with { TraceId = "other-trace" },
            "endpoint" => mapping with { TargetEvidenceIds = ["missing-evidence"] },
            "source-application" => mapping with { SourceApplication = "Windchill" },
            "target-application" => mapping with { TargetApplication = "Configit" },
            "source-value" => mapping with { SourceValue = "different-value" },
            "target-value" => mapping with { TargetValue = "different-value" },
            _ => mapping
        };
        var facts = new[] { source, target }.Select(fact => invalidBinding switch
        {
            "source-fact-application" when fact.FactId == source.FactId =>
                fact with { SourceApplication = "Windchill" },
            "target-fact-application" when fact.FactId == target.FactId =>
                fact with { SourceApplication = "Configit" },
            "source-provenance" when fact.FactId == source.FactId =>
                fact with { Provenance = fact.Provenance! with { Source = "Windchill" } },
            "target-provenance" when fact.FactId == target.FactId =>
                fact with { Provenance = fact.Provenance! with { Source = "Configit" } },
            _ => fact
        }).ToArray();
        var resolution = ConfigitResolution("resolved", ["configit-rule-1"]);
        var result = FactEvidence([source, target]) with
        {
            Facts = facts,
            AuthoritativeEntityIds = ["WT-PART-1", "configit-rule-1"],
            WindchillConfigitRelationshipMappings = [mapping],
            WindchillConfigitRelationshipResolution = resolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: result) with
        {
            WorkloadPlan = ConfigitWorkload(),
            WindchillConfigitRelationshipMappings = [mapping],
            WindchillConfigitRelationshipResolution = resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Empty(package.WindchillConfigitRelationshipMappings);
        Assert.Null(package.WindchillConfigitRelationshipResolution);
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
    public void Compile_DoesNotPromoteAssumedConfigitCandidatesWithMappingEvidence()
    {
        var source = CodebeamerFact(
            "windchill-number",
            "windchill",
            "WT-PART-1",
            "windchill.part.number",
            "properties.number",
            "P-100",
            "windchill-number-evidence",
            "windchill-number-citation");
        var target = CodebeamerFact(
            "configit-identity",
            "configit",
            "configit-rule-1",
            "configit.rule.identity",
            "properties.partNumber",
            "P-100",
            "configit-identity-evidence",
            "configit-identity-citation");
        var resolution = ConfigitResolution("assumed", ["configit-rule-1"]);
        var mapping = ConfigitMapping(source, target, "candidate-map");
        var result = FactEvidence([source, target]) with
        {
            AuthoritativeEntityIds = ["WT-PART-1", "configit-rule-1"],
            WindchillConfigitRelationshipMappings = [mapping],
            WindchillConfigitRelationshipResolution = resolution
        };
        var input = Input(
            Evidence() with { Relationships = [], Paths = [], Chains = [] },
            factEvidence: result) with
        {
            WorkloadPlan = ConfigitWorkload(),
            WindchillConfigitRelationshipMappings = [mapping],
            WindchillConfigitRelationshipResolution = resolution
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Equal("assumed", package.WindchillConfigitRelationshipResolution?.ResolutionState);
        Assert.Empty(package.WindchillConfigitRelationshipMappings);
        Assert.Empty(package.WindchillConfigitRelationshipContext?.Mappings ?? []);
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

        var compiled = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(compiled.Package);

        Assert.Contains(package.EngineeringFacts, fact => fact.FactId == "windchill-number");
        Assert.Equal("unresolved", package.WindchillConfigitRelationshipContext?.Resolution.ResolutionState);
        Assert.Empty(package.WindchillConfigitRelationshipContext?.Facts ?? []);
    }

    [Fact]
    public void Compile_SatisfiesMaterialIdentityFromSelectedRelationshipTargetWithoutFactRow()

    {
        var input = RelationshipQuestionInput(
            ["sap.material.material-number"],
            [],
            RelationshipResultWithoutFacts(["MAT-1"], "no-fact", "not-ambiguous"));

        var result = new ContextCompiler().Compile(input);

        Assert.True(result.NarrowWorkloadSatisfied);
        Assert.Empty(Assert.IsType<ContextPackage>(result.Package).EngineeringFacts);
        Assert.Equal("MAT-1", Assert.Single(
            Assert.IsType<ContextPackage>(result.Package).RelationshipResults.Single().Targets).CanonicalId);
    }

    [Fact]
    public void Compile_SatisfiesRelationshipOnlyMaterialQuestionFromSelectedEnvelopeWithoutFactRow()
    {
        var relationshipResult = RelationshipResultWithoutFacts(["MAT-1"], "no-fact", "not-ambiguous") with
        {
            Targets =
            [
                new RelationshipEntityReference("SAP", "material", "MAT-1", "MAT-NATIVE-1")
            ]
        };
        var input = RelationshipOnlyQuestionInput(relationshipResult, []);

        var result = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.True(result.NarrowWorkloadSatisfied);
        var target = Assert.Single(package.RelationshipResults).Targets.Single();
        Assert.Equal("MAT-1", target.CanonicalId);
        Assert.Equal("MAT-NATIVE-1", target.NativeId);
        Assert.Contains(
            "evidence-1",
            Assert.Single(package.RelationshipResults).Relationship.PolicyEvidenceIds);
    }

    [Fact]
    public void Compile_SatisfiesMaterialAndBlockedStockOutputsFromTheSameOwnedObservation()
    {
        var blockedStock = BlockedStockFact("owned-stock", "STOCK-1", 0m) with
        {
            Dimensions = [Dimension("plant", "1001"), Dimension("unit", "EA")]
        };
        var input = RelationshipQuestionInput(
            [
                "sap.material.material-number",
                "sap.stock.blocked",
                "sap.stock.plant",
                "sap.stock.value",
                "sap.stock.unit"
            ],
            [blockedStock],
            RelationshipResult(blockedStock, "MAT-1"));

        var result = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.True(result.NarrowWorkloadSatisfied);
        Assert.Equal("MAT-1", Assert.Single(package.RelationshipResults).Targets.Single().CanonicalId);
        var reference = Assert.Single(Assert.Single(package.RelationshipResults).RetrievedFactIds);
        Assert.Equal("MAT-1", reference.MaterialEntityId);
        Assert.Equal("STOCK-1", reference.OwnerEntityId);
        Assert.Equal("STOCK-1", reference.StockMetricEntityId);
        Assert.Equal(0m, package.EngineeringFacts.Single().ExactSourceValue.GetDecimal());
        Assert.Equal(
            ["1001", "EA"],
            package.EngineeringFacts.Single().Dimensions
                .Select(dimension => dimension.ExactValue.GetString())
                .Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Compile_AcceptsFallbackStockBoundToTheResolvedMaterialNativeIdWithoutCitations()
    {
        const string materialId = "MAT-1";
        const string materialNativeId = "MAT-NATIVE-1";
        const string stockNativeId = $"{materialNativeId}:Blocked stock";
        var fallbackStock = SapBlockedFact("fallback-stock", "sap:stock-metric:blocked-stock");
        fallbackStock = fallbackStock with
        {
            ExactSourceValue = JsonDocument.Parse("0").RootElement.Clone(),
            Freshness = EngineeringFactFreshness.Current,
            DerivationStatus = EngineeringFactDerivationStatus.Fallback,
            EvidenceIds = [],
            CitationIds = [],
            CitationEligible = false,
            SourceNativeId = stockNativeId,
            Provenance = fallbackStock.Provenance with
            {
                NativeId = stockNativeId
            }
        };
        var catalog = Lattice.AI.Runtime.Relationships.WindchillSapRelationshipCatalogProvider.GetRequired();
        var rule = catalog.Rules.Single(candidate => candidate.RuleId == "WC_SAP_PART_MATERIAL");
        var resolution = new RelationshipResolutionResult(
            "1.0",
            "resolved",
            new RelationshipEntityReference("Windchill", "part", "part-1", "WT-PART-1"),
            new RelationshipResolutionMetadata(
                rule.RelationshipKind,
                rule.Direction,
                rule.RuleId,
                catalog.Version,
                rule.RelationshipBasis!),
            [new RelationshipEntityReference("SAP", "material", materialId, materialNativeId)],
            new RelationshipRecordResolution(
                "approved-project-assumption",
                [materialId],
                [],
                null,
                [],
                "not-ambiguous",
                catalog.Version),
            new RelationshipResolutionBinding(
                "investigation-1",
                1,
                "source-v1",
                "ontology-v1",
                "decision-1",
                "request-1",
                "trace-1"));
        var input = Input(
            Evidence(),
            factEvidence: FactEvidence([fallbackStock])) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["sap.stock.blocked"],
                ["Windchill", "SAP"],
                [],
                [],
                false),
            RelationshipResolution = resolution
        };

        var result = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.Equal(CompilationDisposition.Ready, result.Disposition);
        Assert.True(result.NarrowWorkloadSatisfied);
        Assert.NotNull(package.RelationshipResolution);
        Assert.Equal("fallback-stock", Assert.Single(package.EngineeringFacts).FactId);
        Assert.Empty(package.EngineeringFacts.Single().CitationIds);
    }

    [Fact]
    public void Compile_RejectsFallbackStockWhoseNativeIdDoesNotBelongToTheResolvedMaterial()
    {
        var fallbackStock = SapBlockedFact("fallback-stock", "sap:stock-metric:blocked-stock");
        fallbackStock = fallbackStock with
        {
            DerivationStatus = EngineeringFactDerivationStatus.Fallback,
            EvidenceIds = [],
            CitationIds = [],
            CitationEligible = false,
            SourceNativeId = "OTHER-MATERIAL:Blocked stock",
            Provenance = fallbackStock.Provenance with
            {
                NativeId = "OTHER-MATERIAL:Blocked stock"
            }
        };
        var catalog = Lattice.AI.Runtime.Relationships.WindchillSapRelationshipCatalogProvider.GetRequired();
        var rule = catalog.Rules.Single(candidate => candidate.RuleId == "WC_SAP_PART_MATERIAL");
        var resolution = new RelationshipResolutionResult(
            "1.0",
            "resolved",
            new RelationshipEntityReference("Windchill", "part", "part-1", "WT-PART-1"),
            new RelationshipResolutionMetadata(
                rule.RelationshipKind,
                rule.Direction,
                rule.RuleId,
                catalog.Version,
                rule.RelationshipBasis!),
            [new RelationshipEntityReference("SAP", "material", "MAT-1", "MAT-NATIVE-1")],
            new RelationshipRecordResolution(
                "approved-project-assumption",
                ["MAT-1"],
                [],
                null,
                [],
                "not-ambiguous",
                catalog.Version),
            new RelationshipResolutionBinding(
                "investigation-1",
                1,
                "source-v1",
                "ontology-v1",
                "decision-1",
                "request-1",
                "trace-1"));
        var input = Input(
            Evidence(),
            factEvidence: FactEvidence([fallbackStock])) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["sap.stock.blocked"],
                ["Windchill", "SAP"],
                [],
                [],
                false),
            RelationshipResolution = resolution
        };

        var result = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.Empty(package.EngineeringFacts);
        Assert.Contains(package.Omissions, omission =>
            omission.Kind == ContextOmissionKind.EngineeringFact &&
            omission.Reason.Contains("evidence IDs are missing or invalid", StringComparison.Ordinal));
    }

    [Fact]
    public void Compile_TreatsExactZeroAsPresentAndRequiresPlantAndUnitOnTheSameStockFact()
    {
        var blockedStock = BlockedStockFact("owned-stock", "STOCK-1", 0m) with
        {
            Dimensions = [Dimension("plant", "1001"), Dimension("unit", "EA")]
        };
        var requestedFields = new[]
        {
            "sap.material.material-number",
            "sap.stock.blocked",
            "sap.stock.plant",
            "sap.stock.value",
            "sap.stock.unit"
        };

        var complete = new ContextCompiler().Compile(RelationshipQuestionInput(
            requestedFields,
            [blockedStock],
            RelationshipResult(blockedStock, "MAT-1")));
        var missingPlantFact = blockedStock with
        {
            Dimensions = [Dimension("unit", "EA")]
        };
        var missingPlant = new ContextCompiler().Compile(RelationshipQuestionInput(
            requestedFields,
            [missingPlantFact],
            RelationshipResult(missingPlantFact, "MAT-1")));
        var missingUnitFact = blockedStock with
        {
            Dimensions = [Dimension("plant", "1001")]
        };
        var missingUnit = new ContextCompiler().Compile(RelationshipQuestionInput(
            requestedFields,
            [missingUnitFact],
            RelationshipResult(missingUnitFact, "MAT-1")));
        var missingValueFact = blockedStock with
        {
            ExactSourceValue = JsonDocument.Parse("null").RootElement.Clone()
        };
        var missingValue = new ContextCompiler().Compile(RelationshipQuestionInput(
            requestedFields,
            [missingValueFact],
            RelationshipResult(missingValueFact, "MAT-1")));

        Assert.True(complete.NarrowWorkloadSatisfied);
        Assert.False(missingPlant.NarrowWorkloadSatisfied);
        Assert.False(missingUnit.NarrowWorkloadSatisfied);
        Assert.False(missingValue.NarrowWorkloadSatisfied);
    }

    [Fact]
    public void Compile_DoesNotSatisfyBlockedStockFromAnUnselectedMaterial()
    {
        var otherMaterialStock = BlockedStockFact("other-stock", "STOCK-2", 7m) with
        {
            Dimensions = [Dimension("plant", "1001"), Dimension("unit", "EA")]
        };
        var input = RelationshipQuestionInput(
            ["sap.stock.blocked", "sap.stock.plant", "sap.stock.unit"],
            [otherMaterialStock],
            RelationshipResultWithoutFacts(["MAT-1"], "no-fact", "not-ambiguous"));

        var result = new ContextCompiler().Compile(input);

        Assert.False(result.NarrowWorkloadSatisfied);
    }

    [Fact]
    public void Compile_DoesNotSatisfyRelationshipOnlyMaterialQuestionWithoutSelectedTargetEvenIfStockExists()
    {
        var stock = BlockedStockFact("other-stock", "STOCK-2", 7m);
        var input = RelationshipOnlyQuestionInput(
            RelationshipResultWithoutFacts([], "no-fact", "not-ambiguous"),
            [stock]);

        var result = new ContextCompiler().Compile(input);

        Assert.False(result.NarrowWorkloadSatisfied);
    }

    [Fact]
    public void Compile_DoesNotSatisfyMaterialIdentityFromAmbiguousRelationshipTargets()
    {
        var ambiguous = RelationshipResultWithoutFacts([], "ambiguous", "ambiguous") with
        {
            RecordResolution = new RelationshipRecordResolution(
                "exact-identity-field",
                [],
                [],
                null,
                [
                    new RelationshipResolutionCandidate("MAT-1", 0.9, null, ["evidence-1"], "ambiguous"),
                    new RelationshipResolutionCandidate("MAT-2", 0.9, null, ["evidence-1"], "ambiguous")
                ],
                "ambiguous",
                "windchill-sap-v2"),
            Completeness = new RelationshipResultCompleteness(
                "ambiguous",
                0,
                0,
                0,
                0,
                false,
                "multiple selected candidates")
        };
        var input = RelationshipQuestionInput(
            ["sap.material.material-number"],
            [],
            ambiguous);

        var result = new ContextCompiler().Compile(input);

        Assert.False(result.NarrowWorkloadSatisfied);
        var package = Assert.IsType<ContextPackage>(result.Package);
        Assert.Empty(package.RelationshipResults.Single().Targets);
        Assert.Empty(package.RelationshipResults.Single().RecordResolution.SelectedTargetIds);
    }

    [Theory]
    [InlineData("snapshot")]
    [InlineData("authorization")]
    public void Compile_DoesNotSatisfyRelationshipOutputsWhenEnvelopeBindingDoesNotMatch(string mismatch)
    {
        var stock = BlockedStockFact("owned-stock", "STOCK-1", 0m) with
        {
            Dimensions = [Dimension("plant", "1001"), Dimension("unit", "EA")]
        };
        var envelope = RelationshipResult(stock, "MAT-1");
        envelope = mismatch switch
        {
            "snapshot" => envelope with
            {
                Traversal = envelope.Traversal with { SnapshotRevision = 2 }
            },
            "authorization" => envelope with
            {
                Traversal = envelope.Traversal with { AuthorizationDecisionId = "decision-other" }
            },
            _ => throw new ArgumentOutOfRangeException(nameof(mismatch))
        };
        var input = RelationshipQuestionInput(
            ["sap.material.material-number", "sap.stock.blocked"],
            [stock],
            envelope);

        var result = new ContextCompiler().Compile(input);

        Assert.False(result.NarrowWorkloadSatisfied);
        Assert.Empty(Assert.IsType<ContextPackage>(result.Package).RelationshipResults);
    }

    [Fact]
    public void Compile_RequiresResolvedRelationshipWhenTheWorkloadNeedsOne()
    {
        var input = Input(
            Evidence(),
            factEvidence: FactEvidence([SapBlockedFact("stock-one", "STOCK-1")])) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["sap.stock.blocked"],
                ["Windchill", "SAP"],
                [],
                [],
                false)
            {
                RequiresRelationshipTraversal = true
            }
        };

        var result = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.False(result.NarrowWorkloadSatisfied);
        Assert.Empty(package.RelationshipTraversals);
        Assert.Single(package.EngineeringFacts);
    }

    [Fact]
    public void Compile_PreservesAResolvedRelationshipOnlyWorkload()
    {
        var input = Input(
            Evidence(),
            factEvidence: FactEvidence([]) with
            {
                RelationshipTraversals =
                [
                    RelationshipTraversal() with
                    {
                        SourceEvidenceIds = ["evidence-1"]
                    }
                ],
                RelationshipResults =
                [
                    RelationshipResultWithoutFacts(["MAT-1"], "no-fact", "not-ambiguous")
                ]
            }) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.RelationshipExplanation],
                [],
                ["Windchill", "SAP"],
                [],
                [],
                false)
            {
                RequiresRelationshipTraversal = true
            }
        };

        var result = new ContextCompiler().Compile(input);
        var package = Assert.IsType<ContextPackage>(result.Package);

        Assert.Equal(CompilationDisposition.Ready, result.Disposition);
        Assert.True(result.NarrowWorkloadSatisfied);
        Assert.Empty(package.Claims);
        Assert.Empty(package.EngineeringFacts);
        Assert.Equal("resolved", Assert.Single(package.RelationshipTraversals).ResolutionStatus);
    }

    [Fact]
    public void Compile_DoesNotSatisfyWindchillSapRelationshipWorkloadFromTraversalAlone()
    {
        var input = Input(
            Evidence(),
            factEvidence: FactEvidence([]) with
            {
                RelationshipTraversals = [RelationshipTraversal()]
            }) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.RelationshipExplanation],
                [],
                ["Windchill", "SAP"],
                [],
                [],
                false)
            {
                RequiresRelationshipTraversal = true
            }
        };

        var result = new ContextCompiler().Compile(input);

        Assert.False(result.NarrowWorkloadSatisfied);
    }

    [Fact]
    public void Compile_BindsRelationshipTraversalsAndGroupsOnlyRequestedSapFactsByTarget()
    {
        var targetOneFact = SapBlockedFact("stock-one", "STOCK-1");
        var targetTwoFact = SapBlockedFact("stock-two", "STOCK-2");
        var unrelatedField = targetOneFact with
        {
            FactId = "material-number",
            FieldId = "sap.material.material-number",
            SourceFieldName = "Material number",
            EvidenceIds = ["evidence-material-number"],
            CitationIds = ["material-number-citation"]
        };
        var traversal = RelationshipTraversal() with
        {
            TargetEntityIds = ["MAT-1", "MAT-2"],
            SourceEvidenceIds = ["evidence-stock-one", "evidence-stock-two"],
            RequestedFieldIds = ["sap.stock.blocked", "sap.material.material-number"],
            TargetFacts =
            [
                new WindchillSapRelationshipTargetFacts
                {
                    EntityId = "MAT-1",
                    RelatedFactEntityIds = ["STOCK-1"]
                },
                new WindchillSapRelationshipTargetFacts
                {
                    EntityId = "MAT-2",
                    RelatedFactEntityIds = ["STOCK-2"]
                }
            ]
        };
        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var retrieval = FactEvidence([targetOneFact, targetTwoFact, unrelatedField]) with
        {
            RelationshipTraversals = [traversal]
        };
        var deserializedRetrieval = Assert.IsType<FactEvidenceRetrievalResult>(
            JsonSerializer.Deserialize<FactEvidenceRetrievalResult>(
                JsonSerializer.Serialize(retrieval, jsonOptions),
                jsonOptions));
        var input = Input(
            Evidence(),
            factEvidence: deserializedRetrieval) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["sap.stock.blocked"],
                ["Windchill", "SAP"],
                [],
                [],
                false)
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);
        var result = Assert.Single(package.RelationshipTraversals);

        Assert.Equal(1, result.SnapshotRevision);
        Assert.Equal("decision-1", result.AuthorizationDecisionId);
        Assert.Equal(88, result.ResolutionDurationMs);
        Assert.Equal(["sap.stock.blocked"], result.RequestedFieldIds);
        Assert.Equal(["MAT-1", "MAT-2"], result.TargetFacts.Select(target => target.EntityId));
        Assert.Equal(["STOCK-1"], result.TargetFacts[0].RelatedFactEntityIds);
        Assert.Equal(["STOCK-2"], result.TargetFacts[1].RelatedFactEntityIds);
        Assert.Equal(["stock-one"], result.TargetFacts[0].Facts.Select(fact => fact.FactId));
        Assert.Equal(["citation-stock-one"], result.TargetFacts[0].Facts.Single().CitationIds);
        Assert.Equal(["stock-two"], result.TargetFacts[1].Facts.Select(fact => fact.FactId));
        Assert.Equal(
            package.RelationshipTraversals,
            Assert.IsType<WindchillSapRelationshipContextBlock>(package.RelationshipContext).RelationshipTraversals);
        Assert.DoesNotContain(
            result.TargetFacts.SelectMany(target => target.Facts),
            fact => fact.FieldId == "sap.material.material-number");
    }

    [Fact]
    public void Compile_CarriesOnlyFactBoundRelationshipResultsAndIncludesThemInPackageIdentity()
    {
        var fact = SapBlockedFact("relationship-fact", "STOCK-1");
        var relationshipResult = RelationshipResult(fact, "MAT-1");
        var input = Input(
            Evidence(),
            factEvidence: FactEvidence([fact]) with
            {
                RelationshipResults = [relationshipResult]
            }) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["sap.stock.blocked"],
                ["Windchill", "SAP"],
                [],
                [],
                false)
        };

        var compiler = new ContextCompiler();
        var package = Assert.IsType<ContextPackage>(compiler.Compile(input).Package);
        var changedResult = relationshipResult with
        {
            RecordResolution = relationshipResult.RecordResolution with
            {
                Score = 0.95,
                Candidates =
                [
                    relationshipResult.RecordResolution.Candidates[0] with { Score = 0.95 }
                ]
            }
        };
        var changedPackage = Assert.IsType<ContextPackage>(compiler.Compile(input with
        {
            FactEvidence = input.FactEvidence! with { RelationshipResults = [changedResult] }
        }).Package);

        Assert.Equal(relationshipResult, Assert.Single(package.RelationshipResults));
        Assert.Equal(
            package.RelationshipResults,
            Assert.IsType<WindchillSapRelationshipContextBlock>(package.RelationshipContext).RelationshipResults);
        Assert.NotEqual(package.PackageId, changedPackage.PackageId);
    }

    [Theory]
    [InlineData("investigation")]
    [InlineData("snapshot")]
    [InlineData("authorization")]
    public void Compile_DropsRelationshipResultsNotBoundToTheFactEvidenceResult(string mismatch)
    {
        var fact = SapBlockedFact("relationship-fact", "STOCK-1");
        var result = RelationshipResult(fact, "MAT-1");
        result = mismatch switch
        {
            "investigation" => result with
            {
                Traversal = result.Traversal with { InvestigationId = "investigation-other" }
            },
            "snapshot" => result with
            {
                Traversal = result.Traversal with { SnapshotRevision = 2 }
            },
            "authorization" => result with
            {
                Traversal = result.Traversal with { AuthorizationDecisionId = "decision-other" }
            },
            _ => throw new ArgumentOutOfRangeException(nameof(mismatch))
        };
        var input = Input(
            Evidence(),
            factEvidence: FactEvidence([fact]) with
            {
                RelationshipResults = [result]
            }) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["sap.stock.blocked"],
                ["Windchill", "SAP"],
                [],
                [],
                false)
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Empty(package.RelationshipResults);
        Assert.Empty(Assert.IsType<WindchillSapRelationshipContextBlock>(package.RelationshipContext)
            .RelationshipResults);
    }

    [Fact]
    public void Compile_DropsRelationshipTraversalsWhenOuterFactRetrievalBindingIsRejected()
    {
        var input = Input(
            Evidence(),
            factEvidence: FactEvidence([]) with
            {
                AuthorizationDecisionId = "decision-other",
                RelationshipTraversals = [RelationshipTraversal()]
            }) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                ["sap.stock.blocked"],
                ["Windchill", "SAP"],
                [],
                [],
                false)
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);

        Assert.Empty(package.RelationshipTraversals);
        Assert.Empty(Assert.IsType<WindchillSapRelationshipContextBlock>(package.RelationshipContext)
            .RelationshipTraversals);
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
            factEvidence: FactEvidence([
                Fact() with { FieldId = "windchill.part.weight" },
                SapStockFact("sap-stock")
            ]),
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

    private static WindchillCodebeamerRelationshipMappingEvidence CodebeamerMapping(
        EngineeringFactEvidence source,
        EngineeringFactEvidence target,
        string mappingId)
    {
        var evidenceIds = source.EvidenceIds.Concat(target.EvidenceIds).Distinct(StringComparer.Ordinal).ToArray();
        var citationIds = source.CitationIds.Concat(target.CitationIds).Distinct(StringComparer.Ordinal).ToArray();
        return new WindchillCodebeamerRelationshipMappingEvidence(
            mappingId,
            "WC_CODEBEAMER_PART_REQUIREMENT",
            "ENGINEERING_PART_GOVERNED_BY_REQUIREMENT",
            "windchill",
            source.SourceEntityId,
            "codebeamer",
            target.SourceEntityId,
            "approved-field-wiring",
            source.SourceFieldName,
            target.SourceFieldName,
            JsonSerializer.Deserialize<string>(source.ExactSourceValue.GetRawText())!,
            JsonSerializer.Deserialize<string>(target.ExactSourceValue.GetRawText())!,
            source.EvidenceIds,
            target.EvidenceIds,
            source.CitationIds,
            target.CitationIds,
            evidenceIds,
            citationIds,
            "windchill-codebeamer-v2",
            "windchill-codebeamer-relationship-resolver-v2");
    }

    private static WindchillConfigitRelationshipMappingEvidence ConfigitMapping(
        EngineeringFactEvidence source,
        EngineeringFactEvidence target,
        string mappingId)
    {
        var evidenceIds = source.EvidenceIds.Concat(target.EvidenceIds).Distinct(StringComparer.Ordinal).ToArray();
        var citationIds = source.CitationIds.Concat(target.CitationIds).Distinct(StringComparer.Ordinal).ToArray();
        return new WindchillConfigitRelationshipMappingEvidence(
            mappingId,
            "WC_CONFIGIT_PART_FACT_SCOPE",
            "ENGINEERING_PART_CONFIGURED_BY_WORK_ITEM",
            "windchill",
            source.SourceEntityId,
            "configit",
            target.SourceEntityId,
            "approved-field-wiring",
            source.SourceFieldName,
            target.SourceFieldName,
            JsonSerializer.Deserialize<string>(source.ExactSourceValue.GetRawText())!,
            JsonSerializer.Deserialize<string>(target.ExactSourceValue.GetRawText())!,
            source.EvidenceIds,
            target.EvidenceIds,
            source.CitationIds,
            target.CitationIds,
            evidenceIds,
            citationIds,
            "windchill-configit-v1",
            "windchill-configit-relationship-resolver-v1");
    }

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

    private static EngineeringFactEvidence SapBlockedFact(string factId, string entityId)
    {
        var fact = SapStockFact(factId);
        return fact with
        {
            SourceEntityId = entityId,
            SourceNativeId = entityId,
            FieldId = "sap.stock.blocked",
            SourceFieldName = "Blocked stock",
            Provenance = fact.Provenance with { NativeId = entityId }
        };
    }

    private static WindchillSapRelationshipTraversalEvidence RelationshipTraversal() =>
        new()
        {
            RuleId = "WC_SAP_PART_MATERIAL",
            RelationshipType = "REPRESENTS_SAME_PRODUCT",
            RelationshipBasis = "approved-project-assumption",
            ResolutionStatus = "resolved",
            ResolutionMethod = "material-number",
            ResolutionScore = 0.91,
            ResolutionDurationMs = 88,
            AmbiguityStatus = "none",
            SourceApplication = "Windchill",
            SourceEntityType = "part",
            SourceEntityId = "part-1",
            TargetApplication = "SAP",
            TargetEntityType = "material",
            TargetEntityIds = ["MAT-1"],
            SourceEvidenceIds = [],
            RequestedFieldIds = ["sap.stock.blocked"]
        };

    private static RelationshipResultEnvelope RelationshipResult(
        EngineeringFactEvidence fact,
        string materialEntityId) =>
        new(
            new RelationshipEntityReference("Windchill", "part", "part-1", "WT-PART-1"),
            new RelationshipResultMetadata(
                "REPRESENTS_SAME_PRODUCT",
                "windchill-to-sap",
                "WC_SAP_PART_MATERIAL",
                "windchill-sap-v2",
                "approved-project-assumption",
                fact.EvidenceIds),
            [new RelationshipEntityReference("SAP", "material", materialEntityId, "MAT-NATIVE-1")],
            new RelationshipRecordResolution(
                "exact-identity-field",
                [materialEntityId],
                [new RelationshipIdentityFieldPair("esiMaterialNumber", "materialNumber")],
                0.91,
                [
                    new RelationshipResolutionCandidate(
                        materialEntityId,
                        0.91,
                        new RelationshipIdentityFieldPair("esiMaterialNumber", "materialNumber"),
                        fact.EvidenceIds,
                        "selected")
                ],
                "not-ambiguous",
                "windchill-sap-v2"),
            new RelationshipTraversal(
                "part-material-stock-v1",
                [
                    new RelationshipStructuralEdgeReference(
                        "edge-part-material",
                        "part-1",
                        materialEntityId,
                        "REPRESENTS_SAME_PRODUCT",
                        fact.EvidenceIds),
                    new RelationshipStructuralEdgeReference(
                        "edge-material-stock",
                        materialEntityId,
                        fact.SourceEntityId,
                        "HAS_STOCK_METRIC",
                        fact.EvidenceIds)
                ],
                [fact.SourceEntityId],
                "investigation-1",
                1,
                "decision-1"),
            [
                new RelationshipRetrievedFactReference(
                    fact.FactId,
                    fact.SourceEntityId,
                    fact.FieldId,
                    materialEntityId,
                    fact.SourceEntityId)
            ],
            new RelationshipResultCompleteness("complete", 1, 1, 1, 1, false),
            1.25);

    private static ContextCompilationInput RelationshipQuestionInput(
        IReadOnlyList<string> requestedFields,
        IReadOnlyList<EngineeringFactEvidence> facts,
        RelationshipResultEnvelope relationshipResult)
    {
        var result = Input(
            Evidence(),
            factEvidence: FactEvidence(facts) with
            {
                RelationshipResults = [relationshipResult],
                RelationshipTraversals =
                [
                    RelationshipTraversal() with
                    {
                        ResolutionStatus = relationshipResult.RecordResolution.AmbiguityStatus == "ambiguous"
                            ? "ambiguous"
                            : "resolved",
                        TargetEntityIds = relationshipResult.Targets
                            .Select(target => target.CanonicalId)
                            .ToArray(),
                        SourceEvidenceIds = ["evidence-1"],
                        RequestedFieldIds = requestedFields
                    }
                ]
            }) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.ExactStructuredFact],
                requestedFields,
                ["Windchill", "SAP"],
                [],
                [],
                false)
            {
                RequiresRelationshipTraversal = true
            }
        };
        return result;
    }

    private static ContextCompilationInput RelationshipOnlyQuestionInput(
        RelationshipResultEnvelope relationshipResult,
        IReadOnlyList<EngineeringFactEvidence> facts)
    {
        var retrieval = FactEvidence(facts) with
        {
            RelationshipResults = [relationshipResult],
            RelationshipTraversals =
            [
                RelationshipTraversal() with
                {
                    ResolutionStatus = relationshipResult.RecordResolution.AmbiguityStatus == "ambiguous"
                        ? "ambiguous"
                        : "resolved",
                    TargetEntityIds = relationshipResult.Targets
                        .Select(target => target.CanonicalId)
                        .ToArray(),
                    SourceEvidenceIds = ["evidence-1"],
                    RequestedFieldIds = []
                }
            ]
        };
        return Input(Evidence(), factEvidence: retrieval) with
        {
            WorkloadPlan = new QuestionWorkloadPlan(
                [QuestionWorkloadCategory.RelationshipExplanation],
                [],
                ["Windchill", "SAP"],
                [],
                [],
                false)
            {
                RequiresRelationshipTraversal = true
            }
        };
    }

    private static EngineeringFactEvidence BlockedStockFact(
        string factId,
        string stockEntityId,
        decimal value)
    {
        var fact = SapBlockedFact(factId, stockEntityId);
        return fact with
        {
            ExactSourceValue = JsonDocument.Parse(value.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .RootElement.Clone(),
            SubjectId = "part-1",
            Provenance = fact.Provenance with { NativeId = stockEntityId },
            SourceNativeId = stockEntityId
        };
    }

    private static RelationshipResultEnvelope RelationshipResultWithoutFacts(
        IReadOnlyList<string> targetIds,
        string completenessStatus,
        string ambiguityStatus)
    {
        var selectedTargetIds = completenessStatus == "ambiguous" ? [] : targetIds;
        var targets = selectedTargetIds
            .Select(targetId => new RelationshipEntityReference("SAP", "material", targetId, targetId))
            .ToArray();
        return new RelationshipResultEnvelope(
            new RelationshipEntityReference("Windchill", "part", "part-1", "WT-PART-1"),
            new RelationshipResultMetadata(
                "REPRESENTS_SAME_PRODUCT",
                "windchill-to-sap",
                "WC_SAP_PART_MATERIAL",
                "windchill-sap-v2",
                "approved-project-assumption",
                ["evidence-1"]),
            targets,
            new RelationshipRecordResolution(
                "exact-identity-field",
                selectedTargetIds,
                [new RelationshipIdentityFieldPair("esiMaterialNumber", "materialNumber")],
                0.91,
                selectedTargetIds
                    .Select(targetId => new RelationshipResolutionCandidate(
                        targetId,
                        0.91,
                        new RelationshipIdentityFieldPair("esiMaterialNumber", "materialNumber"),
                        ["evidence-1"],
                        "selected"))
                    .ToArray(),
                ambiguityStatus,
                "windchill-sap-v2"),
            new RelationshipTraversal(
                "part-material-stock-v1",
                selectedTargetIds
                    .Select(targetId => new RelationshipStructuralEdgeReference(
                        $"edge-{targetId}",
                        "part-1",
                        targetId,
                        "REPRESENTS_SAME_PRODUCT",
                        ["evidence-1"]))
                    .ToArray(),
                [],
                "investigation-1",
                1,
                "decision-1"),
            [],
            new RelationshipResultCompleteness(
                completenessStatus,
                selectedTargetIds.Count,
                targets.Length,
                0,
                0,
                false,
                completenessStatus == "no-fact" ? "No requested fact rows." : null),
            1.25);
    }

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
