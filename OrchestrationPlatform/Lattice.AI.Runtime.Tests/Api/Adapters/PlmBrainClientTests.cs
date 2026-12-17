using System.Net;
using System.Text;
using System.Text.Json;
using Azure.Core;
using Lattice.AI.Runtime.Contracts.Authorization;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Orchestration.API.AI.Adapters;

namespace Lattice.AI.Runtime.Tests.Api.Adapters;

public sealed class PlmBrainClientTests
{
    [Fact]
    public async Task RetrieveFactEvidenceAsync_OmitsNullTraversalAndPreservesOnlySanitizedErrorCode()
    {
        string? requestBody = null;
        using var httpClient = new HttpClient(new StubHandler(async (request, cancellationToken) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent(
                    """{"code":"INVALID_FACT_EVIDENCE_REQUEST","message":"raw evidence must not be surfaced"}""",
                    Encoding.UTF8,
                    "application/json")
            };
        }));
        var client = new PlmBrainClient(
            httpClient,
            new PlmBrainWorkloadTokenProvider(
                new StubTokenCredential(),
                new TestHostEnvironment()),
            Options.Create(new PlmBrainServiceOptions
            {
                BaseAddress = "https://plm.example/",
                WorkloadScope = "api://plm/.default"
            }));
        var scope = new AuthorizationScope(
            "tenant-1",
            "subject-1",
            "policy-1",
            "decision-1",
            new HashSet<string> { "investigation:read-impact-evidence" },
            DateTimeOffset.UtcNow.AddMinutes(1));
        var authorization = new AuthorizationContext(scope, "signed-decision", scope.DecisionExpiresAt);

        var exception = await Assert.ThrowsAsync<PlmBrainServiceException>(() =>
            client.RetrieveFactEvidenceAsync(
                "investigation-1",
                new FactEvidencePlan(true, [], ["windchill"], [], [], "fact-query"),
                null,
                null,
                authorization,
                new RuntimeRequestContext("request-1", "4bf92f3577b34da6a3ce929d0e0e4736", null, null),
                CancellationToken.None));

        Assert.Equal("INVALID_FACT_EVIDENCE_REQUEST", exception.ReasonCode);
        Assert.Equal(HttpStatusCode.BadRequest, exception.StatusCode);
        Assert.DoesNotContain("raw evidence", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(requestBody);
        using var requestDocument = JsonDocument.Parse(requestBody);
        var sentBody = requestDocument.RootElement;
        var sentPlan = sentBody.GetProperty("plan");
        Assert.True(sentPlan.GetProperty("requested").GetBoolean());
        Assert.Equal(
            ["windchill"],
            sentPlan.GetProperty("sourceApplications")
                .EnumerateArray()
                .Select(application => application.GetString())
                .ToArray());
        Assert.False(sentPlan.TryGetProperty("relationshipTraversal", out _));
        Assert.Equal(JsonValueKind.Null, sentBody.GetProperty("sourceVersion").ValueKind);
        Assert.Equal(JsonValueKind.Null, sentBody.GetProperty("ontologyVersion").ValueKind);
    }

    [Fact]
    public async Task ResolveRelationshipAsync_SendsResolutionPlanWithoutFactTargets()
    {
        string? requestBody = null;
        Uri? requestUri = null;
        using var httpClient = new HttpClient(new StubHandler(async (request, cancellationToken) =>
        {
            requestUri = request.RequestUri;
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent(
                    """{"code":"INVALID_RELATIONSHIP_RESOLUTION_REQUEST","message":"request rejected"}""",
                    Encoding.UTF8,
                    "application/json")
            };
        }));
        var client = new PlmBrainClient(
            httpClient,
            new PlmBrainWorkloadTokenProvider(
                new StubTokenCredential(),
                new TestHostEnvironment()),
            Options.Create(new PlmBrainServiceOptions
            {
                BaseAddress = "https://plm.example/",
                WorkloadScope = "api://plm/.default"
            }));
        var scope = new AuthorizationScope(
            "tenant-1",
            "subject-1",
            "policy-1",
            "decision-1",
            new HashSet<string> { "investigation:read-impact-evidence" },
            DateTimeOffset.UtcNow.AddMinutes(1));
        var authorization = new AuthorizationContext(scope, "signed-decision", scope.DecisionExpiresAt);

        var exception = await Assert.ThrowsAsync<PlmBrainServiceException>(() =>
            client.ResolveRelationshipAsync(
                "investigation-1",
                new FactEvidenceRelationshipTraversalPlan(
                    "WC_SAP_PART_MATERIAL",
                    "windchill",
                    "part",
                    "windchill:part:42",
                    "sap",
                    "material",
                    []),
                null,
                null,
                authorization,
                new RuntimeRequestContext("request-1", "4bf92f3577b34da6a3ce929d0e0e4736", null, null),
                CancellationToken.None));

        Assert.Equal("INVALID_RELATIONSHIP_RESOLUTION_REQUEST", exception.ReasonCode);
        Assert.Equal(
            "https://plm.example/api/internal/v1/investigations/investigation-1/relationship-resolution",
            requestUri?.AbsoluteUri);
        Assert.NotNull(requestBody);
        using var requestDocument = JsonDocument.Parse(requestBody);
        var sentPlan = requestDocument.RootElement.GetProperty("plan");
        Assert.Empty(sentPlan.GetProperty("requestedFieldIds").EnumerateArray());
        Assert.False(sentPlan.TryGetProperty("resolvedTargetEntityIds", out _));
    }

    private sealed class StubHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request, cancellationToken);
    }

    private sealed class StubTokenCredential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            new("test-token", DateTimeOffset.UtcNow.AddMinutes(5));

        public override ValueTask<AccessToken> GetTokenAsync(
            TokenRequestContext requestContext,
            CancellationToken cancellationToken) => ValueTask.FromResult(
                new AccessToken("test-token", DateTimeOffset.UtcNow.AddMinutes(5)));
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = nameof(PlmBrainClientTests);
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
