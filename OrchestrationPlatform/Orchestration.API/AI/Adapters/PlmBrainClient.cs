using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Lattice.AI.Runtime.Contracts.Authorization;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Evidence;
using Lattice.AI.Runtime.Contracts.Scope;
using Microsoft.Extensions.Options;

namespace Orchestration.API.AI.Adapters;

public interface IPlmBrainClient
{
    Task<PlmBrainEntityResolutionResponse> ResolveEntityAsync(
        string investigationId,
        string candidateEntityId,
        string? requestedApplication,
        string? requestedEntityType,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken);

    Task<PlmBrainImpactEvidenceResponse> RetrieveImpactAsync(
        string investigationId,
        string subjectEntityId,
        Lattice.AI.Runtime.Contracts.Scope.ImpactScope scope,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken);

    Task<PlmBrainImpactEvidenceResponse> RetrieveInvestigationAsync(
        string investigationId,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken);

    Task<PlmBrainFactEvidenceResponse> RetrieveFactEvidenceAsync(
        string investigationId,
        FactEvidencePlan plan,
        string? sourceVersion,
        string? ontologyVersion,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken);

    Task<PlmBrainRelationshipResolutionResponse> ResolveRelationshipAsync(
        string investigationId,
        FactEvidenceRelationshipTraversalPlan plan,
        string? sourceVersion,
        string? ontologyVersion,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken);

    Task<PlmBrainApplicationContextResponse> RetrieveApplicationContextAsync(
        string investigationId,
        ApplicationContextPlan plan,
        string? sourceVersion,
        string? ontologyVersion,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken);

    Task<PlmBrainSourceEvidenceResponse> RetrieveSourceEvidenceAsync(
        string investigationId,
        SourceEvidencePlan plan,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken);
}

public sealed class PlmBrainServiceException(
    HttpStatusCode statusCode,
    string reasonCode) : HttpRequestException(
        $"PLM Brain returned a service error ({reasonCode}).",
        null,
        statusCode)
{
    public string ReasonCode { get; } = reasonCode;
}

public sealed class PlmBrainClient(
    HttpClient httpClient,
    PlmBrainWorkloadTokenProvider workloadTokenProvider,
    IOptions<PlmBrainServiceOptions> options) : IPlmBrainClient
{
    private static readonly JsonSerializerOptions ServiceJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower) }
    };
    private static readonly Regex SanitizedReasonCode = new(
        "^[A-Z][A-Z0-9_]{0,63}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public Task<PlmBrainEntityResolutionResponse> ResolveEntityAsync(
        string investigationId,
        string candidateEntityId,
        string? requestedApplication,
        string? requestedEntityType,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken) =>
        PostAsync<PlmBrainResolveEntityRequest, PlmBrainEntityResolutionResponse>(
            $"/api/internal/v1/investigations/{Uri.EscapeDataString(investigationId)}/entity-resolution",
            new PlmBrainResolveEntityRequest(candidateEntityId)
            {
                RequestedApplication = requestedApplication,
                RequestedEntityType = requestedEntityType
            },
            authorization,
            requestContext,
            cancellationToken);

    public Task<PlmBrainImpactEvidenceResponse> RetrieveImpactAsync(
        string investigationId,
        string subjectEntityId,
        Lattice.AI.Runtime.Contracts.Scope.ImpactScope scope,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken) =>
        PostAsync<PlmBrainImpactEvidenceRequest, PlmBrainImpactEvidenceResponse>(
            $"/api/internal/v1/investigations/{Uri.EscapeDataString(investigationId)}/impact-evidence",
            new PlmBrainImpactEvidenceRequest(subjectEntityId, scope),
            authorization,
            requestContext,
            cancellationToken);

    public Task<PlmBrainImpactEvidenceResponse> RetrieveInvestigationAsync(
        string investigationId,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken) =>
        PostAsync<PlmBrainInvestigationEvidenceRequest, PlmBrainImpactEvidenceResponse>(
            $"/api/internal/v1/investigations/{Uri.EscapeDataString(investigationId)}/investigation-evidence",
            new PlmBrainInvestigationEvidenceRequest(),
            authorization,
            requestContext,
            cancellationToken);

    public Task<PlmBrainFactEvidenceResponse> RetrieveFactEvidenceAsync(
        string investigationId,
        FactEvidencePlan plan,
        string? sourceVersion,
        string? ontologyVersion,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken) =>
        PostAsync<PlmBrainFactEvidenceRequest, PlmBrainFactEvidenceResponse>(
            $"/api/internal/v1/investigations/{Uri.EscapeDataString(investigationId)}/fact-evidence",
            new PlmBrainFactEvidenceRequest(plan, sourceVersion, ontologyVersion),
            authorization,
            requestContext,
            cancellationToken);

    public Task<PlmBrainRelationshipResolutionResponse> ResolveRelationshipAsync(
        string investigationId,
        FactEvidenceRelationshipTraversalPlan plan,
        string? sourceVersion,
        string? ontologyVersion,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken) =>
        PostAsync<PlmBrainRelationshipResolutionRequest, PlmBrainRelationshipResolutionResponse>(
            $"/api/internal/v1/investigations/{Uri.EscapeDataString(investigationId)}/relationship-resolution",
            new PlmBrainRelationshipResolutionRequest(plan, sourceVersion, ontologyVersion),
            authorization,
            requestContext,
            cancellationToken);

    public Task<PlmBrainApplicationContextResponse> RetrieveApplicationContextAsync(
        string investigationId,
        ApplicationContextPlan plan,
        string? sourceVersion,
        string? ontologyVersion,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken) =>
        PostAsync<PlmBrainApplicationContextRequest, PlmBrainApplicationContextResponse>(
            $"/api/internal/v1/investigations/{Uri.EscapeDataString(investigationId)}/application-context",
            new PlmBrainApplicationContextRequest(plan, sourceVersion, ontologyVersion),
            authorization,
            requestContext,
            cancellationToken);

    public Task<PlmBrainSourceEvidenceResponse> RetrieveSourceEvidenceAsync(
        string investigationId,
        SourceEvidencePlan plan,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken) =>
        PostAsync<PlmBrainSourceEvidenceRequest, PlmBrainSourceEvidenceResponse>(
            $"/api/internal/v1/investigations/{Uri.EscapeDataString(investigationId)}/source-evidence",
            new PlmBrainSourceEvidenceRequest(
                plan.SourceApplications,
                plan.LinkedEntityIds,
                plan.ExactIdentifiers)
            {
                OriginalQuestion = plan.OriginalQuestion,
                QuestionWorkloadPlan = plan.QuestionWorkloadPlan
            },
            authorization,
            requestContext,
            cancellationToken);

    private async Task<TResponse> PostAsync<TRequest, TResponse>(
        string path,
        TRequest body,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken)
    {
        var serviceOptions = options.Value;
        if (!Uri.TryCreate(serviceOptions.BaseAddress, UriKind.Absolute, out var baseAddress) ||
            string.IsNullOrWhiteSpace(serviceOptions.WorkloadScope))
        {
            throw new InvalidOperationException("The private PLM Brain service identity and address are not configured.");
        }

        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseAddress, path))
        {
            Content = JsonContent.Create(body, options: ServiceJsonOptions)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            await workloadTokenProvider.GetTokenAsync(
                requestContext.RequestId,
                serviceOptions.WorkloadScope,
                authorization.ExpiresAt,
                cancellationToken));
        request.Headers.Add("X-Lattice-Authorization-Decision", authorization.SignedDecisionToken);
        request.Headers.Add("X-Lattice-Request-Id", requestContext.RequestId);
        if (System.Diagnostics.Activity.Current is { IdFormat: System.Diagnostics.ActivityIdFormat.W3C } activity &&
            activity.TraceId.ToString().Equals(requestContext.TraceId, StringComparison.OrdinalIgnoreCase))
        {
            request.Headers.TryAddWithoutValidation("traceparent", activity.Id);
        }
        else if (IsW3CTraceId(requestContext.TraceId))
        {
            request.Headers.TryAddWithoutValidation(
                "traceparent",
                $"00-{requestContext.TraceId}-0000000000000001-01");
        }

        using (request)
        using (var response = await httpClient.SendAsync(request, cancellationToken))
        {
            if (!response.IsSuccessStatusCode)
            {
                var reasonCode = await ReadReasonCodeAsync(response.Content, cancellationToken);
                throw new PlmBrainServiceException(response.StatusCode, reasonCode);
            }
            return await response.Content.ReadFromJsonAsync<TResponse>(ServiceJsonOptions, cancellationToken)
                ?? throw new InvalidOperationException("PLM Brain returned an empty response.");
        }
    }

    private static async Task<string> ReadReasonCodeAsync(
        HttpContent content,
        CancellationToken cancellationToken)
    {
        var body = await content.ReadAsStringAsync(cancellationToken);
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("code", out var codeElement) &&
                codeElement.ValueKind == JsonValueKind.String)
            {
                var reasonCode = codeElement.GetString();
                if (reasonCode is not null && SanitizedReasonCode.IsMatch(reasonCode))
                {
                    return reasonCode;
                }
            }
        }
        catch (JsonException)
        {
        }

        return "PLM_BRAIN_REQUEST_FAILED";
    }

    private static bool IsW3CTraceId(string traceId) =>
        traceId.Length == 32 && traceId.All(Uri.IsHexDigit) &&
        traceId.Any(character => character != '0');
}
