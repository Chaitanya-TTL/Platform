using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Conversation;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;
using Lattice.AI.Runtime.Prompts;

namespace Lattice.AI.Runtime.Tests.Prompts;

public sealed class FewShotPromptCatalogTests
{
    [Fact]
    public void GetRequired_LoadsVersionedSyntheticExamplesPinnedToEngineeringImpactV2()
    {
        var set = new FewShotPromptCatalog().GetRequired("engineering-impact-few-shot", "v1");

        Assert.Equal("engineering-impact-few-shot", set.Id);
        Assert.Equal("v1", set.Version);
        Assert.Equal("engineering-impact", set.BasePromptId);
        Assert.Equal("v2", set.BasePromptVersion);
        Assert.Equal("synthetic-fixture-only", set.Classification);
        Assert.Equal(3, set.Examples.Count);
        Assert.All(set.Examples, example =>
        {
            Assert.StartsWith("SYNTH-", example.Id, StringComparison.Ordinal);
            Assert.NotEmpty(example.BehaviorTags);
        });
    }

    [Fact]
    public void GetRequired_LoadsApprovedCandidateExamplesPinnedToEngineeringImpactV3()
    {
        var set = new FewShotPromptCatalog().GetRequired("engineering-impact-few-shot", "v2");

        Assert.Equal("v2", set.Version);
        Assert.Equal("v3", set.BasePromptVersion);
        Assert.Equal(3, set.Examples.Count);
        Assert.Equal("SYNTH-EXAMPLE-101", Assert.Single(set.SelectFor(FewShotPromptIntent.InvestigationSummary)).Id);
        Assert.Equal("SYNTH-EXAMPLE-102", Assert.Single(set.SelectFor(FewShotPromptIntent.FollowUpExplanation)).Id);
        Assert.Equal("SYNTH-EXAMPLE-103", Assert.Single(set.SelectFor(FewShotPromptIntent.SourceEvidenceExplanation)).Id);

        var followUp = Assert.Single(set.SelectFor(FewShotPromptIntent.FollowUpExplanation));
        Assert.Contains("\"content\":\"The requirement has priority 5.\"", followUp.Context, StringComparison.Ordinal);
        Assert.Contains("\"exactSourceValue\":3", followUp.Context, StringComparison.Ordinal);
        Assert.Contains("\"exactValue\":3", followUp.ExpectedAnswer, StringComparison.Ordinal);

        var summary = Assert.Single(set.SelectFor(FewShotPromptIntent.InvestigationSummary));
        Assert.Contains("SYNTH-FACT-WINDCHILL-101", summary.ExpectedAnswer, StringComparison.Ordinal);
        Assert.Contains("SYNTH-FACT-CONFIGIT-101", summary.ExpectedAnswer, StringComparison.Ordinal);
        Assert.Contains("SYNTH-FACT-CODEBEAMER-101", summary.ExpectedAnswer, StringComparison.Ordinal);
        Assert.Contains("SYNTH-FACT-SAP-101", summary.ExpectedAnswer, StringComparison.Ordinal);
        Assert.Contains("SYNTH-PASSAGE-101", summary.ExpectedAnswer, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("engineering-impact-few-shot", "v3")]
    [InlineData("other-set", "v1")]
    public void GetRequired_RejectsUnknownSetOrVersion(string id, string version)
    {
        Assert.Throws<KeyNotFoundException>(() => new FewShotPromptCatalog().GetRequired(id, version));
    }

    [Fact]
    public void SelectFor_ReturnsOnlyExactIntentExamplesAndNoControlExamples()
    {
        var set = new FewShotPromptCatalog().GetRequired("engineering-impact-few-shot", "v1");

        Assert.Equal("DirectImpact", Assert.Single(set.SelectFor(FewShotPromptIntent.DirectImpact)).Intent.ToString());
        Assert.Equal("FollowUpExplanation", Assert.Single(set.SelectFor(FewShotPromptIntent.FollowUpExplanation)).Intent.ToString());
        Assert.Equal("SourceEvidenceExplanation", Assert.Single(set.SelectFor(FewShotPromptIntent.SourceEvidenceExplanation)).Intent.ToString());
        Assert.Empty(set.SelectFor(FewShotPromptIntent.Clarification));
        Assert.Empty(set.SelectFor(FewShotPromptIntent.InsufficientEvidence));
    }

    [Fact]
    public void Selector_MapsInvestigationFollowUpAndPassageOnlyStagesWithoutSteeringOtherShapes()
    {
        var set = new FewShotPromptCatalog().GetRequired("engineering-impact-few-shot", "v2");
        var context = ContextPackage();
        var sourceOnlyContext = context with
        {
            SourceEvidencePassages = [SourcePassage()]
        };
        var mixedContext = sourceOnlyContext with
        {
            Claims = [new ImpactClaim("SYNTH-CLAIM-1", "Synthetic relationship", ["R-123"], [], ["E-1"], null)]
        };

        Assert.Equal(
            "SYNTH-EXAMPLE-101",
            Assert.Single(FewShotPromptSelector.Select(
                set,
                ImpactQuestionType.InvestigationQuestion,
                ConversationTurnType.NewImpactQuestion,
                context)).Id);
        Assert.Equal(
            "SYNTH-EXAMPLE-102",
            Assert.Single(FewShotPromptSelector.Select(
                set,
                ImpactQuestionType.EngineeringImpact,
                ConversationTurnType.FollowUpExplanation,
                context)).Id);
        Assert.Equal(
            "SYNTH-EXAMPLE-103",
            Assert.Single(FewShotPromptSelector.Select(
                set,
                ImpactQuestionType.EngineeringImpact,
                ConversationTurnType.NewImpactQuestion,
                sourceOnlyContext)).Id);
        Assert.Empty(FewShotPromptSelector.Select(
            set,
            ImpactQuestionType.EngineeringImpact,
            ConversationTurnType.NewImpactQuestion,
            mixedContext));
    }

    [Fact]
    public void Parse_RejectsUnknownOrDuplicateManifestProperties()
    {
        const string examples = """
            [
              {
                "id": "SYNTH-EXAMPLE-001",
                "intent": "DirectImpact",
                "question": "What changes?",
                "context": "{}",
                "expectedAnswer": "{}",
                "behaviorTags": ["valid-reference"]
              }
            ]
            """;
        const string unknownManifestProperty = """
            {"schemaVersion":"few-shot-prompt-set/v1","id":"engineering-impact-few-shot","version":"v1","basePromptId":"engineering-impact","basePromptVersion":"v2","classification":"synthetic-fixture-only","examplesFile":"examples.json","exampleCount":1,"unexpected":true}
            """;
        const string duplicateManifestProperty = """
            {"schemaVersion":"few-shot-prompt-set/v1","id":"engineering-impact-few-shot","id":"other","version":"v1","basePromptId":"engineering-impact","basePromptVersion":"v2","classification":"synthetic-fixture-only","examplesFile":"examples.json","exampleCount":1}
            """;

        Assert.Throws<InvalidDataException>(() => FewShotPromptCatalog.Parse(unknownManifestProperty, examples));
        Assert.Throws<InvalidDataException>(() => FewShotPromptCatalog.Parse(duplicateManifestProperty, examples));
    }

    [Fact]
    public void Parse_RejectsDuplicateExampleIdsAndUnsupportedIntents()
    {
        const string manifest = """
            {"schemaVersion":"few-shot-prompt-set/v1","id":"engineering-impact-few-shot","version":"v1","basePromptId":"engineering-impact","basePromptVersion":"v2","classification":"synthetic-fixture-only","examplesFile":"examples.json","exampleCount":2}
            """;
        const string duplicateExamples = """
            [
              {"id":"SYNTH-EXAMPLE-001","intent":"DirectImpact","question":"What changes?","context":"{}","expectedAnswer":"{}","behaviorTags":["valid-reference"]},
              {"id":"SYNTH-EXAMPLE-001","intent":"FollowUpExplanation","question":"Why?","context":"{}","expectedAnswer":"{}","behaviorTags":["uncertainty"]}
            ]
            """;
        const string unsupportedIntent = """
            [
              {"id":"SYNTH-EXAMPLE-001","intent":"ModelChooses","question":"What changes?","context":"{}","expectedAnswer":"{}","behaviorTags":["valid-reference"]}
            ]
            """;
        const string oneExampleManifest = """
            {"schemaVersion":"few-shot-prompt-set/v1","id":"engineering-impact-few-shot","version":"v1","basePromptId":"engineering-impact","basePromptVersion":"v2","classification":"synthetic-fixture-only","examplesFile":"examples.json","exampleCount":1}
            """;

        Assert.Throws<InvalidDataException>(() => FewShotPromptCatalog.Parse(manifest, duplicateExamples));
        Assert.Throws<InvalidDataException>(() => FewShotPromptCatalog.Parse(oneExampleManifest, unsupportedIntent));
    }

    private static ContextPackage ContextPackage() => new(
        new RuntimeRequestContext("request-1", "trace-1", "parent-1", "conversation-1"),
        "investigation-1",
        "package-1",
        "context-v1",
        "compiler-v1",
        "decision-1",
        new ResolvedEntity("plm", "Requirement", "R-123", "Requirement R-123"),
        new ImpactScope(new HashSet<string>(), 3, new HashSet<string>(), null),
        [],
        [],
        []);

    private static SourceEvidencePassage SourcePassage() => new(
        "SYNTH-PASSAGE-1",
        "SYNTH-RECORD-1",
        "investigation-1",
        1,
        "Windchill",
        "SYNTH-NATIVE-1",
        ["R-123"],
        "SYNTH-REV-1",
        "description",
        "Synthetic rule expression A AND B.",
        ["SYNTH-EVIDENCE-1"],
        "SYNTH-PROVENANCE-1",
        "decision-1",
        "current",
        "hybrid",
        0.9,
        "synthetic-index-v1",
        "synthetic-embedding-v1");
}
