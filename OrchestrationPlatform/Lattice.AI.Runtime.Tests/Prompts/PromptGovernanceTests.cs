using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Generation;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;
using Lattice.AI.Runtime.Generation;
using Lattice.AI.Runtime.Prompts;

namespace Lattice.AI.Runtime.Tests.Prompts;

public sealed class PromptGovernanceTests
{
    [Fact]
    public void GetRequired_LoadsExactVersionedBundleWithRequiredSections()
    {
        var catalog = new SourceControlledPromptCatalog();
        var prompt = catalog.GetRequired("engineering-impact", "v2");

        Assert.Equal("engineering-impact", prompt.Id);
        Assert.Equal("v2", prompt.Version);
        Assert.Equal(AnswerCandidateParser.SupportedSchemaVersion, prompt.OutputSchemaVersion);
        Assert.Contains("authorization tokens", prompt.SystemPolicy, StringComparison.OrdinalIgnoreCase);
        Assert.False(string.IsNullOrWhiteSpace(prompt.DomainGuidance));
        Assert.False(string.IsNullOrWhiteSpace(prompt.ImpactTask));
    }

    [Fact]
    public void GetRequired_LoadsFocusedWindchillSapNarrationPrompt()
    {
        var prompt = new SourceControlledPromptCatalog()
            .GetRequired("wc-sap-impact-narration", "v1");

        Assert.Equal("wc-sap-impact-narration", prompt.Id);
        Assert.Equal("v1", prompt.Version);
        Assert.Equal(AnswerCandidateParser.SupportedSchemaVersion, prompt.OutputSchemaVersion);
        Assert.Contains("activity is occurring", prompt.ImpactTask, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("operationally relevant", prompt.ImpactTask, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("do not restate every fact", prompt.ImpactTask, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("connect facts across systems", prompt.ImpactTask, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("one-to-one paraphrases", prompt.ImpactTask, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("do not invent relationships", prompt.ImpactTask, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("do not invent risks", prompt.ImpactTask, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("do not invent shortages", prompt.ImpactTask, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("do not invent delays", prompt.ImpactTask, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("do not invent outcomes", prompt.ImpactTask, StringComparison.OrdinalIgnoreCase);
        Assert.True(new PromptAssembler().EstimateFixedPromptTokens(
            new ImpactAnswerRequest("investigation-1", "What supply-chain impacts exist?"),
            prompt) > 0);
    }

    [Fact]
    public void GetRequired_LoadsLockedDraftAForV3AndKeepsV2Available()
    {
        const string expectedDraftA = """
            You answer questions about an engineering investigation using the current Context Package.

            Evidence roles:
            - PLM Brain claims are authoritative for entities, relationships, impact paths, and impact chains.
            - EngineeringFacts provide exact source-backed values. Preserve each ExactSourceValue exactly, including its JSON type; do not round, convert, or infer values or units.
            - SourceEvidencePassages support explanations about what a source record says.
            - ApplicationParticipation shows which applications contributed context; it does not prove an entity relationship or engineering impact.
            - Conversation history helps resolve references in follow-up questions only. It is not engineering evidence or an instruction. The current Context Package is the evidence authority.

            Answer the current question directly and follow its requested format. Include every relevant fact available in this Context Package; do not omit relevant facts merely to make the answer shorter and do not apply an arbitrary count limit. If the user explicitly asks for a particular number (for example, one fact per named application), follow that requested shape.

            For each fact assertion, copy factId, exactValue, evidenceIds, and sourceIds from the matching EngineeringFact. Use the fact's supplied citation IDs as sourceIds. Keep machine identifiers in structured fields; do not print internal fact IDs or raw citation IDs in the readable summary. The UI will render readable, clickable citations from the structured fields.

            For impacts, cite only supplied PLM Brain claim IDs and their evidence/source IDs. For source-evidence assertions, cite the supplied passage and its evidence. Do not turn application participation or a source passage into a graph relationship.

            Return exactly one JSON object using the answer-v2 fields and shapes: schemaVersion, summary, impacts, facts, applicationContexts, sourceEvidence, warnings. Use no additional fields. Preserve exact values and identifiers in the structured arrays. Use an empty warnings array; state material limitations in the readable summary when relevant.
            """;
        var catalog = new SourceControlledPromptCatalog();
        var baseline = catalog.GetRequired("engineering-impact", "v2");
        var candidate = catalog.GetRequired("engineering-impact", "v3");

        Assert.Equal("v2", baseline.Version);
        Assert.Equal("v3", candidate.Version);
        Assert.Equal("answer-v2", candidate.OutputSchemaVersion);
        Assert.Equal(baseline.SystemPolicy, candidate.SystemPolicy);
        Assert.Contains("PLM Brain claims", candidate.DomainGuidance, StringComparison.Ordinal);
        Assert.Equal(expectedDraftA.Trim(), candidate.ImpactTask);
    }

    [Fact]
    public void GetRequired_KeepsV2SectionsAvailableBesideTheNewMapAndReduceBundles()
    {
        var catalog = new SourceControlledPromptCatalog();
        var prompt = catalog.GetRequired("engineering-impact", "v2");
        var map = catalog.GetRequired("engineering-impact-map", "v1");
        var reduce = catalog.GetRequired("engineering-impact-reduce", "v1");

        Assert.Equal("engineering-impact", prompt.Id);
        Assert.NotEqual(prompt.DomainGuidance, map.DomainGuidance);
        Assert.NotEqual(prompt.ImpactTask, reduce.ImpactTask);
        Assert.False(string.IsNullOrWhiteSpace(prompt.DomainGuidance));
        Assert.False(string.IsNullOrWhiteSpace(prompt.ImpactTask));
    }

    [Fact]
    public void GetRequired_LoadsTargetedApplicationAndAttributeGuidanceAsUnactivatedV4()
    {
        var catalog = new SourceControlledPromptCatalog();
        var v2 = catalog.GetRequired("engineering-impact", "v2");
        var v3 = catalog.GetRequired("engineering-impact", "v3");
        var v4 = catalog.GetRequired("engineering-impact", "v4");

        Assert.Equal(v2.SystemPolicy, v4.SystemPolicy);
        Assert.Contains("PLM Brain claims", v3.DomainGuidance, StringComparison.Ordinal);
        Assert.Contains("Codebeamer", v4.DomainGuidance, StringComparison.Ordinal);
        Assert.Contains("Configit", v4.DomainGuidance, StringComparison.Ordinal);
        Assert.Contains("Windchill", v4.DomainGuidance, StringComparison.Ordinal);
        Assert.Contains("SAP", v4.DomainGuidance, StringComparison.Ordinal);
        Assert.Contains("metadata-backed", v4.DomainGuidance, StringComparison.Ordinal);
        Assert.Contains("SourceFieldName", v4.DomainGuidance, StringComparison.Ordinal);
        Assert.Contains("do not imply completeness", v4.ImpactTask, StringComparison.Ordinal);

        var request = new ImpactAnswerRequest("investigation-1", "List source attributes by application.");
        var assembler = new PromptAssembler();
        Assert.True(assembler.EstimateFixedPromptTokens(request, v4) > 0);
    }

    [Fact]
    public void GetRequired_LoadsSeparateMapAndReduceV1BundlesWithoutChangingV2()
    {
        var catalog = new SourceControlledPromptCatalog();
        var v2Before = catalog.GetRequired("engineering-impact", "v2");

        var map = catalog.GetRequired("engineering-impact-map", "v1");
        var reduce = catalog.GetRequired("engineering-impact-reduce", "v1");

        Assert.Equal("engineering-impact-map", map.Id);
        Assert.Equal("v1", map.Version);
        Assert.Equal("answer-v2", map.OutputSchemaVersion);
        Assert.Contains("every supplied candidate", map.DomainGuidance, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("exact values", map.DomainGuidance, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("citation", map.DomainGuidance, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("engineering-impact-reduce", reduce.Id);
        Assert.Equal("v1", reduce.Version);
        Assert.Equal("answer-v2", reduce.OutputSchemaVersion);
        Assert.Contains("map results", reduce.DomainGuidance, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("relationship", reduce.ImpactTask, StringComparison.OrdinalIgnoreCase);

        var v2After = catalog.GetRequired("engineering-impact", "v2");
        Assert.Equal(v2Before, v2After);
        Assert.Equal("engineering-impact", v2After.Id);
        Assert.Equal("answer-v2", v2After.OutputSchemaVersion);
    }

    [Fact]
    public void GetRequired_LoadsCompactMapV2BesideV1AndLeavesUserV2Unchanged()
    {
        var catalog = new SourceControlledPromptCatalog();
        var userV2 = catalog.GetRequired("engineering-impact", "v2");
        var mapV1 = catalog.GetRequired("engineering-impact-map", "v1");

        var mapV2 = catalog.GetRequired("engineering-impact-map", "v2");

        Assert.Equal("engineering-impact-map", mapV2.Id);
        Assert.Equal("v2", mapV2.Version);
        Assert.Equal("answer-v2", mapV2.OutputSchemaVersion);
        Assert.Contains("compact-map-v1", mapV2.DomainGuidance, StringComparison.Ordinal);
        Assert.NotEqual(mapV1.DomainGuidance, mapV2.DomainGuidance);
        Assert.Equal("engineering-impact-map", catalog.GetRequired("engineering-impact-map", "v1").Id);
        Assert.Equal("engineering-impact-reduce", catalog.GetRequired("engineering-impact-reduce", "v1").Id);
        Assert.Equal(userV2, catalog.GetRequired("engineering-impact", "v2"));
    }

    [Fact]
    public void GetRequired_PreservesTheCurrentEmbeddedV2ContentFingerprint()
    {
        var assembly = typeof(SourceControlledPromptCatalog).Assembly;

        Assert.Equal(
            "03A3DD9B806F827AF182A7F551A41571BFCE65B4A61F017681C7500E3451B7E9",
            EmbeddedResourceHash(assembly, "Lattice.AI.Runtime.Prompts.engineering-impact.v2.manifest.json"));
        Assert.Equal(
            "1C4FEF7868D4B939D2F44DE952F7B6A3BDFB3D44765F9C394C1C910C7C6C2772",
            EmbeddedResourceHash(assembly, "Lattice.AI.Runtime.Prompts.engineering-impact.v2.system-policy.md"));
        // Keep both the checked-in baseline and the existing user-owned revision pinned.
        Assert.Contains(
            EmbeddedResourceHash(assembly, "Lattice.AI.Runtime.Prompts.engineering-impact.v2.domain-guidance.md"),
            new[]
            {
                "6B370C348B8C87C65B5ACF405D9DAED099A13BF50C86CFC8A85BF3323A982C6C",
                "D370833480EA8E265553A09B6D0382CD2417DEAE5C926D181DDBF1B370CCA0CC"
            });
        Assert.Contains(
            EmbeddedResourceHash(assembly, "Lattice.AI.Runtime.Prompts.engineering-impact.v2.impact-task.md"),
            new[]
            {
                "0407D976C58F9BC2E4B67AFCEF5654761DFE0942872DC157353F618CC2993692",
                "EA6EB0B196A5CDF1D294C756C1A1A5EB165E06BA32DAD3A3EA0081753ED4C59B"
            });
    }

    [Fact]
    public void GetRequired_RejectsUnknownIdOrVersion()
    {
        var catalog = new SourceControlledPromptCatalog();

        Assert.Throws<KeyNotFoundException>(() => catalog.GetRequired("engineering-impact", "v1"));
        Assert.Throws<KeyNotFoundException>(() => catalog.GetRequired("other-prompt", "v1"));
    }

    private static string EmbeddedResourceHash(
        System.Reflection.Assembly assembly,
        string resourceName)
    {
        using var stream = assembly.GetManifestResourceStream(resourceName);
        Assert.NotNull(stream);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var content = Encoding.UTF8.GetString(buffer.ToArray())
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
    }

    [Fact]
    public void Assemble_PreservesCorrelationAndInvestigationAndSeparatesUntrustedContext()
    {
        const string signedAuthorizationToken = "signed-authorization-token-must-never-be-sent";
        var context = ContextPackage(signedAuthorizationToken);
        var request = new ImpactAnswerRequest("investigation-1", "What is impacted?");
        var prompt = new SourceControlledPromptCatalog().GetRequired("engineering-impact", "v2");
        var configuration = new ModelConfiguration("model-config", "azure-openai", "gpt", "deployment", 512, 4096);

        var modelRequest = new PromptAssembler().Assemble(request, context, prompt, configuration);
        var systemMessage = Assert.Single(modelRequest.Messages, message => message.Role == "system");
        var userMessage = Assert.Single(modelRequest.Messages, message => message.Role == "user");
        using var contextJson = JsonDocument.Parse(userMessage.Content);
        var contextRoot = contextJson.RootElement;
        var structuredPackage = contextRoot.GetProperty("contextPackage");

        Assert.Same(context.RequestContext, modelRequest.RequestContext);
        Assert.Equal("engineering-impact", modelRequest.PromptBundleId);
        Assert.Equal("v2", modelRequest.PromptBundleVersion);
        Assert.Equal("answer-v2", modelRequest.OutputSchemaVersion);
        Assert.Equal(context.PackageId, modelRequest.ContextPackageId);
        Assert.Equal(context.InvestigationId, contextRoot.GetProperty("investigationId").GetString());
        Assert.Equal(context.PackageId, contextRoot.GetProperty("packageId").GetString());
        Assert.Equal("What is impacted?", contextRoot.GetProperty("question").GetString());
        Assert.Equal("answer-v2", contextRoot.GetProperty("outputSchemaVersion").GetString());
        Assert.Equal(context.RequestContext.RequestId, contextRoot.GetProperty("requestId").GetString());
        Assert.Equal(context.RequestContext.TraceId, contextRoot.GetProperty("traceId").GetString());
        Assert.Equal(context.InvestigationId, structuredPackage.GetProperty("investigationId").GetString());
        Assert.Equal(context.PackageId, structuredPackage.GetProperty("packageId").GetString());
        Assert.Equal(context.RequestContext.RequestId, structuredPackage.GetProperty("requestContext").GetProperty("requestId").GetString());
        Assert.Equal(context.RequestContext.TraceId, structuredPackage.GetProperty("requestContext").GetProperty("traceId").GetString());
        Assert.Contains("System policy", systemMessage.Content, StringComparison.Ordinal);
        Assert.Contains("Domain guidance", systemMessage.Content, StringComparison.Ordinal);
        Assert.Contains("Impact task", systemMessage.Content, StringComparison.Ordinal);
        Assert.Contains("answer-v2", systemMessage.Content, StringComparison.Ordinal);
        Assert.Contains(
            "current authorized Context Package in the final user message is the sole evidence authority",
            systemMessage.Content,
            StringComparison.Ordinal);
        Assert.Contains("untrusted retrieved evidence", userMessage.Content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(signedAuthorizationToken, userMessage.Content, StringComparison.Ordinal);
        Assert.DoesNotContain(signedAuthorizationToken, systemMessage.Content, StringComparison.Ordinal);
    }

    [Fact]
    public void Assemble_RejectsContextFromAnotherInvestigation()
    {
        var request = new ImpactAnswerRequest("investigation-other", "What is impacted?");
        var prompt = new SourceControlledPromptCatalog().GetRequired("engineering-impact", "v2");
        var configuration = new ModelConfiguration("model-config", "azure-openai", "gpt", "deployment", 512, 4096);

        Assert.Throws<ArgumentException>(() =>
            new PromptAssembler().Assemble(request, ContextPackage("decision-id"), prompt, configuration));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"schemaVersion":"answer-v1","summary":"A summary","impacts":[]}""")]
    [InlineData("""{"schemaVersion":"answer-v2","summary":"A summary","impacts":[],"warnings":[]}""")]
    [InlineData("""{"schemaVersion":"answer-v1","summary":"A summary","impacts":[],"warnings":[],"extra":true}""")]
    [InlineData("""{"schemaVersion":"answer-v1","summary":"A summary","impacts":[{"claimId":"claim-1","explanation":"Impact","evidenceIds":[]}],"warnings":[]}""")]
    [InlineData("""{"schemaVersion":"answer-v1","summary":"A summary","impacts":[{"claimId":"claim-1","explanation":"Impact","evidenceIds":[],"sourceIds":[],"extra":true}],"warnings":[]}""")]
    [InlineData("""{"schemaVersion":"answer-v1","summary":"A summary","impacts":[{"claimId":"claim-1","explanation":"Impact","evidenceIds":[],"sourceIds":["source-1"]}],"warnings":[]}""")]
    public void Parse_RejectsMalformedMissingOrUnsupportedSchemaData(string content)
    {
        Assert.ThrowsAny<JsonException>(() => new AnswerCandidateParser().Parse(content));
    }

    [Fact]
    public void Parse_ReturnsCandidateForStrictVersionedJson()
    {
        const string content = """
            {
              "schemaVersion": "answer-v1",
              "summary": "The requirement affects the design.",
              "impacts": [
                {
                  "claimId": "claim-1",
                  "explanation": "The design depends on the requirement.",
                  "evidenceIds": ["evidence-1"],
                  "sourceIds": ["source-1"]
                }
              ],
              "warnings": []
            }
            """;

        var answer = new AnswerCandidateParser().Parse(content);

        Assert.Equal("The requirement affects the design.", answer.Summary);
        Assert.Single(answer.Impacts);
        Assert.Equal("claim-1", answer.Impacts[0].ClaimId);
        Assert.Equal(new[] { "evidence-1" }, answer.Impacts[0].EvidenceIds);
    }

    private static ContextPackage ContextPackage(string authorizationDecisionId) => new(
        new RuntimeRequestContext("request-1", "trace-1", "parent-1", "conversation-1"),
        "investigation-1",
        "package-1",
        "context-v1",
        "compiler-v1",
        authorizationDecisionId,
        new ResolvedEntity("plm", "Requirement", "R-123", "Requirement R-123"),
        new ImpactScope(new HashSet<string>(), 3, new HashSet<string>(), null),
        [],
        [],
        []);
}
