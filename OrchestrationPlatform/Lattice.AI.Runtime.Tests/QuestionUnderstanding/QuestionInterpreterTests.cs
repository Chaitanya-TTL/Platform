using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.QuestionUnderstanding;

namespace Lattice.AI.Runtime.Tests.QuestionUnderstanding;

public sealed class QuestionInterpreterTests
{
    private readonly QuestionInterpreter _interpreter = new();

    [Theory]
    [InlineData("What is impacted if Requirement R-123 changes?")]
    [InlineData("If R-123 changes, what could be affected?")]
    [InlineData("Show the downstream impact of R-123.")]
    [InlineData("Which engineering items depend on R-123?")]
    [InlineData("Assess the impact of changing requirement R-123.")]
    public void Interpret_AcceptsExplicitEngineeringImpactQuestions(string question)
    {
        var result = Interpret(question);

        Assert.Equal(ImpactQuestionType.EngineeringImpact, result.Type);
        Assert.Equal("R-123", result.CandidateEntityId);
        Assert.Equal(question, result.OriginalQuestion);
        Assert.Empty(result.ClarificationReasons);
    }

    [Fact]
    public void Interpret_AcceptsAnExplicitReqIdentifier()
    {
        const string question = "What is impacted if Requirement REQ-123 changes?";

        var result = Interpret(question);

        Assert.Equal(ImpactQuestionType.EngineeringImpact, result.Type);
        Assert.Equal("REQ-123", result.CandidateEntityId);
        Assert.Equal(question, result.OriginalQuestion);
        Assert.Empty(result.ClarificationReasons);
    }

    [Theory]
    [InlineData(
        "What is blocked stock for the SAP Material connected to Windchill Part 0000003874?",
        "0000003874")]
    [InlineData(
        "What is blocked stock for the SAP Material connected to Windchill Part OR:wt.part.WTPart:1717121?",
        "OR:wt.part.WTPart:1717121")]
    public void Interpret_ExtractsTheExplicitWindchillPartIdentifierForCrossApplicationFacts(
        string question,
        string expectedPartId)
    {
        var result = Interpret(question);

        Assert.Equal(expectedPartId, result.CandidateEntityId);
        Assert.Equal(
            ["sap.stock.blocked", "windchill.part.identity", "sap.material.material-number"],
            result.RequestedFactFieldIds);
        Assert.Contains("sap", result.RequestedSourceApplications);
        Assert.Empty(result.ClarificationReasons);
    }

    [Theory]
    [InlineData(
        "What SAP Material is connected to Windchill Part OR:wt.part.WTPart:1717121?",
        "OR:wt.part.WTPart:1717121")]
    [InlineData(
        "What supply-chain impacts exist for OR:wt.part.WTPart:1717121?",
        "OR:wt.part.WTPart:1717121")]
    [InlineData(
        "What supply-chain impacts exist for WTPart:1717121?",
        "OR:wt.part.WTPart:1717121")]
    [InlineData(
        "For Windchill Part OR:wt.part.WTPart:1717121, what SAP Material is connected to it, and for each plant what is the exact blocked stock value and unit?",
        "OR:wt.part.WTPart:1717121")]
    public void Interpret_ExtractsApplicationAndEntityTypeForAnExplicitSourceIdentifier(
        string question,
        string expectedPartId)
    {
        var result = Interpret(question);

        Assert.Equal(expectedPartId, result.CandidateEntityId);
        Assert.Equal("Part", result.CandidateEntityType);
        Assert.Equal("windchill", result.CandidateApplication);
    }

    [Fact]
    public void Interpret_ResolvesNaturalLanguageWindchillPartRelationshipFromSubjectRepresentatives()
    {
        var result = Interpret(
            "Which SAP material is connected to the Windchill Steering part?");

        Assert.Null(result.CandidateEntityId);
        Assert.Equal("Part", result.CandidateEntityType);
        Assert.Equal("windchill", result.CandidateApplication);
        Assert.True(result.ResolveSubjectRepresentative);
        Assert.Contains("windchill", result.RequestedSourceApplications);
        Assert.Contains("sap", result.RequestedSourceApplications);
        Assert.Contains(
            QuestionWorkloadCategory.RelationshipExplanation,
            result.WorkloadPlan!.Categories);
        Assert.Empty(result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Interpret_AccumulatesSingularCombinedActivityIntents()
    {
        const string question =
            "What change activity, inventory activity, and accounting activity are associated with WTPart:1717121?";

        var result = Interpret(question);

        Assert.Equal("OR:wt.part.WTPart:1717121", result.CandidateEntityId);
        Assert.Contains("windchill", result.RequestedSourceApplications);
        Assert.Contains("sap", result.RequestedSourceApplications);
        Assert.Contains("windchill.change-notice.number", result.RequestedFactFieldIds);
        Assert.Contains("windchill.change-task.number", result.RequestedFactFieldIds);
        Assert.Contains("sap.stock.unrestricted", result.RequestedFactFieldIds);
        Assert.Contains("sap.material-movement.material-document", result.RequestedFactFieldIds);
        Assert.Contains("sap.accounting-document.number", result.RequestedFactFieldIds);
        Assert.Contains("sap.accounting-line.signed-amount", result.RequestedFactFieldIds);
        Assert.Contains("sap.material-movement.material-document", result.WorkloadPlan!.FieldIds);
        Assert.Contains("sap.accounting-document.number", result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Interpret_HistoricalInventoryActivityDoesNotSelectMaterialMovementTraversal()
    {
        var result = Interpret("What historical inventory activity exists for MAT7893?");

        Assert.Contains("sap.history.movement-count", result.WorkloadPlan!.FieldIds);
        Assert.DoesNotContain(
            result.RequestedFactFieldIds,
            fieldId => fieldId.StartsWith("sap.material-movement.", StringComparison.Ordinal));
    }

    [Fact]
    public void Interpret_SapAccountingIntentScopesGenericMaterialAliasToSap()
    {
        var result = Interpret("What financial records are connected to this material?");

        Assert.Contains("sap.accounting-document.number", result.RequestedFactFieldIds);
        Assert.DoesNotContain("windchill.part.material-composition", result.RequestedFactFieldIds);
    }

    [Fact]
    public void Interpret_ResolvesARegisteredFieldNeedAlongsideImpactIntent()
    {
        var result = Interpret("What is the weight of Requirement R-123 and what is impacted?");

        Assert.Equal(ImpactQuestionType.EngineeringImpact, result.Type);
        Assert.Equal(["windchill.part.weight"], result.RequestedFactFieldIds);
        Assert.Empty(result.RequestedSourceApplications);
        Assert.False(result.ApplicationContextRequested);
    }

    [Fact]
    public void Interpret_RequestsApplicationContextForExplicitSourceSystemIntent()
    {
        var result = Interpret("What impacts of R-123 are represented in SAP?");

        Assert.Equal(ImpactQuestionType.EngineeringImpact, result.Type);
        Assert.Equal(["sap"], result.RequestedSourceApplications);
        Assert.True(result.ApplicationContextRequested);
    }

    [Theory]
    [InlineData("Which systems contributed data?")]
    [InlineData("What applications are connected?")]
    [InlineData("Summarize everything captured in this investigation.")]
    public void Interpret_RequestsApplicationContextForBroadInvestigationCoverage(string question)
    {
        var result = Interpret(question);

        Assert.Equal(ImpactQuestionType.InvestigationQuestion, result.Type);
        Assert.True(result.ApplicationContextRequested);
    }

    [Theory]
    [InlineData("What changes?", ImpactQuestionType.InvestigationQuestion, null)]
    [InlineData("What is impacted?", ImpactQuestionType.EngineeringImpact, null)]
    [InlineData("Tell me about R-123.", ImpactQuestionType.InvestigationQuestion, null)]
    [InlineData("Summarize this investigation.", ImpactQuestionType.InvestigationQuestion, null)]
    [InlineData("What applications are connected?", ImpactQuestionType.InvestigationQuestion, null)]
    [InlineData("Impact R-123 or R-456.", ImpactQuestionType.EngineeringImpact, "multiple possible")]
    [InlineData("What happens if the steering requirement changes?", ImpactQuestionType.EngineeringImpact, null)]
    public void Interpret_AcceptsInvestigationQuestionsWithoutAnExplicitImpactSubject(
        string question,
        ImpactQuestionType expectedType,
        string? expectedReason)
    {
        var result = Interpret(question);

        Assert.Equal(expectedType, result.Type);
        Assert.Equal(question, result.OriginalQuestion);
        if (expectedReason is not null)
        {
            Assert.Contains(
                result.ClarificationReasons,
                reason => reason.Contains(expectedReason, StringComparison.OrdinalIgnoreCase));
        }

        if (question is "What is impacted?" or "What happens if the steering requirement changes?")
        {
            Assert.Null(result.CandidateEntityId);
        }
    }

    [Fact]
    public void Interpret_RequiresAnInvestigationId()
    {
        const string question = "What is impacted if Requirement R-123 changes?";

        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(" ", question),
            RequestContext());

        Assert.Equal(ImpactQuestionType.EngineeringImpact, result.Type);
        Assert.Equal(question, result.OriginalQuestion);
        Assert.Contains(
            result.ClarificationReasons,
            reason => reason.Contains("active investigation", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Interpret_DoesNotRequireAnIdentifierForInvestigationWideImpact()
    {
        const string question = "What happens if the steering requirement changes?";

        var result = Interpret(question);

        Assert.Null(result.CandidateEntityId);
        Assert.Empty(result.ClarificationReasons);
    }

    private QuestionInterpretation Interpret(string question) =>
        _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

    private static RuntimeRequestContext RequestContext() =>
        new("request-1", "4bf92f3577b34da6a3ce929d0e0e4736", null, null);
}
