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
