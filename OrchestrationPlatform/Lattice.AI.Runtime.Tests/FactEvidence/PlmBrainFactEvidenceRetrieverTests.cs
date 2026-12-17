using System.Net;
using Lattice.AI.Runtime.Contracts.Authorization;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;
using Lattice.AI.Runtime.Evidence;
using Lattice.AI.Runtime.FactEvidence;
using Orchestration.API.AI.Adapters;

namespace Lattice.AI.Runtime.Tests.FactEvidence;

public sealed class PlmBrainFactEvidenceRetrieverTests
{
    [Fact]
    public async Task RetrieveAsync_UsesReturnedVersionsWhenNoGraphBindingWasRequested()
    {
        var client = new StubPlmBrainClient();
        var retriever = new PlmBrainFactEvidenceRetriever(client);

        var result = await retriever.RetrieveAsync(
            Query(sourceVersion: null, ontologyVersion: null),
            CancellationToken.None);

        Assert.Null(client.SourceVersion);
        Assert.Null(client.OntologyVersion);
        Assert.Equal("source-v1", result.SourceVersion);
        Assert.Equal("ontology-v1", result.OntologyVersion);
    }

    [Fact]
    public async Task RetrieveAsync_RejectsVersionsThatDifferFromAnExistingGraphBinding()
    {
        var client = new StubPlmBrainClient("different-source");
        var retriever = new PlmBrainFactEvidenceRetriever(client);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            retriever.RetrieveAsync(
                Query(sourceVersion: "source-v1", ontologyVersion: "ontology-v1"),
                CancellationToken.None));
    }

    [Fact]
    public async Task RetrieveAsync_PreservesOnlyTheSanitizedServiceReasonCode()
    {
        var client = new StubPlmBrainClient(
            serviceException: new PlmBrainServiceException(
                HttpStatusCode.BadRequest,
                "INVALID_FACT_EVIDENCE_REQUEST"));
        var retriever = new PlmBrainFactEvidenceRetriever(client);

        var exception = await Assert.ThrowsAsync<FactEvidenceUnavailableException>(() =>
            retriever.RetrieveAsync(
                Query(sourceVersion: null, ontologyVersion: null),
                CancellationToken.None));

        Assert.Equal("INVALID_FACT_EVIDENCE_REQUEST", exception.ReasonCode);
        Assert.DoesNotContain("raw evidence", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RetrieveApplicationContextAsync_AcceptsResolvedVersionsWhenUnbound()
    {
        var client = new StubPlmBrainClient();
        var retriever = new PlmBrainApplicationContextRetriever(client);

        var result = await retriever.RetrieveAsync(
            ApplicationContextQuery(null),
            CancellationToken.None);

        Assert.Null(client.ApplicationSourceVersion);
        Assert.Null(client.ApplicationOntologyVersion);
        Assert.Equal("source-v1", result.SourceVersion);
        Assert.Equal("ontology-v1", result.OntologyVersion);
    }

    [Fact]
    public async Task RetrieveApplicationContextAsync_PreservesExactSuppliedVersionMatching()
    {
        var client = new StubPlmBrainClient("different-source");
        var retriever = new PlmBrainApplicationContextRetriever(client);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            retriever.RetrieveAsync(
                ApplicationContextQuery("source-v1", "ontology-v1"),
                CancellationToken.None));
    }

    private static FactEvidenceQuery Query(string? sourceVersion, string? ontologyVersion)
    {
        var scope = new AuthorizationScope(
            "tenant-1",
            "subject-1",
            "policy-v1",
            "decision-1",
            new HashSet<string>(["investigation:read-impact-evidence"], StringComparer.Ordinal),
            DateTimeOffset.UtcNow.AddMinutes(1));
        var authorization = new AuthorizationContext(scope, "ticket", scope.DecisionExpiresAt);

        return new FactEvidenceQuery(
            "investigation-1",
            null,
            new FactEvidencePlan(true, [], ["sap"], ["sap.stock.unrestricted"], [], "exact-fact"),
            sourceVersion,
            ontologyVersion,
            authorization,
            new RuntimeRequestContext("request-1", "trace-1", null, "conversation-1"));
    }

    private static ApplicationContextQuery ApplicationContextQuery(
        string? sourceVersion,
        string? ontologyVersion = null)
    {
        var scope = new AuthorizationScope(
            "tenant-1",
            "subject-1",
            "policy-v1",
            "decision-1",
            new HashSet<string>(["investigation:read-impact-evidence"], StringComparer.Ordinal),
            DateTimeOffset.UtcNow.AddMinutes(1));
        var authorization = new AuthorizationContext(scope, "ticket", scope.DecisionExpiresAt);

        return new ApplicationContextQuery(
            "investigation-1",
            null,
            new ApplicationContextPlan(true, [], ["configit"], "application-summary"),
            sourceVersion,
            ontologyVersion,
            authorization,
            new RuntimeRequestContext("request-1", "trace-1", null, "conversation-1"));
    }

    private sealed class StubPlmBrainClient(
        string sourceVersion = "source-v1",
        PlmBrainServiceException? serviceException = null) : IPlmBrainClient
    {
        private readonly string _sourceVersion = sourceVersion;

        public string? SourceVersion { get; private set; }
        public string? OntologyVersion { get; private set; }
        public string? ApplicationSourceVersion { get; private set; }
        public string? ApplicationOntologyVersion { get; private set; }

        public Task<PlmBrainEntityResolutionResponse> ResolveEntityAsync(
            string investigationId,
            string candidateEntityId,
            string? requestedApplication,
            string? requestedEntityType,
            AuthorizationContext authorization,
            RuntimeRequestContext requestContext,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PlmBrainImpactEvidenceResponse> RetrieveImpactAsync(
            string investigationId,
            string subjectEntityId,
            ImpactScope scope,
            AuthorizationContext authorization,
            RuntimeRequestContext requestContext,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PlmBrainImpactEvidenceResponse> RetrieveInvestigationAsync(
            string investigationId,
            AuthorizationContext authorization,
            RuntimeRequestContext requestContext,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PlmBrainFactEvidenceResponse> RetrieveFactEvidenceAsync(
            string investigationId,
            FactEvidencePlan plan,
            string? sourceVersion,
            string? ontologyVersion,
            AuthorizationContext authorization,
            RuntimeRequestContext requestContext,
            CancellationToken cancellationToken)
        {
            SourceVersion = sourceVersion;
            OntologyVersion = ontologyVersion;
            if (serviceException is not null) throw serviceException;
            return Task.FromResult(new PlmBrainFactEvidenceResponse(
                "1.0",
                new FactEvidenceRetrievalResult(
                    investigationId,
                    1,
                    _sourceVersion,
                    "ontology-v1",
                    authorization.Scope.DecisionId,
                    requestContext.RequestId,
                    requestContext.TraceId,
                    [])));
        }

        public Task<PlmBrainRelationshipResolutionResponse> ResolveRelationshipAsync(
            string investigationId,
            FactEvidenceRelationshipTraversalPlan plan,
            string? sourceVersion,
            string? ontologyVersion,
            AuthorizationContext authorization,
            RuntimeRequestContext requestContext,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PlmBrainApplicationContextResponse> RetrieveApplicationContextAsync(
            string investigationId,
            ApplicationContextPlan plan,
            string? sourceVersion,
            string? ontologyVersion,
            AuthorizationContext authorization,
            RuntimeRequestContext requestContext,
            CancellationToken cancellationToken)
        {
            ApplicationSourceVersion = sourceVersion;
            ApplicationOntologyVersion = ontologyVersion;
            return Task.FromResult(new PlmBrainApplicationContextResponse(
                "1.0",
                new ApplicationContextRetrievalResult(
                    investigationId,
                    1,
                    _sourceVersion,
                    "ontology-v1",
                    authorization.Scope.DecisionId,
                    requestContext.RequestId,
                    requestContext.TraceId,
                    [])));
        }

        public Task<PlmBrainSourceEvidenceResponse> RetrieveSourceEvidenceAsync(
            string investigationId,
            SourceEvidencePlan plan,
            AuthorizationContext authorization,
            RuntimeRequestContext requestContext,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
