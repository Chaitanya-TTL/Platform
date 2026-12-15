using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.QuestionUnderstanding;
using Lattice.AI.Runtime.ScopePlanning;
using Lattice.AI.Runtime.Contracts.Authorization;
using Lattice.AI.Runtime.Contracts.Scope;
using Lattice.AI.Runtime.Contracts.FactEvidence;
using Lattice.AI.Runtime.Contracts.Conversation;

namespace Lattice.AI.Runtime.Tests.QuestionUnderstanding;

public sealed class QuestionPlanningTests
{
    private readonly QuestionInterpreter _interpreter = new();

    [Fact]
    public void Interpret_ExtractsOnlyAnExplicitEntityIdentifier()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", "What is impacted if Requirement R-123 changes?"),
            RequestContext());

        Assert.Equal(ImpactQuestionType.EngineeringImpact, result.Type);
        Assert.Equal("R-123", result.CandidateEntityId);
        Assert.Empty(result.ClarificationReasons);
    }

    [Fact]
    public void Interpret_RequiresAnActiveInvestigationButAllowsInvestigationWideQuestions()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(" ", "What is affected?"),
            RequestContext());

        Assert.Null(result.CandidateEntityId);
        Assert.Contains(result.ClarificationReasons, reason => reason.Contains("active investigation"));
        Assert.DoesNotContain(result.ClarificationReasons, reason => reason.Contains("explicit requirement"));
    }

    [Fact]
    public void Interpret_ClarifiesWhenQuestionContainsMultiplePossibleSubjects()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", "What impacts R-123 or REQ-987?"),
            RequestContext());

        Assert.Null(result.CandidateEntityId);
        Assert.Contains(result.ClarificationReasons, reason => reason.Contains("multiple possible"));
    }

    [Fact]
    public void Plan_UsesBoundedImpactScopeOnlyAfterExplicitResolution()
    {
        var scope = new ScopePlanner().Plan(
            new QuestionInterpretation(
                ImpactQuestionType.EngineeringImpact,
                "What changes if ABC-123 is revised?",
                null,
                "ABC-123",
                null,
                Array.Empty<string>()),
            new ResolvedEntity("windchill", "Part", "part-123", "Part"),
            new AuthorizationScope("tenant-1", "subject-1", "policy-1", "decision-1",
                new HashSet<string> { "investigation:read-impact-evidence" },
                DateTimeOffset.UtcNow.AddMinutes(1)),
            RequestContext());

        Assert.Equal(ScopePlanningDisposition.Ready, scope.Disposition);
        Assert.Equal(3, scope.Scope?.MaxHops);
    }

    [Theory]
    [InlineData("What is the unrestricted SAP stock for this material?", "sap.stock.unrestricted", "sap")]
    [InlineData("What is the requirement title in Codebeamer?", "requirement.title", "codebeamer")]
    [InlineData("What is the enabled Configit rule?", "configit.rule.enabled", "configit")]
    [InlineData("What is the weight in Windchill?", "windchill.part.weight", "windchill")]
    public void Interpret_ResolvesExactFieldsAndApplicationsFromTheSharedRegistry(
        string question,
        string fieldId,
        string sourceApplication)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Equal([fieldId], result.WorkloadPlan.FieldIds);
        Assert.Contains(sourceApplication, result.WorkloadPlan.SourceApplications);
        Assert.Contains(QuestionWorkloadCategory.ExactStructuredFact, result.WorkloadPlan.Categories);
        Assert.Empty(result.ClarificationReasons);
    }

    [Fact]
    public void Interpret_ResolvesSapStockForAnExplicitWindchillPart()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What is the unrestricted stock for Windchill Part OR:wt.part.WTPart:1717121?"),
            RequestContext());

        Assert.Equal(["sap.stock.unrestricted"], result.WorkloadPlan.FieldIds);
        Assert.Contains("windchill", result.WorkloadPlan.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("sap", result.WorkloadPlan.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(QuestionWorkloadCategory.ExactStructuredFact, result.WorkloadPlan.Categories);
        Assert.Empty(result.ClarificationReasons);
    }

    [Fact]
    public void Interpret_DoesNotTreatPlantFilterAsASecondRequestedStockField()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What is the blocked stock for SAP material MAT7893 at plant 1001?"),
            RequestContext());

        Assert.Equal(["sap.stock.blocked"], Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan).FieldIds);
    }

    [Fact]
    public void Interpret_ResolvesPlantWhenItIsTheRequestedOutput()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What is the plant for SAP material MAT7893?"),
            RequestContext());

        Assert.Equal(["sap.stock.plant"], Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan).FieldIds);
    }

    [Fact]
    public void Interpret_ResolvesStockAndPlantWhenBothAreExplicitOutputs()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What are the blocked stock and plant for SAP material MAT7893?"),
            RequestContext());

        Assert.Equal(
            ["sap.stock.blocked", "sap.stock.plant"],
            Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan).FieldIds);
    }

    [Fact]
    public void Interpret_ResolvesAvailableSapInventoryAsUnrestrictedStock()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What is the available SAP inventory for Windchill Part 0000003874?"),
            RequestContext());

        Assert.Equal(["sap.stock.unrestricted"], result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Interpret_ExpandsStockByPlantToStockFactsAndDimensions()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Show the stock by plant for SAP Material MAT7893."),
            RequestContext());

        Assert.Contains("sap.stock.plant", result.WorkloadPlan.FieldIds);
        Assert.Contains("sap.stock.blocked", result.WorkloadPlan.FieldIds);
        Assert.Contains("sap.stock.unrestricted", result.WorkloadPlan.FieldIds);
        Assert.DoesNotContain("sap.stock.unit", result.WorkloadPlan.FieldIds);
        Assert.DoesNotContain("sap.stock.currency", result.WorkloadPlan.FieldIds);
        Assert.DoesNotContain("sap.stock.record-kind", result.WorkloadPlan.FieldIds);
    }

    [Theory]
    [InlineData("What is the latest version in Windchill?", "windchill.part.latest")]
    [InlineData("What is the latest change task in Windchill?", "windchill.change-task.latest")]
    public void Interpret_ResolvesSpecificLatestAliasesWithoutMatchingRawSourceFieldNames(
        string question,
        string fieldId)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Equal([fieldId], result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Plan_DoesNotRequestFactsForGenericLatestMentionWithoutARequestedField()
    {
        var interpretation = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Did the latest canonical grouping change make the runtime resolve the Windchill Part, locate the existing envelope, select MAT7893, and use that Material to retrieve 0 EA blocked stock at plant 1001?"),
            RequestContext());
        var scope = new ScopePlanner().Plan(
            interpretation,
            null,
            new AuthorizationScope(
                "tenant-1",
                "subject-1",
                "policy-1",
                "decision-1",
                new HashSet<string> { "investigation:read-impact-evidence" },
                DateTimeOffset.UtcNow.AddMinutes(1)),
            RequestContext());

        Assert.Empty(interpretation.WorkloadPlan.FieldIds);
        Assert.Null(scope.FactEvidencePlan);
    }

    [Fact]
    public void Interpret_ClassifiesSubjectQuestionWithoutARegisteredField()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What is the display name for Windchill Part 0000003874?"),
            RequestContext());

        Assert.Empty(result.WorkloadPlan.FieldIds);
        Assert.Contains(
            QuestionWorkloadCategory.NoRequestedFact,
            result.WorkloadPlan.Categories);
    }

    [Fact]
    public void Interpret_PlansRelationshipOnlyQuestionWithoutBroadEvidenceCategories()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "How is Windchill Part OR:wt.part.WTPart:1717121 connected to SAP Material?"),
            RequestContext());

        Assert.Contains(
            QuestionWorkloadCategory.RelationshipExplanation,
            result.WorkloadPlan.Categories);
        Assert.Empty(result.WorkloadPlan.FieldIds);
        Assert.Contains("windchill", result.WorkloadPlan.SourceApplications);
        Assert.Contains("sap", result.WorkloadPlan.SourceApplications);
        Assert.DoesNotContain(
            QuestionWorkloadCategory.ExhaustiveInvestigation,
            result.WorkloadPlan.Categories);
    }

    [Theory]
    [InlineData(
        "What SAP Material is connected to Windchill Part OR:wt.part.WTPart:1717121?",
        false)]
    [InlineData(
        "For Windchill Part OR:wt.part.WTPart:1717121, what SAP Material is connected to it, and for each plant what is the exact blocked stock value and unit?",
        true)]
    public void Plan_KeepsExactWindchillSapQuestionsOnTheNarrowFactPath(
        string question,
        bool includesStockFacts)
    {
        var interpretation = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var plan = new ScopePlanner().Plan(
            interpretation,
            new ResolvedEntity("windchill", "Part", "canonical-part-1", "Part"),
            new AuthorizationScope(
                "tenant-1",
                "subject-1",
                "policy-1",
                "decision-1",
                new HashSet<string> { "investigation:read-impact-evidence" },
                DateTimeOffset.UtcNow.AddMinutes(1)),
            RequestContext());

        Assert.Equal("OR:wt.part.WTPart:1717121", interpretation.CandidateEntityId);
        Assert.Equal("windchill", interpretation.CandidateApplication);
        Assert.Equal("Part", interpretation.CandidateEntityType);
        Assert.DoesNotContain(
            QuestionWorkloadCategory.ExhaustiveInvestigation,
            interpretation.WorkloadPlan.Categories);
        Assert.True(plan.FactEvidencePlan?.Requested);
        Assert.Equal(["canonical-part-1"], plan.FactEvidencePlan?.LinkedEntityIds);
        Assert.Equal(
            ["OR:wt.part.WTPart:1717121"],
            plan.FactEvidencePlan?.ExactIdentifiers);

        if (includesStockFacts)
        {
            Assert.Contains(
                QuestionWorkloadCategory.ExactStructuredFact,
                interpretation.WorkloadPlan.Categories);
            Assert.Equal(
                ["sap.stock.blocked", "sap.stock.plant", "sap.stock.value", "sap.stock.unit"],
                interpretation.WorkloadPlan.FieldIds);
            Assert.Contains("sap.stock.blocked", plan.FactEvidencePlan!.FieldIds);
            Assert.Contains("sap.stock.plant", plan.FactEvidencePlan.FieldIds);
            Assert.Contains("sap.stock.value", plan.FactEvidencePlan.FieldIds);
            Assert.Contains("sap.stock.unit", plan.FactEvidencePlan.FieldIds);
        }
        else
        {
            Assert.Contains(
                QuestionWorkloadCategory.RelationshipExplanation,
                interpretation.WorkloadPlan.Categories);
            Assert.Empty(plan.FactEvidencePlan!.FieldIds);
        }
    }

    [Fact]
    public void Interpret_PreservesSameApplicationCandidatesForAmbiguousAlias()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What brand code is recorded for the product under investigation?"),
            RequestContext());

        Assert.Equal(2, result.WorkloadPlan.FieldIds.Count);
        Assert.Contains("configit.product-model.code", result.WorkloadPlan.FieldIds);
        Assert.Contains("configit.work-item.brand-code", result.WorkloadPlan.FieldIds);
        Assert.Equal(["configit"], result.WorkloadPlan.SourceApplications);
        Assert.Contains(
            QuestionWorkloadCategory.ExactStructuredFact,
            result.WorkloadPlan.Categories);
        Assert.Empty(result.ClarificationReasons);
    }

    [Fact]
    public void Interpret_PlansSourcePassagesWithTheRequestedConcept()
    {
        const string question = "What does the source evidence say about dimensional requirements?";
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Contains(QuestionWorkloadCategory.SourcePassage, result.WorkloadPlan.Categories);
        Assert.Equal(["dimensional requirements"], result.WorkloadPlan.Concepts);
        Assert.Empty(result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Interpret_PlansSubjectImpactForImpactedQuestions()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What is impacted if this requirement changes?"),
            RequestContext());

        Assert.Contains(QuestionWorkloadCategory.SubjectImpact, result.WorkloadPlan.Categories);
    }

    [Fact]
    public void Interpret_PlansExhaustiveInvestigationSummaries()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Summarize everything in this investigation."),
            RequestContext());

        Assert.Contains(
            QuestionWorkloadCategory.ExhaustiveInvestigation,
            result.WorkloadPlan.Categories);
        Assert.Empty(result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Interpret_PlansAllSapFactsAsAnExhaustiveRequest()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Provide all SAP facts associated with Windchill Part OR:wt.part.WTPart:1717121?"),
            RequestContext());

        Assert.Contains(
            QuestionWorkloadCategory.ExhaustiveInvestigation,
            result.WorkloadPlan.Categories);
        Assert.Contains("sap", result.WorkloadPlan.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Empty(result.WorkloadPlan.FieldIds);
        Assert.Equal("OR:wt.part.WTPart:1717121", result.CandidateEntityId);
    }

    [Theory]
    [InlineData(".")]
    [InlineData("?")]
    public void Interpret_ExcludesTrailingSentencePunctuationFromWindchillPartId(string punctuation)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                $"Provide all SAP facts for Windchill Part OR:wt.part.WTPart:1717121{punctuation}"),
            RequestContext());

        Assert.Equal("OR:wt.part.WTPart:1717121", result.CandidateEntityId);
        Assert.Equal("windchill", result.CandidateApplication);
        Assert.Equal("Part", result.CandidateEntityType);
    }

    [Fact]
    public void Interpret_PlansRelationshipSelectionQuestionsAsRelationshipExplanations()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Why was SAP Material MAT7893 selected for Windchill Part OR:wt.part.WTPart:1717121? Show the resolution method."),
            RequestContext());

        Assert.Contains(
            QuestionWorkloadCategory.RelationshipExplanation,
            result.WorkloadPlan.Categories);
        Assert.Contains("windchill", result.WorkloadPlan.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("sap", result.WorkloadPlan.SourceApplications, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Interpret_ExtractsExplicitTopicForCrossApplicationRepresentationQuestion()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "How is Steering represented across SAP, Configit, Windchill, and Codebeamer?"),
            RequestContext());

        Assert.Equal(["Steering"], result.WorkloadPlan.Concepts);
        Assert.True(result.WorkloadPlan.IsExplicitCrossApplicationTopic);
        Assert.Contains("sap", result.WorkloadPlan.SourceApplications);
        Assert.Contains("configit", result.WorkloadPlan.SourceApplications);
        Assert.Contains("windchill", result.WorkloadPlan.SourceApplications);
        Assert.Contains("codebeamer", result.WorkloadPlan.SourceApplications);
    }

    [Fact]
    public void Interpret_DoesNotExtractTopicForExhaustiveInvestigationSummary()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Summarize everything captured in this Steering investigation."),
            RequestContext());

        Assert.False(result.WorkloadPlan.IsExplicitCrossApplicationTopic);
        Assert.Empty(result.WorkloadPlan.Concepts);
    }

    [Theory]
    [InlineData(
        "What is the unrestricted SAP stock for this material?",
        QuestionWorkloadCategory.ExactStructuredFact,
        "sap.stock.unrestricted")]
    [InlineData(
        "What does the source evidence say about dimensional requirements?",
        QuestionWorkloadCategory.SourcePassage,
        "")]
    [InlineData(
        "What is impacted if this requirement changes?",
        QuestionWorkloadCategory.SubjectImpact,
        "")]
    [InlineData(
        "Summarize everything in this investigation.",
        QuestionWorkloadCategory.ExhaustiveInvestigation,
        "")]
    public void Interpret_MapsSteeringReplayQuestionsToExpectedWorkloads(
        string question,
        QuestionWorkloadCategory category,
        string expectedFieldId)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Contains(category, result.WorkloadPlan.Categories);
        Assert.Equal(
            string.IsNullOrEmpty(expectedFieldId)
                ? Array.Empty<string>()
                : new[] { expectedFieldId },
            result.WorkloadPlan.FieldIds);
        Assert.False(result.WorkloadPlan.ExplicitOnePerApplication);
    }

    [Fact]
    public void Interpret_PlansApplicationInventoryAndFollowUpCategories()
    {
        var inventory = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Which applications participated in this investigation?"),
            RequestContext());
        var followUp = QuestionWorkloadPlanner.Plan(
            "Why does that happen?",
            new ConversationTurnInterpretation(
                ConversationTurnType.FollowUpExplanation,
                [],
                ["REQ-123"],
                new ConversationFilterDelta(null, null, null, null, null),
                ConversationOutputDimension.Explanation,
                false,
                [],
                false),
            FactualFieldRegistry.Load());

        Assert.Contains(
            QuestionWorkloadCategory.ApplicationInventory,
            inventory.WorkloadPlan.Categories);
        Assert.Contains(
            QuestionWorkloadCategory.FollowUpOrClarification,
            followUp.Categories);
    }

    [Fact]
    public async Task ConversationTurnInterpreter_PreservesTheOriginalQuestionForRetrieval()
    {
        const string question = "Why does that happen?";
        var interpreted = await new ConversationTurnInterpreter().InterpretAsync(
            new ConversationTurnInput(
                question,
                "investigation-1",
                "conversation-1",
                "turn-1",
                null,
                null),
            RequestContext(),
            CancellationToken.None);

        Assert.Equal(question, interpreted.OriginalQuestion);
        Assert.Contains(
            QuestionWorkloadCategory.FollowUpOrClarification,
            interpreted.WorkloadPlan?.Categories ?? []);
    }

    [Theory]
    [InlineData("Give one concrete fact per application for SAP and Windchill.", true)]
    [InlineData("Give one concrete fact and citation for each: Windchill, Configit, Codebeamer, and SAP.", true)]
    [InlineData("Give 1 fact per application for SAP and Windchill.", true)]
    [InlineData("Give one fact per application.", false)]
    public void Interpret_EnablesOnePerApplicationOnlyForExplicitApplicationSets(
        string question,
        bool expected)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Equal(expected, result.WorkloadPlan.ExplicitOnePerApplication);
    }

    [Theory]
    [InlineData("What is an unregistered source attribute?")]
    [InlineData("What is the status?")]
    public void Interpret_BroadensUnresolvedFieldNeedsWithoutClarifying(string question)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Empty(result.WorkloadPlan.FieldIds);
        Assert.DoesNotContain(
            QuestionWorkloadCategory.ExactStructuredFact,
            result.WorkloadPlan.Categories);
        Assert.Empty(result.ClarificationReasons);
    }

    private static RuntimeRequestContext RequestContext() =>
        new("request-1", "4bf92f3577b34da6a3ce929d0e0e4736", null, null);
}
