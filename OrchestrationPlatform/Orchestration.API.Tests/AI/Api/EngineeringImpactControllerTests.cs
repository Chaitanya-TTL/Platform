using System.Security.Claims;
using Lattice.AI.Runtime.Application;
using Lattice.AI.Runtime.Authorization;
using Lattice.AI.Runtime.Contracts.Answers;
using Lattice.AI.Runtime.Contracts.Authorization;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;
using Lattice.AI.Runtime.Telemetry;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Orchestration.API.AI.Api;
using Orchestration.API.AI.Telemetry;

namespace Orchestration.API.Tests.AI.Api;

public sealed class EngineeringImpactControllerTests
{
    [Fact]
    public async Task AnswerPropagatesPreviousResponseIdAndOmitsItFromFullPayloadTrace()
    {
        var authorization = new AuthorizationContext(
            new AuthorizationScope(
                "tenant-1",
                "subject-1",
                "policy-1",
                "decision-1",
                new HashSet<string> { "impact-answer" },
                DateTimeOffset.UtcNow.AddMinutes(5)),
            "signed-token",
            DateTimeOffset.UtcNow.AddMinutes(5));
        var authorizationProvider = new RecordingAuthorizationProvider(authorization);
        var impactService = new RecordingImpactAnswerService();
        var trace = new RecordingExecutionTrace();
        var controller = new EngineeringImpactController(
            authorizationProvider,
            impactService,
            NullAiRuntimeTelemetry.Instance,
            trace,
            Options.Create(new CopilotExecutionTraceOptions
            {
                Enabled = true,
                FullPayloadTraceEnabled = true
            }),
            new TestHostEnvironment())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity()),
                    TraceIdentifier = "trace-1"
                }
            }
        };
        controller.HttpContext.Request.Headers["X-Copilot-Diagnostic-Detail"] = "full";

        var action = await controller.Answer(
            new ImpactAnswerRequestDto
            {
                InvestigationId = "investigation-1",
                Question = "What changed?",
                ConversationId = "conversation-1",
                PreviousResponseId = "resp_previous"
            },
            CancellationToken.None);

        Assert.Equal("resp_previous", impactService.LastRequest?.PreviousResponseId);
        var ok = Assert.IsType<OkObjectResult>(action.Result);
        var result = Assert.IsType<ImpactAnswerResult>(ok.Value);
        Assert.Equal("resp_provider", result.ProviderResponseId);
        Assert.Contains(trace.Events, traceEvent => traceEvent.FullPayload is not null);
        Assert.All(trace.Events, traceEvent =>
        {
            if (traceEvent.FullPayload is { } payload)
            {
                Assert.False(payload.TryGetProperty("ProviderResponseId", out _));
                Assert.False(payload.TryGetProperty("providerResponseId", out _));
                Assert.DoesNotContain("resp_previous", payload.GetRawText());
                Assert.DoesNotContain("resp_provider", payload.GetRawText());
            }
        });
    }

    [Fact]
    public void PreviousResponseIdValidationAllowsOneTo256Characters()
    {
        var dto = new ImpactAnswerRequestDto
        {
            InvestigationId = "investigation-1",
            Question = "What changed?",
            PreviousResponseId = new string('r', 256)
        };
        var validationResults = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        Assert.True(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
            dto,
            new System.ComponentModel.DataAnnotations.ValidationContext(dto),
            validationResults,
            validateAllProperties: true));
    }

    private sealed class RecordingAuthorizationProvider(AuthorizationContext authorization)
        : IAuthorizationContextProvider
    {
        public Task<AuthorizationContextResult> CreateAsync(
            ClaimsPrincipal principal,
            string investigationId,
            RuntimeRequestContext requestContext,
            CancellationToken cancellationToken) =>
            Task.FromResult<AuthorizationContextResult>(
                new AuthorizationContextResult.Authorized(authorization));
    }

    private sealed class RecordingImpactAnswerService : IImpactAnswerService
    {
        public ImpactAnswerRequest? LastRequest { get; private set; }

        public Task<ImpactAnswerResult> AnswerAsync(
            ImpactAnswerRequest request,
            AuthorizationContext authorization,
            RuntimeRequestContext requestContext,
            CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(new ImpactAnswerResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Answer,
                "Answer",
                Array.Empty<AnswerImpact>(),
                Array.Empty<EvidenceSourceReference>(),
                Array.Empty<ValidationIssue>(),
                "package-1")
            {
                ProviderResponseId = "resp_provider"
            });
        }
    }

    private sealed class RecordingExecutionTrace : ICopilotExecutionTrace
    {
        public List<CopilotExecutionTraceEvent> Events { get; } = [];

        public void Write(CopilotExecutionTraceEvent traceEvent) => Events.Add(traceEvent);
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "Orchestration.API.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } =
            new PhysicalFileProvider(AppContext.BaseDirectory);
    }
}
