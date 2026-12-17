using System.Diagnostics;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Lattice.AI.Runtime.Authorization;
using Lattice.AI.Runtime.Contracts.Authorization;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Generation;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;
using Lattice.AI.Runtime.ApplicationContext;
using Lattice.AI.Runtime.Azure.Models;
using Lattice.AI.Runtime.EntityResolution;
using Lattice.AI.Runtime.Evidence;
using Lattice.AI.Runtime.FactEvidence;
using Lattice.AI.Runtime.Generation;
using Lattice.AI.Runtime.Relationships;
using Lattice.AI.Runtime.SourceEvidence;
using Lattice.AI.Runtime.Telemetry;
using Lattice.AI.Runtime.Tests.ApplicationContext;
using Lattice.AI.Runtime.Tests.FactEvidence;
using Lattice.AI.Runtime.Tests.SourceEvidence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orchestration.API.AI.Adapters;
using Xunit.Abstractions;

namespace Lattice.AI.Runtime.Tests.Api;

public sealed class ImpactAnswerAuthorizationTests
{
    private readonly ITestOutputHelper _output;

    public ImpactAnswerAuthorizationTests(ITestOutputHelper output) =>
        _output = output;

    [Fact]
    public async Task GetHealthReady_ReturnsNotReadyWhenProductionAuthorizationProviderIsUnavailable()
    {
        using var factory = new ImpactAnswerFactory(useDefaultDecisionProvider: true);
        using var client = CreateClient(factory);

        Assert.IsType<UnavailableResourceAuthorizationDecisionProvider>(
            factory.Services.GetRequiredService<IResourceAuthorizationDecisionProvider>());

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var responseJson = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(2, responseJson.RootElement.EnumerateObject().Count());
        Assert.Equal("not-ready", responseJson.RootElement.GetProperty("status").GetString());
        Assert.Equal(
            "AI_RUNTIME_AUTHORIZATION_PROVIDER_NOT_CONFIGURED",
            responseJson.RootElement.GetProperty("code").GetString());
        Assert.Equal(0, factory.DecisionProvider.CallCount);
    }

    [Fact]
    public async Task GetHealthReady_ReturnsReadyWhenAuthorizationProviderIsConfigured()
    {
        using var factory = new ImpactAnswerFactory();
        using var client = CreateClient(factory);

        Assert.Same(
            factory.DecisionProvider,
            factory.Services.GetRequiredService<IResourceAuthorizationDecisionProvider>());

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var responseJson = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Single(responseJson.RootElement.EnumerateObject());
        Assert.Equal("ready", responseJson.RootElement.GetProperty("status").GetString());
        Assert.Equal(0, factory.DecisionProvider.CallCount);
    }

    [Fact]
    public async Task PostImpactAnswer_RequiresAuthentication()
    {
        using var factory = new ImpactAnswerFactory();
        using var client = CreateClient(factory);

        var response = await PostAsync(client, """{"investigationId":"investigation-1","question":"What impacts if REQ-123 changes?"}""");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, factory.DecisionProvider.CallCount);
        Assert.Equal(0, factory.EntityResolver.CallCount);
        Assert.Equal(0, factory.EvidenceSource.CallCount);
    }

    [Fact]
    public async Task PostImpactAnswer_LocalDevelopmentIdentityRunsTheRuntimePipeline()
    {
        using var factory = new ImpactAnswerFactory(useDevelopmentIdentity: true);
        using var client = CreateClient(factory);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                LocalDevelopmentAuthenticationHandler.Token);

        var response = await PostAsync(client, ValidRequest);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.IsType<LocalDevelopmentResourceAuthorizationDecisionProvider>(
            factory.Services.GetRequiredService<IResourceAuthorizationDecisionProvider>());
        Assert.Equal(0, factory.DecisionProvider.CallCount);
        Assert.Equal(0, factory.TokenIssuer.CallCount);
        Assert.Equal(1, factory.EntityResolver.CallCount);
        Assert.Equal(1, factory.EvidenceSource.CallCount);
        Assert.Equal(1, factory.ModelGateway.CallCount);

        using var responseJson = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("REQ-123 affects P-1.", responseJson.RootElement.GetProperty("summary").GetString());
        Assert.False(string.IsNullOrWhiteSpace(
            responseJson.RootElement.GetProperty("contextPackageId").GetString()));
    }

    [Fact]
    public async Task PostImpactAnswer_ResolvesNameOnlyWindchillPartRelationshipThroughTheRuntimeRoute()
    {
        const string partId = "windchill:part:steering";
        const string materialId = "sap:material:mat7893";
        var entityResolution = new EntityResolutionResult(
            EntityResolutionDisposition.Resolved,
            new ResolvedEntity("windchill", "part", partId, "Steering Part"),
            [partId],
            []);
        var relationshipResolver = new RecordingRelationshipResolutionRetriever(materialId);
        using var factory = new ImpactAnswerFactory(
            useDevelopmentIdentity: true,
            entityResolution: entityResolution,
            relationshipResolutionRetriever: relationshipResolver);
        using var client = CreateClient(factory);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                LocalDevelopmentAuthenticationHandler.Token);

        var response = await PostAsync(
            client,
            """{"investigationId":"investigation-1","question":"Which SAP material is connected to the Windchill Steering part?"}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var responseJson = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var summary = responseJson.RootElement.GetProperty("summary").GetString();
        Assert.Contains("MAT7893", summary);
        Assert.Contains(partId, summary);
        Assert.True(factory.EntityResolver.LastInterpretation?.ResolveSubjectRepresentative);
        Assert.Equal(1, factory.EntityResolver.CallCount);
        Assert.Equal(1, relationshipResolver.CallCount);
        Assert.Equal(partId, relationshipResolver.LastQuery?.Plan.SourceEntityId);
        Assert.Equal(0, factory.FactEvidenceRetriever.CallCount);
        Assert.Equal(0, factory.ModelGateway.CallCount);
    }

    [Fact]
    public async Task PostImpactAnswer_WindchillSapReplayFixture_ExercisesBoundedRouteScenarios()
    {
        foreach (var replayCase in WindchillSapStockReplayFixture.Cases)
        {
            var facts = replayCase.CreateFacts(replayCase.ExpectedFieldIds);
            var modelContent = WindchillSapStockReplayFixture.CreateModelAnswer(
                replayCase.Summary,
                facts);
            Func<int, string?>? modelContentFactory = replayCase.Name == "stock-by-plant"
                ? callCount => callCount == 0
                    ? modelContent
                    : WindchillSapStockReplayFixture.CreateModelAnswer(replayCase.Summary, [])
                : null;
            using var factory = new ImpactAnswerFactory(
                useDevelopmentIdentity: true,
                entityResolution: replayCase.EntityResolution,
                relationshipResolutionRetriever: replayCase.IncludeRelationship
                    ? new RecordingRelationshipResolutionRetriever(
                        WindchillSapStockReplayFixture.MaterialEntityId,
                        "MAT-421",
                        replayCase.ResolutionStatus)
                    : null,
                factResultFactory: query => WindchillSapStockReplayFixture.CreateFactResult(
                    query,
                    facts),
                modelContent: modelContent,
                modelContentFactory: modelContentFactory);
            using var client = CreateClient(factory);
            client.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue(
                    "Bearer",
                    LocalDevelopmentAuthenticationHandler.Token);

            var timer = Stopwatch.StartNew();
            var response = await PostAsync(
                client,
                JsonSerializer.Serialize(new
                {
                    investigationId = "investigation-1",
                    question = replayCase.Question
                }));
            timer.Stop();
            var responseBody = await response.Content.ReadAsStringAsync();
            var expectedStatus = replayCase.ResolutionStatus == "ambiguous" ||
                replayCase.Name == "no-requested-fact"
                ? HttpStatusCode.UnprocessableEntity
                : HttpStatusCode.OK;
            Assert.True(
                response.StatusCode == expectedStatus,
                $"{replayCase.Name}: expected {(int)expectedStatus}, got {(int)response.StatusCode}: {responseBody}");

            using var responseJson = JsonDocument.Parse(responseBody);
            var returnedFacts = responseJson.RootElement.GetProperty("facts")
                .EnumerateArray()
                .ToArray();
            Assert.True(
                replayCase.ExpectedFactIds.Order(StringComparer.Ordinal).SequenceEqual(
                    returnedFacts
                        .Select(fact => fact.GetProperty("factId").GetString()!)
                        .Order(StringComparer.Ordinal)),
                $"{replayCase.Name}: expected facts " +
                $"[{string.Join(", ", replayCase.ExpectedFactIds)}], response: {responseBody}");

            if (factory.FactEvidenceRetriever.LastQuery is { } query)
            {
                Assert.Equal(
                    replayCase.ExpectedFieldIds.Order(StringComparer.Ordinal),
                    query.Plan.FieldIds.Order(StringComparer.Ordinal));
                if (replayCase.IncludeRelationship)
                {
                    Assert.Equal(
                        WindchillSapStockReplayFixture.PartEntityId,
                        query.Plan.RelationshipTraversal?.SourceEntityId);
                    Assert.Equal("sap", query.Plan.RelationshipTraversal?.TargetApplication);
                }
            }
            else
            {
                Assert.True(
                    replayCase.ExpectedFieldIds.Count == 0 ||
                    replayCase.ResolutionStatus == "ambiguous");
            }

            foreach (var returnedFact in returnedFacts)
            {
                var expectedFact = Assert.Single(facts, fact =>
                    fact.FactId == returnedFact.GetProperty("factId").GetString());
                Assert.Equal(
                    expectedFact.ExactSourceValue.GetRawText(),
                    returnedFact.GetProperty("exactValue").GetRawText());
                Assert.Equal(
                    expectedFact.CitationIds.Order(StringComparer.Ordinal),
                    returnedFact.GetProperty("sourceIds")
                        .EnumerateArray()
                        .Select(id => id.GetString()!)
                        .Order(StringComparer.Ordinal));
            }

            var entityResolutionDuration = factory.ExecutionTrace.Events
                .LastOrDefault(trace => trace.Event == "entity-resolution.completed")
                ?.DurationMs;
            var sapRetrievalDuration = factory.ExecutionTrace.Events
                .LastOrDefault(trace => trace.Event == "retrieval.completed" &&
                    trace.Stage == "fact-retrieval")
                ?.DurationMs;
            var synthesisDuration = factory.ExecutionTrace.Events
                .Where(trace => trace.Event == "model.response" &&
                    trace.Stage == "model-invocation")
                .Sum(trace => trace.DurationMs ?? 0);
            var relationship = factory.RelationshipResolutionRetriever?.LastResult;
            var resolvedEntity = factory.EntityResolver.LastResult?.Entity;
            var resolvedSapMaterialEntityIds = relationship?.Targets
                .Select(target => target.CanonicalId)
                .ToArray() ??
                (resolvedEntity is { System: "sap" } sapEntity
                    ? [sapEntity.CanonicalId]
                    : []);
            var broadRetrievalOccurred =
                factory.EvidenceSource.CallCount > 0 ||
                factory.SourceEvidenceRetriever.CallCount > 0 ||
                factory.ApplicationContextRetriever.CallCount > 0;
            if (replayCase.IncludeRelationship)
            {
                Assert.Equal(replayCase.ResolutionStatus, relationship?.Status);
                Assert.Equal(replayCase.AmbiguityStatus, relationship?.RecordResolution.AmbiguityStatus);
            }
            if (replayCase.Name == "no-requested-fact")
            {
                Assert.Equal(0, factory.ModelGateway.CallCount);
                Assert.Null(factory.FactEvidenceRetriever.LastQuery);
            }
            if (replayCase.ResolutionStatus == "ambiguous")
            {
                Assert.Equal(0, factory.FactEvidenceRetriever.CallCount);
            }

            _output.WriteLine(JsonSerializer.Serialize(new
            {
                evidenceClass = "synthetic-integration-fixture",
                replayCase.Name,
                replayCase.Question,
                statusCode = (int)response.StatusCode,
                windchillSourceEntityId = relationship?.Source.CanonicalId ??
                    (resolvedEntity is { System: "windchill" } windchillEntity
                        ? windchillEntity.CanonicalId
                        : null),
                resolvedSapMaterialEntityIds,
                resolutionMethod = relationship?.RecordResolution.Method,
                resolutionScore = relationship?.RecordResolution.Score,
                resolutionCandidates = relationship?.RecordResolution.Candidates ?? [],
                ambiguityResult = relationship?.RecordResolution.AmbiguityStatus,
                relationshipType = relationship?.Relationship.CanonicalType,
                relationshipBasis = relationship?.Relationship.Basis,
                relationshipEvidenceIds = Array.Empty<string>(),
                snapshotMetadata = factory.FactEvidenceRetriever.LastResult is { } retrievalResult
                    ? new
                    {
                        retrievalResult.InvestigationId,
                        retrievalResult.SnapshotRevision,
                        retrievalResult.SourceVersion,
                        retrievalResult.OntologyVersion,
                        retrievalResult.AuthorizationDecisionId
                    }
                    : null,
                sapFactSubjectEntityIds = facts
                    .Where(fact => string.Equals(fact.SourceApplication, "SAP", StringComparison.Ordinal))
                    .Select(fact => fact.SubjectId)
                    .Where(entityId => !string.IsNullOrWhiteSpace(entityId))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray(),
                linkedStockMetricEntityIds = replayCase.IncludeRelationship
                    ? facts.Select(fact => fact.SourceEntityId).Distinct(StringComparer.Ordinal).ToArray()
                    : [],
                requestedFieldIds = factory.FactEvidenceRetriever.LastQuery?.Plan.FieldIds ?? [],
                retrievedFactCount = facts.Count,
                returnedSummary = responseJson.RootElement.TryGetProperty("summary", out var returnedSummaryElement)
                    ? returnedSummaryElement.GetString()
                    : null,
                factsSuppliedToSynthesis = facts.Select(fact => new
                {
                    fact.FactId,
                    value = fact.ExactSourceValue.GetRawText(),
                    fact.Unit,
                    fact.Currency,
                    freshness = fact.Freshness.ToString(),
                    fact.CitationEligible,
                    evidenceIds = fact.EvidenceIds,
                    plants = fact.Dimensions
                        .Where(dimension => dimension.DimensionId == "plant")
                        .Select(dimension => dimension.ExactValue.GetString())
                        .ToArray(),
                    citations = fact.CitationIds
                }),
                returnedValues = returnedFacts.Select(fact => new
                {
                    factId = fact.GetProperty("factId").GetString(),
                    value = fact.GetProperty("exactValue").GetRawText(),
                    sourceIds = fact.GetProperty("sourceIds")
                }),
                relationshipPath = (string[]?)null,
                sourceEntityResolutionDurationMs = entityResolutionDuration,
                materialResolutionDurationMs = factory.ExecutionTrace.Events
                    .LastOrDefault(trace => trace.Event == "retrieval.completed" &&
                        trace.Stage == "relationship-resolution")
                    ?.DurationMs,
                sapRetrievalDurationMs = sapRetrievalDuration,
                synthesisDurationMs = synthesisDuration,
                totalResponseDurationMs = timer.ElapsedMilliseconds,
                synthesisCalled = factory.ModelGateway.CallCount > 0,
                broadRetrievalOccurred
            }));

            Assert.False(
                replayCase.ExpectBoundedRetrieval && broadRetrievalOccurred,
                $"{replayCase.Name}: a broad retrieval path ran for the bounded replay.");
        }
    }

    [Fact]
    public async Task PostImpactAnswer_WithConversationHistoryRunsTheRuntimePipeline()
    {
        using var factory = new ImpactAnswerFactory(useDevelopmentIdentity: true);
        using var client = CreateClient(factory);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                LocalDevelopmentAuthenticationHandler.Token);
        const string requestWithHistory = """
            {
              "investigationId": "investigation-1",
              "question": "Summarize this investigation in 5 bullet points.",
              "conversationId": "conversation-1",
              "turnId": "turn-2",
              "conversationHistory": [
                {
                  "turnId": "turn-1",
                  "userMessage": "Which applications contributed to this investigation?",
                  "assistantMessage": "The investigation involved Configit, Codebeamer, and Windchill.",
                  "disposition": 0
                }
              ]
            }
            """;

        var response = await PostAsync(client, requestWithHistory);
        var responseBody = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Expected OK, got {(int)response.StatusCode}: {responseBody}");
        Assert.Equal(0, factory.EntityResolver.CallCount);
        Assert.Equal(1, factory.EvidenceSource.CallCount);
        Assert.Equal(1, factory.FactEvidenceRetriever.CallCount);
        Assert.Equal(1, factory.ApplicationContextRetriever.CallCount);
        Assert.Equal(1, factory.ModelGateway.CallCount);
    }

    [Fact]
    public async Task PostImpactAnswer_PolicyDenialRemainsForbidden()
    {
        using var factory = new ImpactAnswerFactory(denyDecision: true);
        using var client = CreateClient(factory, authenticate: true);

        var response = await PostAsync(client, ValidRequest);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(1, factory.DecisionProvider.CallCount);
        Assert.Equal(0, factory.TokenIssuer.CallCount);
        Assert.Equal(0, factory.EntityResolver.CallCount);
        Assert.Equal(0, factory.EvidenceSource.CallCount);
        Assert.Equal(0, factory.ModelGateway.CallCount);
    }

    [Fact]
    public async Task PostImpactAnswer_ReturnsUnavailableWhenAuthorizationProviderIsNotConfigured()
    {
        using var factory = new ImpactAnswerFactory(useDefaultDecisionProvider: true);
        using var client = CreateClient(factory, authenticate: true);

        var response = await PostAsync(client, ValidRequest);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        await AssertProblemCodeAsync(response, "AI_RUNTIME_AUTHORIZATION_PROVIDER_NOT_CONFIGURED");
        Assert.Equal(0, factory.DecisionProvider.CallCount);
        Assert.Equal(0, factory.EntityResolver.CallCount);
        Assert.Equal(0, factory.EvidenceSource.CallCount);
        Assert.Equal(0, factory.ModelGateway.CallCount);
    }

    [Fact]
    public async Task PostImpactAnswer_ReturnsUnavailableWhenAuthorizationProviderThrows()
    {
        using var factory = new ImpactAnswerFactory(failDecision: true);
        using var client = CreateClient(factory, authenticate: true);

        var response = await PostAsync(client, ValidRequest);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        await AssertProblemCodeAsync(response, "AI_RUNTIME_AUTHORIZATION_PROVIDER_UNAVAILABLE");
        Assert.Equal(0, factory.EntityResolver.CallCount);
        Assert.Equal(0, factory.EvidenceSource.CallCount);
        Assert.Equal(0, factory.ModelGateway.CallCount);
    }

    [Fact]
    public async Task PostImpactAnswer_RejectsRequestWithoutActiveInvestigation()
    {
        using var factory = new ImpactAnswerFactory();
        using var client = CreateClient(factory, authenticate: true);

        var response = await PostAsync(client, """{"question":"What impacts if REQ-123 changes?"}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, factory.DecisionProvider.CallCount);
        Assert.Equal(0, factory.EntityResolver.CallCount);
        Assert.Equal(0, factory.EvidenceSource.CallCount);
    }

    [Fact]
    public async Task PostImpactAnswer_UsesAuthenticatedIdentityAndServerGrantsInsteadOfCallerOverrides()
    {
        using var factory = new ImpactAnswerFactory();
        using var client = CreateClient(factory, authenticate: true);
        const string requestWithOverrides = """
            {
              "investigationId": "investigation-1",
              "question": "What impacts if REQ-123 changes?",
              "conversationId": "conversation-1",
              "turnId": "turn-1",
              "tenantId": "attacker-tenant",
              "subjectId": "attacker-subject",
              "grants": ["*"],
              "policyVersion": "attacker-policy",
              "decisionId": "attacker-decision"
            }
            """;

        var response = await PostAsync(client, requestWithOverrides);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, factory.DecisionProvider.CallCount);
        Assert.Equal(1, factory.TokenIssuer.CallCount);
        Assert.Equal(1, factory.EntityResolver.CallCount);
        Assert.Equal(1, factory.EvidenceSource.CallCount);
        Assert.Equal("tenant-from-authentication", factory.DecisionProvider.LastTenantId);
        Assert.Equal("subject-from-authentication", factory.DecisionProvider.LastSubjectId);
        Assert.Equal("investigation-1", factory.DecisionProvider.LastInvestigationId);
        Assert.Equal("turn-1", factory.DecisionProvider.LastTurnId);
        Assert.Equal("tenant-from-authentication", factory.EntityResolver.Authorization?.Scope.TenantId);
        Assert.Equal("subject-from-authentication", factory.EntityResolver.Authorization?.Scope.SubjectId);
        Assert.Contains(
            "investigation:read-impact-evidence",
            factory.EntityResolver.Authorization!.Scope.Grants);
        Assert.DoesNotContain("*", factory.EntityResolver.Authorization.Scope.Grants);
        Assert.Same(factory.EntityResolver.Authorization, factory.EvidenceSource.Authorization);

        using var responseJson = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("investigation-1", responseJson.RootElement.GetProperty("investigationId").GetString());
    }

    private static HttpClient CreateClient(ImpactAnswerFactory factory, bool authenticate = false)
    {
        var client = factory.CreateClient();
        if (authenticate)
        {
            client.DefaultRequestHeaders.Add(TestAuthenticationHandler.HeaderName, "authenticated");
        }

        return client;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string body) =>
        client.PostAsync(
            "/api/engineering/impact-answer",
            new StringContent(body, Encoding.UTF8, "application/json"));

    private static async Task AssertProblemCodeAsync(HttpResponseMessage response, string expectedCode)
    {
        using var responseJson = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(expectedCode, responseJson.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "The authorization decision could not be completed.",
            responseJson.RootElement.GetProperty("detail").GetString());
    }

    private const string ValidRequest =
        """{"investigationId":"investigation-1","question":"What impacts if REQ-123 changes?","conversationId":"conversation-1"}""";

    private sealed class ImpactAnswerFactory(
        bool denyDecision = false,
        bool failDecision = false,
        bool useDefaultDecisionProvider = false,
        bool useDevelopmentIdentity = false,
        EntityResolutionResult? entityResolution = null,
        IRelationshipResolutionRetriever? relationshipResolutionRetriever = null,
        Func<FactEvidenceQuery, FactEvidenceRetrievalResult>? factResultFactory = null,
        string? modelContent = null,
        Func<int, string?>? modelContentFactory = null) : WebApplicationFactory<Program>
    {
        public RecordingDecisionProvider DecisionProvider { get; } = new(denyDecision, failDecision);
        public RecordingTokenIssuer TokenIssuer { get; } = new();
        public RecordingEntityResolver EntityResolver { get; } = new(entityResolution);
        public RecordingEvidenceSource EvidenceSource { get; } = new();
        public FixtureFactEvidenceRetriever FactEvidenceRetriever { get; } = new(factResultFactory);
        public RecordingRelationshipResolutionRetriever? RelationshipResolutionRetriever { get; } =
            relationshipResolutionRetriever as RecordingRelationshipResolutionRetriever;
        public FakeApplicationContextRetriever ApplicationContextRetriever { get; } = new();
        public FakeSourceEvidenceRetriever SourceEvidenceRetriever { get; } = new();
        public RecordingModelGateway ModelGateway { get; } = new(modelContent, modelContentFactory);
        public RecordingExecutionTrace ExecutionTrace { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(useDevelopmentIdentity ? "Development" : "Production");
            builder.ConfigureTestServices(services =>
            {
                if (!useDevelopmentIdentity)
                {
                    services.AddAuthentication(options =>
                        {
                            options.DefaultAuthenticateScheme = TestAuthenticationHandler.TestSchemeName;
                            options.DefaultChallengeScheme = TestAuthenticationHandler.TestSchemeName;
                            options.DefaultForbidScheme = TestAuthenticationHandler.TestSchemeName;
                        })
                        .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(
                            TestAuthenticationHandler.TestSchemeName,
                            _ => { });
                }

                services.Configure<AiRuntimeOptions>(options =>
                {
                    options.Endpoint = "https://runtime.example.test";
                    options.DeploymentName = "test-deployment";
                    options.MaxInputTokens = 16384;
                });

                if (!useDevelopmentIdentity && !useDefaultDecisionProvider)
                {
                    services.RemoveAll<IResourceAuthorizationDecisionProvider>();
                    services.AddSingleton<IResourceAuthorizationDecisionProvider>(DecisionProvider);
                }

                if (!useDevelopmentIdentity)
                {
                    services.RemoveAll<IAuthorizationDecisionTokenIssuer>();
                    services.AddSingleton<IAuthorizationDecisionTokenIssuer>(TokenIssuer);
                }
                services.RemoveAll<IEngineeringEntityResolver>();
                services.AddSingleton<IEngineeringEntityResolver>(EntityResolver);
                services.RemoveAll<IEngineeringEvidenceSource>();
                services.AddSingleton<IEngineeringEvidenceSource>(EvidenceSource);
                services.RemoveAll<ISourceEvidenceRetriever>();
                services.AddSingleton<ISourceEvidenceRetriever>(SourceEvidenceRetriever);
                services.RemoveAll<IFactEvidenceRetriever>();
                services.AddSingleton<IFactEvidenceRetriever>(FactEvidenceRetriever);
                if (relationshipResolutionRetriever is not null)
                {
                    services.RemoveAll<IRelationshipResolutionRetriever>();
                    services.AddSingleton(relationshipResolutionRetriever);
                }
                services.RemoveAll<IApplicationContextRetriever>();
                services.AddSingleton<IApplicationContextRetriever>(ApplicationContextRetriever);
                services.RemoveAll<ModelConfiguration>();
                services.AddSingleton(new ModelConfiguration(
                    "test-model-config",
                    "test",
                    "test-model",
                    "test-deployment",
                    256,
                    16384));
                services.RemoveAll<IModelGateway>();
                services.AddSingleton<IModelGateway>(ModelGateway);
                services.RemoveAll<ICopilotExecutionTrace>();
                services.AddSingleton<ICopilotExecutionTrace>(ExecutionTrace);
            });
        }
    }

    private sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string TestSchemeName = "RuntimeIntegrationTest";
        public const string HeaderName = "X-Test-Authentication";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue(HeaderName, out var value) ||
                !string.Equals(value.ToString(), "authenticated", StringComparison.Ordinal))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var identity = new ClaimsIdentity(
            [
                new Claim("tid", "tenant-from-authentication"),
                new Claim("sub", "subject-from-authentication")
            ], TestSchemeName);
            var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), TestSchemeName);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }

    private sealed class RecordingDecisionProvider(bool denyDecision, bool failDecision) : IResourceAuthorizationDecisionProvider
    {
        public int CallCount { get; private set; }
        public string? LastTenantId { get; private set; }
        public string? LastSubjectId { get; private set; }
        public string? LastInvestigationId { get; private set; }
        public string? LastTurnId { get; private set; }

        public Task<AuthorizationScope?> EvaluateAsync(
            ClaimsPrincipal principal,
            string investigationId,
            RuntimeRequestContext requestContext,
            CancellationToken cancellationToken)
        {
            CallCount++;
            if (failDecision)
            {
                throw new HttpRequestException("Policy service unavailable.");
            }

            LastTenantId = principal.FindFirst("tid")?.Value;
            LastSubjectId = principal.FindFirst("sub")?.Value;
            LastInvestigationId = investigationId;
            LastTurnId = requestContext.TurnId;
            var grants = denyDecision
                ? new HashSet<string>(["investigation:resolve-entity"], StringComparer.Ordinal)
                : new HashSet<string>(
                    ["investigation:resolve-entity", "investigation:read-impact-evidence"],
                    StringComparer.Ordinal);
            return Task.FromResult<AuthorizationScope?>(new AuthorizationScope(
                LastTenantId!,
                LastSubjectId!,
                "server-policy-v1",
                "server-decision-1",
                grants,
                DateTimeOffset.UtcNow.AddMinutes(1)));
        }
    }

    private sealed class RecordingTokenIssuer : IAuthorizationDecisionTokenIssuer
    {
        public int CallCount { get; private set; }

        public Task<AuthorizationContext> IssueAsync(
            AuthorizationScope authorization,
            string investigationId,
            string requestId,
            CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(new AuthorizationContext(
                authorization,
                "server-signed-ticket",
                authorization.DecisionExpiresAt));
        }
    }

    private sealed class RecordingEntityResolver(EntityResolutionResult? result = null) : IEngineeringEntityResolver
    {
        public int CallCount { get; private set; }
        public string? InvestigationId { get; private set; }
        public AuthorizationContext? Authorization { get; private set; }
        public QuestionInterpretation? LastInterpretation { get; private set; }
        public EntityResolutionResult? LastResult { get; private set; }

        public Task<EntityResolutionResult> ResolveAsync(
            string investigationId,
            Lattice.AI.Runtime.Contracts.Requests.QuestionInterpretation interpretation,
            AuthorizationContext authorization,
            RuntimeRequestContext requestContext,
            CancellationToken cancellationToken)
        {
            CallCount++;
            InvestigationId = investigationId;
            Authorization = authorization;
            LastInterpretation = interpretation;
            var resolved = result ?? new EntityResolutionResult(
                EntityResolutionDisposition.Resolved,
                new ResolvedEntity("plm", "Requirement", "REQ-123", "Requirement REQ-123"),
                ["REQ-123"],
                []);
            LastResult = resolved;
            return Task.FromResult(resolved);
        }
    }

    private sealed class RecordingEvidenceSource : IEngineeringEvidenceSource
    {
        public int CallCount { get; private set; }
        public AuthorizationContext? Authorization { get; private set; }

        public Task<EvidenceRetrievalResult> RetrieveImpactAsync(
            ImpactEvidenceQuery query,
            CancellationToken cancellationToken)
        {
            CallCount++;
            Authorization = query.Authorization;
            return Task.FromResult(new EvidenceRetrievalResult(
                query.InvestigationId,
                [
                    new RelationshipEvidence(
                        "relationship-1",
                        "REQ-123",
                        "P-1",
                        "depends-on",
                        "REQ-123 affects P-1.",
                        ["evidence-1"])
                ],
                [],
                [],
                [
                    new EvidenceSourceReference(
                        "evidence-1",
                        "relationship",
                        "plm",
                        "record-1",
                        "revision-1",
                        null,
                        null,
                        "provenance-1",
                        query.Authorization.Scope.DecisionId,
                        CitationId: "citation-1",
                        Authority: "source-authoritative",
                        Provider: "plm")
                ],
                "source-v1",
                "ontology-v1",
                query.Authorization.Scope.DecisionId,
                query.RequestContext.RequestId,
                query.RequestContext.TraceId));
        }

        public Task<EvidenceRetrievalResult> RetrieveInvestigationAsync(
            InvestigationEvidenceQuery query,
            CancellationToken cancellationToken)
        {
            CallCount++;
            Authorization = query.Authorization;
            return Task.FromResult(new EvidenceRetrievalResult(
                query.InvestigationId,
                [
                    new RelationshipEvidence(
                        "relationship-1",
                        "REQ-123",
                        "P-1",
                        "depends-on",
                        "REQ-123 affects P-1.",
                        ["evidence-1"])
                ],
                [],
                [],
                [
                    new EvidenceSourceReference(
                        "evidence-1",
                        "relationship",
                        "plm",
                        "record-1",
                        "revision-1",
                        null,
                        null,
                        "provenance-1",
                        query.Authorization.Scope.DecisionId,
                        CitationId: "citation-1",
                        Authority: "source-authoritative",
                        Provider: "plm")
                ],
                "revision-1",
                "ontology-1",
                query.Authorization.Scope.DecisionId,
                query.RequestContext.RequestId,
                query.RequestContext.TraceId));
        }
    }

    private sealed class RecordingModelGateway(
        string? content = null,
        Func<int, string?>? contentFactory = null) : IModelGateway
    {
        private const string Content =
            """{"schemaVersion":"answer-v1","summary":"REQ-123 affects P-1.","impacts":[{"claimId":"relationship:relationship-1","explanation":"REQ-123 affects P-1.","evidenceIds":["evidence-1"],"sourceIds":["citation-1"]}],"warnings":[]}""";

        public int CallCount { get; private set; }
        public ModelRequest? LastRequest { get; private set; }

        public Task<ModelResponse> GenerateAsync(ModelRequest request, CancellationToken cancellationToken)
        {
            var responseContent = contentFactory?.Invoke(CallCount) ?? content ?? Content;
            if (request.PromptBundleId != "engineering-request-brief")
            {
                CallCount++;
                LastRequest = request;
            }
            return Task.FromResult(new ModelResponse(
                request.RequestContext,
                responseContent,
                "test",
                "test-model",
                null,
                10,
                10,
                TimeSpan.FromMilliseconds(1)));
        }
    }

    private sealed class FixtureFactEvidenceRetriever(
        Func<FactEvidenceQuery, FactEvidenceRetrievalResult>? resultFactory) : IFactEvidenceRetriever
    {
        public int CallCount { get; private set; }
        public FactEvidenceQuery? LastQuery { get; private set; }
        public FactEvidenceRetrievalResult? LastResult { get; private set; }

        public Task<FactEvidenceRetrievalResult> RetrieveAsync(
            FactEvidenceQuery query,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            LastQuery = query;
            LastResult = resultFactory?.Invoke(query) ?? new FactEvidenceRetrievalResult(
                query.InvestigationId,
                1,
                query.SourceVersion ?? "source-v1",
                query.OntologyVersion ?? "ontology-v1",
                query.Authorization.Scope.DecisionId,
                query.RequestContext.RequestId,
                query.RequestContext.TraceId,
                []);
            return Task.FromResult(LastResult);
        }
    }

    private sealed class RecordingRelationshipResolutionRetriever(
        string materialId,
        string nativeId = "MAT7893",
        string status = "resolved")
        : IRelationshipResolutionRetriever
    {
        private readonly Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipCatalog _catalog =
            WindchillSapRelationshipCatalogProvider.GetRequired();

        public int CallCount { get; private set; }
        public RelationshipResolutionQuery? LastQuery { get; private set; }
        public RelationshipResolutionResult? LastResult { get; private set; }

        public Task<RelationshipResolutionResult> ResolveAsync(
            RelationshipResolutionQuery query,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            LastQuery = query;
            var rule = _catalog.Rules.Single(candidate =>
                candidate.RuleId == query.Plan.RuleId);
            var isResolved = string.Equals(status, "resolved", StringComparison.Ordinal);
            var result = new RelationshipResolutionResult(
                "1.0",
                status,
                new RelationshipEntityReference(
                    query.Plan.SourceApplication,
                    query.Plan.SourceEntityType,
                    query.Plan.SourceEntityId),
                new RelationshipResolutionMetadata(
                    rule.RelationshipKind,
                    rule.Direction,
                    rule.RuleId,
                    _catalog.Version,
                    rule.RelationshipBasis!),
                isResolved
                    ? [
                        new RelationshipEntityReference(
                        query.Plan.TargetApplication,
                        query.Plan.TargetEntityType,
                        materialId,
                        nativeId)
                    ]
                    : [],
                new RelationshipRecordResolution(
                    isResolved ? "approved-project-assumption" : "none",
                    isResolved ? [materialId] : [],
                    [],
                    null,
                    [],
                    isResolved ? "not-ambiguous" : "ambiguous",
                    _catalog.Version)
                {
                    Status = status
                },
                new RelationshipResolutionBinding(
                    query.InvestigationId,
                    42,
                    query.SourceVersion ?? "source-v1",
                    query.OntologyVersion ?? "ontology-v1",
                    query.Authorization.Scope.DecisionId,
                    query.RequestContext.RequestId,
                    query.RequestContext.TraceId));
            LastResult = result;
            return Task.FromResult(result);
        }
    }

    private sealed class RecordingExecutionTrace : ICopilotExecutionTrace
    {
        public List<CopilotExecutionTraceEvent> Events { get; } = [];

        public void Write(CopilotExecutionTraceEvent traceEvent) =>
            Events.Add(traceEvent);
    }

    private sealed record WindchillSapReplayCase(
        string Name,
        string Question,
        EntityResolutionResult EntityResolution,
        string Summary,
        IReadOnlyList<string> ExpectedFieldIds,
        IReadOnlyList<string> ExpectedFactIds,
        bool IncludeRelationship,
        string ResolutionStatus,
        string AmbiguityStatus,
        bool ExpectBoundedRetrieval,
        Func<IReadOnlyList<string>, IReadOnlyList<EngineeringFactEvidence>> CreateFacts);

    private static class WindchillSapStockReplayFixture
    {
        public const string PartEntityId = "windchill-part-0000003874";
        public const string MaterialEntityId = "sap-material-421";

        private sealed record StockMetricFixture(
            string FieldId,
            string Label,
            string Suffix,
            decimal Plant1000Value,
            decimal Plant2000Value);

        private static readonly StockMetricFixture[] StockMetrics =
        [
            new("sap.stock.blocked", "Blocked stock", "blocked", 12, 4),
            new("sap.stock.inventory-value", "Inventory value", "inventory-value", 250.50m, 350.25m),
            new("sap.stock.physical", "Physical stock", "physical", 90, 75),
            new("sap.stock.quality-inspection", "Quality-inspection stock", "quality-inspection", 3, 5),
            new("sap.stock.restricted-use", "Restricted-use stock", "restricted-use", 2, 1),
            new("sap.stock.returns", "Returns stock", "returns", 1, 0),
            new("sap.stock.in-transfer", "Stock in transfer", "in-transfer", 8, 6),
            new("sap.stock.unrestricted", "Unrestricted stock", "unrestricted", 42, 20),
            new("sap.stock.valuated-quantity", "Valuated quantity", "valuated-quantity", 46, 26)
        ];

        private static readonly string[] StockByPlantFieldIds =
            [.. StockMetrics.Select(metric => metric.FieldId), "sap.stock.plant", "sap.material.material-number"];

        private static readonly string[] StockByPlantFactIds =
        [
            .. StockMetrics.SelectMany(metric => new[]
            {
                $"fixture-fact-{metric.Suffix}-1000",
                $"fixture-fact-{metric.Suffix}-2000"
            }),
            "fixture-fact-plant-1000",
            "fixture-fact-plant-2000"
        ];

        private static readonly EntityResolutionResult WindchillPartResolution = new(
            EntityResolutionDisposition.Resolved,
            new ResolvedEntity("windchill", "Part", PartEntityId, "Windchill Part 0000003874"),
            [PartEntityId],
            []);

        private static readonly EntityResolutionResult SapMaterialResolution = new(
            EntityResolutionDisposition.Resolved,
            new ResolvedEntity("sap", "Material", MaterialEntityId, "SAP Material MAT-421"),
            [MaterialEntityId],
            []);

        public static IReadOnlyList<WindchillSapReplayCase> Cases { get; } =
        [
            new(
                "blocked-stock",
                "What is blocked stock for the SAP Material connected to Windchill Part 0000003874?",
                WindchillPartResolution,
                "Blocked stock is 12 EA at plant 1000.",
                ["sap.material.material-number", "sap.stock.blocked"],
                ["fixture-fact-blocked-1000"],
                true,
                "resolved",
                "not-ambiguous",
                true,
                fields => fields.Contains("sap.stock.blocked", StringComparer.Ordinal)
                    ? [StockFact("fixture-fact-blocked-1000", "sap-stock-metric-1000", "sap.stock.blocked", "Blocked stock", 12, "1000")]
                    : []),
            new(
                "unrestricted-stock",
                "What is the unrestricted stock for the SAP Material connected to Windchill Part 0000003874?",
                WindchillPartResolution,
                "Unrestricted stock is 42 EA at plant 1000.",
                ["sap.material.material-number", "sap.stock.unrestricted"],
                ["fixture-fact-unrestricted-1000"],
                true,
                "resolved",
                "not-ambiguous",
                true,
                fields => fields.Contains("sap.stock.unrestricted", StringComparer.Ordinal)
                    ? [StockFact("fixture-fact-unrestricted-1000", "sap-stock-metric-1000", "sap.stock.unrestricted", "Unrestricted stock", 42, "1000")]
                    : []),
            new(
                "stock-by-plant",
                "Show the stock by plant for the SAP Material connected to Windchill Part 0000003874.",
                WindchillPartResolution,
                "The linked SAP stock metrics are shown separately for plants 1000 and 2000.",
                StockByPlantFieldIds,
                StockByPlantFactIds,
                true,
                "resolved",
                "not-ambiguous",
                true,
                CreateStockByPlantFacts),
            new(
                "no-requested-fact",
                "What is the display name for Windchill Part 0000003874?",
                WindchillPartResolution,
                "No registered factual field was requested.",
                [],
                [],
                false,
                "not-requested",
                "not-ambiguous",
                true,
                _ => []),
            new(
                "relationship-only",
                "How is Windchill Part 0000003874 connected to SAP Material MAT-421?",
                WindchillPartResolution,
                "The Windchill Part resolves to an SAP Material through the configured identity evidence.",
                ["sap.material.material-number"],
                [],
                true,
                "resolved",
                "not-ambiguous",
                true,
                _ => []),
            new(
                "ambiguous-material-resolution",
                "What is blocked stock for the SAP Material connected to Windchill Part 0000003874?",
                WindchillPartResolution,
                "The SAP Material is ambiguous, so no stock facts are returned.",
                ["sap.stock.blocked"],
                [],
                true,
                "ambiguous",
                "ambiguous",
                true,
                _ => []),
            new(
                "sap-only-narrow-fact",
                "What is blocked stock for SAP Material MAT-421 at plant 1000?",
                SapMaterialResolution,
                "Blocked stock is 12 EA at plant 1000.",
                ["sap.stock.blocked"],
                ["fixture-fact-sap-blocked-1000"],
                false,
                "not-applicable",
                "not-ambiguous",
                true,
                fields => fields.Contains("sap.stock.blocked", StringComparer.Ordinal)
                    ? [StockFact("fixture-fact-sap-blocked-1000", "sap-stock-metric-1000", "sap.stock.blocked", "Blocked stock", 12, "1000")]
                    : []),
            new(
                "windchill-only-narrow-fact",
                "What is the weight in Windchill for Part 0000003874?",
                WindchillPartResolution,
                "The Windchill Part weighs 5.2 kg.",
                ["windchill.part.weight"],
                ["fixture-fact-windchill-weight"],
                false,
                "not-applicable",
                "not-ambiguous",
                true,
                fields => fields.Contains("windchill.part.weight", StringComparer.Ordinal)
                    ? [WindchillWeightFact()]
                    : [])
        ];

        public static FactEvidenceRetrievalResult CreateFactResult(
            FactEvidenceQuery query,
            IReadOnlyList<EngineeringFactEvidence> facts)
        {
            var boundFacts = facts.Select(fact => fact with
            {
                InvestigationId = query.InvestigationId,
                AuthorizationDecisionId = query.Authorization.Scope.DecisionId,
                InvestigationRevision = 42
            }).ToArray();
            var result = new FactEvidenceRetrievalResult(
                query.InvestigationId,
                42,
                query.SourceVersion ?? "source-v1",
                query.OntologyVersion ?? "ontology-v1",
                query.Authorization.Scope.DecisionId,
                query.RequestContext.RequestId,
                query.RequestContext.TraceId,
                boundFacts)
            {
                AuthoritativeEntityIds = boundFacts
                    .Select(fact => fact.SourceEntityId)
                    .Append(PartEntityId)
                    .Append(MaterialEntityId)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray()
            };

            return result;
        }

        private static IReadOnlyList<EngineeringFactEvidence> CreateStockByPlantFacts(
            IReadOnlyList<string> requestedFields)
        {
            var facts = new List<EngineeringFactEvidence>();
            foreach (var metric in StockMetrics.Where(metric =>
                         requestedFields.Contains(metric.FieldId, StringComparer.Ordinal)))
            {
                facts.Add(StockFact(
                    $"fixture-fact-{metric.Suffix}-1000",
                    "sap-stock-metric-1000",
                    metric.FieldId,
                    metric.Label,
                    metric.Plant1000Value,
                    "1000"));
                facts.Add(StockFact(
                    $"fixture-fact-{metric.Suffix}-2000",
                    "sap-stock-metric-2000",
                    metric.FieldId,
                    metric.Label,
                    metric.Plant2000Value,
                    "2000"));
            }

            if (requestedFields.Contains("sap.stock.plant", StringComparer.Ordinal))
            {
                facts.Add(PlantFact("fixture-fact-plant-1000", "sap-stock-metric-1000", "1000"));
                facts.Add(PlantFact("fixture-fact-plant-2000", "sap-stock-metric-2000", "2000"));
            }

            return facts;
        }

        public static string CreateModelAnswer(
            string summary,
            IReadOnlyList<EngineeringFactEvidence> facts) =>
            JsonSerializer.Serialize(new
            {
                schemaVersion = "answer-v2",
                summary,
                impacts = Array.Empty<object>(),
                facts = facts.Select(fact => new
                {
                    factId = fact.FactId,
                    exactValue = fact.ExactSourceValue,
                    evidenceIds = fact.EvidenceIds,
                    sourceIds = fact.CitationIds
                }),
                applicationContexts = Array.Empty<object>(),
                sourceEvidence = Array.Empty<object>(),
                warnings = Array.Empty<string>()
            });

        private static EngineeringFactEvidence StockFact(
            string factId,
            string stockMetricEntityId,
            string fieldId,
            string label,
            decimal value,
            string plant)
        {
            var isCurrency = string.Equals(
                fieldId,
                "sap.stock.inventory-value",
                StringComparison.Ordinal);
            var dimensions = new List<EngineeringFactDimension>
            {
                Dimension("plant", plant, EngineeringFactValueType.Identifier)
            };
            if (!isCurrency)
            {
                dimensions.Add(Dimension("unit", "EA", EngineeringFactValueType.Text, "EA"));
            }

            var fact = Fact(
                factId,
                "SAP",
                stockMetricEntityId,
                "stock-metric",
                fieldId,
                label,
                JsonSerializer.SerializeToElement(value),
                isCurrency ? EngineeringFactValueType.Money : EngineeringFactValueType.Quantity,
                isCurrency ? null : "EA",
                dimensions,
                MaterialEntityId,
                "SAP");
            return isCurrency ? fact with { Currency = "USD" } : fact;
        }

        private static EngineeringFactEvidence PlantFact(
            string factId,
            string stockMetricEntityId,
            string plant) =>
            Fact(
                factId,
                "SAP",
                stockMetricEntityId,
                "stock-metric",
                "sap.stock.plant",
                "Plant",
                JsonSerializer.SerializeToElement(plant),
                EngineeringFactValueType.Identifier,
                null,
                [Dimension("plant", plant, EngineeringFactValueType.Identifier)],
                MaterialEntityId,
                "SAP");

        private static EngineeringFactEvidence WindchillWeightFact() =>
            Fact(
                "fixture-fact-windchill-weight",
                "Windchill",
                PartEntityId,
                "part",
                "windchill.part.weight",
                "Weight",
                JsonSerializer.SerializeToElement(5.2),
                EngineeringFactValueType.Quantity,
                "kg",
                [Dimension("unit", "kg", EngineeringFactValueType.Text, "kg")],
                PartEntityId,
                "Windchill");

        private static EngineeringFactEvidence Fact(
            string factId,
            string sourceApplication,
            string sourceEntityId,
            string canonicalEntityKind,
            string fieldId,
            string label,
            JsonElement exactValue,
            EngineeringFactValueType valueType,
            string? unit,
            IReadOnlyList<EngineeringFactDimension> dimensions,
            string subjectId,
            string sourceName)
        {
            var observedAt = DateTimeOffset.Parse("2026-11-18T10:00:00Z");
            var provenance = new EngineeringFactProvenance(
                sourceName,
                $"{sourceName.ToLowerInvariant()}-stock-fixture",
                sourceEntityId,
                "R1",
                "fixture-execution-42",
                sourceEntityId,
                null,
                observedAt,
                EngineeringFactAuthority.SourceAuthoritative);
            return new EngineeringFactEvidence(
                "1.0",
                factId,
                "investigation-1",
                42,
                sourceApplication,
                sourceEntityId,
                canonicalEntityKind,
                fieldId,
                label,
                label,
                EngineeringFactRole.Metric,
                exactValue,
                valueType,
                valueType,
                null,
                null,
                unit,
                null,
                null,
                dimensions,
                observedAt,
                observedAt,
                observedAt,
                observedAt,
                null,
                null,
                EngineeringFactFreshness.Current,
                EngineeringFactCompleteness.Complete,
                EngineeringFactDerivationStatus.Raw,
                null,
                [],
                [$"fixture-evidence-{factId}"],
                [$"fixture-citation-{factId}"],
                true,
                EngineeringFactAuthority.SourceAuthoritative,
                provenance,
                "fixture-decision")
            {
                InvestigationRevision = 42,
                SubjectId = subjectId,
                SourceNativeId = sourceEntityId,
                NativeRecordKind = canonicalEntityKind
            };
        }

        private static EngineeringFactDimension Dimension(
            string id,
            string value,
            EngineeringFactValueType valueType,
            string? unit = null) =>
            new(
                id,
                id,
                JsonSerializer.SerializeToElement(value),
                valueType,
                unit);
    }
}
