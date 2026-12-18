#pragma warning disable OPENAI001

using Lattice.AI.Runtime.Azure.Models;
using Lattice.AI.Runtime.Contracts.Generation;
using Lattice.AI.Runtime.Contracts.Requests;
using Microsoft.Extensions.Options;
using OpenAI.Responses;
using System.ClientModel;
using System.ClientModel.Primitives;
using System.Net;
using System.Text.Json;

namespace Lattice.AI.Runtime.Tests.Generation;

public sealed class ModelGatewayTests
{
    [Fact]
    public async Task GenerateAsync_SendsResponsesV1RequestAndMapsTextAndUsage()
    {
        var handler = new StubHttpMessageHandler(_ => Task.FromResult(Response(
            """{"id":"resp_1","object":"response","status":"completed","output":[{"type":"message","id":"msg_1","status":"completed","role":"assistant","content":[{"type":"output_text","text":"{\"schemaVersion\":\"answer-v1\"}","annotations":[]}]}],"usage":{"input_tokens":17,"output_tokens":9,"total_tokens":26}}""")));
        var responsesClient = CreateResponsesClient(handler);
        var constructor = typeof(AzureOpenAiModelGateway).GetConstructor(
            [typeof(ResponsesClient), typeof(IOptions<AiRuntimeOptions>)]);
        Assert.NotNull(constructor);
        var gateway = (AzureOpenAiModelGateway)constructor.Invoke(
            [responsesClient, Options.Create(CreateOptions())]);
        var request = Request() with
        {
            Messages =
            [
                new ModelMessage("system", "system policy"),
                new ModelMessage("user", "prior user question"),
                new ModelMessage("assistant", "prior assistant answer"),
                new ModelMessage("user", "current question")
            ]
        };

        var response = await gateway.GenerateAsync(request, CancellationToken.None);

        Assert.Same(request.RequestContext, response.RequestContext);
        Assert.Equal("azure-openai", response.Provider);
        Assert.Equal("deployment-v1", response.Model);
        Assert.Equal("""{"schemaVersion":"answer-v1"}""", response.Content);
        Assert.Equal(17, response.InputTokens);
        Assert.Equal(9, response.OutputTokens);
        Assert.Equal("resp_1", response.ProviderResponseId);
        Assert.Equal("https://example.openai.azure.com/openai/v1/responses", handler.RequestUri?.ToString());
        using var payload = JsonDocument.Parse(handler.RequestBody!);
        Assert.Equal("deployment-v1", payload.RootElement.GetProperty("model").GetString());
        Assert.True(payload.RootElement.GetProperty("store").GetBoolean());
        Assert.False(payload.RootElement.TryGetProperty("previous_response_id", out _));
        var input = payload.RootElement.GetProperty("input");
        Assert.Equal(
            new[] { "system", "user", "assistant", "user" },
            input.EnumerateArray().Select(item => item.GetProperty("role").GetString()));
        Assert.Equal(
            new[] { "system policy", "prior user question", "prior assistant answer", "current question" },
            input.EnumerateArray().Select(item =>
                item.GetProperty("content").EnumerateArray().Single().GetProperty("text").GetString()));
        Assert.Equal("json_object", payload.RootElement.GetProperty("text").GetProperty("format").GetProperty("type").GetString());
        Assert.Equal(256, payload.RootElement.GetProperty("max_output_tokens").GetInt32());
    }

    [Fact]
    public async Task GenerateAsync_SendsPreviousResponseIdWhenProvided()
    {
        var handler = new StubHttpMessageHandler(_ => Task.FromResult(Response(
            """{"id":"resp_2","object":"response","status":"completed","output":[{"type":"message","id":"msg_2","status":"completed","role":"assistant","content":[{"type":"output_text","text":"{\"schemaVersion\":\"answer-v1\"}","annotations":[]}]}],"usage":{"input_tokens":17,"output_tokens":9,"total_tokens":26}}""")));
        var gateway = CreateGateway(handler);
        var request = Request() with { PreviousResponseId = "resp_previous" };

        var response = await gateway.GenerateAsync(request, CancellationToken.None);

        Assert.Equal("resp_2", response.ProviderResponseId);
        using var payload = JsonDocument.Parse(handler.RequestBody!);
        Assert.Equal("resp_previous", payload.RootElement.GetProperty("previous_response_id").GetString());
    }

    [Fact]
    public async Task GenerateAsync_RejectsWhitespacePreviousResponseId()
    {
        var handler = new StubHttpMessageHandler(_ => Task.FromResult(Response(
            """{"id":"resp_2","object":"response","status":"completed","output":[{"type":"message","id":"msg_2","status":"completed","role":"assistant","content":[{"type":"output_text","text":"{\"schemaVersion\":\"answer-v1\"}","annotations":[]}]}],"usage":{"input_tokens":17,"output_tokens":9,"total_tokens":26}}""")));
        var gateway = CreateGateway(handler);
        var request = Request() with { PreviousResponseId = "  " };

        await Assert.ThrowsAsync<ArgumentException>(() =>
            gateway.GenerateAsync(request, CancellationToken.None));

        Assert.Null(handler.RequestUri);
    }

    [Fact]
    public async Task GenerateAsync_RejectsCompletedResponseWithoutProviderResponseId()
    {
        var handler = new StubHttpMessageHandler(_ => Task.FromResult(Response(
            """{"object":"response","status":"completed","output":[{"type":"message","id":"msg_2","status":"completed","role":"assistant","content":[{"type":"output_text","text":"{\"schemaVersion\":\"answer-v1\"}","annotations":[]}]}],"usage":{"input_tokens":17,"output_tokens":9,"total_tokens":26}}""")));
        var gateway = CreateGateway(handler);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            gateway.GenerateAsync(Request(), CancellationToken.None));
    }

    [Fact]
    public void ProviderResponseIds_AreExcludedFromSerialization()
    {
        var request = Request() with { PreviousResponseId = "resp_private" };
        var response = new ModelResponse(
            request.RequestContext,
            "response",
            "azure-openai",
            "deployment-v1",
            null,
            1,
            1,
            TimeSpan.Zero)
        {
            ProviderResponseId = "resp_private"
        };

        using var serializedRequest = JsonDocument.Parse(JsonSerializer.Serialize(request));
        using var serializedResponse = JsonDocument.Parse(JsonSerializer.Serialize(response));

        Assert.False(serializedRequest.RootElement.TryGetProperty(nameof(ModelRequest.PreviousResponseId), out _));
        Assert.False(serializedResponse.RootElement.TryGetProperty(nameof(ModelResponse.ProviderResponseId), out _));
    }

    [Fact]
    public async Task GenerateAsync_RejectsIncompleteResponses()
    {
        var handler = new StubHttpMessageHandler(_ => Task.FromResult(Response(
            """{"id":"resp_2","object":"response","status":"incomplete","incomplete_details":{"reason":"max_output_tokens"},"output":[{"type":"message","id":"msg_2","status":"incomplete","role":"assistant","content":[{"type":"output_text","text":"partial"}]}],"usage":{"input_tokens":17,"output_tokens":256,"total_tokens":273}}""")));
        var responsesClient = CreateResponsesClient(handler);
        var constructor = typeof(AzureOpenAiModelGateway).GetConstructor(
            [typeof(ResponsesClient), typeof(IOptions<AiRuntimeOptions>)]);
        Assert.NotNull(constructor);
        var gateway = (AzureOpenAiModelGateway)constructor.Invoke(
            [responsesClient, Options.Create(CreateOptions())]);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            gateway.GenerateAsync(Request(), CancellationToken.None));
    }

    [Fact]
    public async Task GenerateAsync_PassesCancellationToProvider()
    {
        using var cancellation = new CancellationTokenSource();
        CancellationToken observedToken = default;
        var handler = new StubHttpMessageHandler((_, token) =>
        {
            observedToken = token;
            cancellation.Cancel();
            return Task.FromCanceled<HttpResponseMessage>(token);
        });
        var gateway = CreateGateway(handler);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            gateway.GenerateAsync(Request(), cancellation.Token));

        Assert.True(observedToken.IsCancellationRequested);
    }

    [Fact]
    public async Task GenerateAsync_PassesProviderFailureThroughUnwrapped()
    {
        var providerError = new InvalidOperationException("provider unavailable");
        var handler = new StubHttpMessageHandler((_, _) => Task.FromException<HttpResponseMessage>(providerError));
        var gateway = CreateGateway(handler);

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            gateway.GenerateAsync(Request(), CancellationToken.None));

        Assert.Same(providerError, actual);
    }

    [Fact]
    public async Task GenerateAsync_WrapsProviderHttpFailureWithoutExposingResponseBody()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("AZURE_PRIVATE_MARKER")
            }));
        var gateway = CreateGateway(handler);

        var actual = await Assert.ThrowsAsync<HttpRequestException>(() =>
            gateway.GenerateAsync(Request(), CancellationToken.None));

        Assert.DoesNotContain("AZURE_PRIVATE_MARKER", actual.Message, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.InternalServerError, actual.StatusCode);
    }

    [Fact]
    public async Task GenerateAsync_RejectsEmptyProviderResponse()
    {
        var handler = new StubHttpMessageHandler(_ => Task.FromResult(Response(
            """{"id":"resp_empty","object":"response","status":"completed","output":[],"usage":{"input_tokens":17,"output_tokens":0,"total_tokens":17}}""")));
        var gateway = CreateGateway(handler);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            gateway.GenerateAsync(Request(), CancellationToken.None));
    }

    [Theory]
    [InlineData(0, 256)]
    [InlineData(121, 256)]
    [InlineData(30, 0)]
    [InlineData(30, 8193)]
    public void Constructor_RejectsUnboundedTimeoutOrTokenConfiguration(int timeoutSeconds, int maxOutputTokens)
    {
        var options = CreateOptions();
        options.TimeoutSeconds = timeoutSeconds;
        options.MaxOutputTokens = maxOutputTokens;

        Assert.Throws<InvalidOperationException>(() =>
            CreateGateway(new StubHttpMessageHandler(_ => throw new InvalidOperationException()), options));
    }

    [Theory]
    [InlineData(-1, 256)]
    [InlineData(256, 256)]
    [InlineData(255, 256)]
    public void Constructor_RejectsMissingOrInvalidInputTokenAllowance(int maxInputTokens, int maxOutputTokens)
    {
        var options = CreateOptions();
        options.MaxInputTokens = maxInputTokens;
        options.MaxOutputTokens = maxOutputTokens;

        Assert.Throws<InvalidOperationException>(() =>
            CreateGateway(new StubHttpMessageHandler(_ => throw new InvalidOperationException()), options));
    }

    [Fact]
    public void Constructor_RejectsUnconfiguredDefaultInputTokenAllowance()
    {
        var options = CreateOptions();
        options.MaxInputTokens = default;

        Assert.Equal(0, options.MaxInputTokens);
        Assert.Throws<InvalidOperationException>(() =>
            CreateGateway(new StubHttpMessageHandler(_ => throw new InvalidOperationException()), options));
    }

    [Theory]
    [InlineData(257, 256)]
    [InlineData(131072, 8192)]
    [InlineData(int.MaxValue, 8192)]
    public void Constructor_AcceptsValidInputTokenAllowance(int maxInputTokens, int maxOutputTokens)
    {
        var options = CreateOptions();
        options.MaxInputTokens = maxInputTokens;
        options.MaxOutputTokens = maxOutputTokens;

        var gateway = CreateGateway(
            new StubHttpMessageHandler(_ => throw new InvalidOperationException()),
            options);

        Assert.NotNull(gateway);
    }

    private static ModelRequest Request() => new(
        new RuntimeRequestContext("request-1", "trace-1", "parent-1", "conversation-1"),
        "engineering-impact",
        "v1",
        "package-1",
        "model-config",
        [
            new ModelMessage("system", "instructions"),
            new ModelMessage("user", """{"investigationId":"investigation-1"}""")
        ],
        "answer-v1");

    private static AiRuntimeOptions CreateOptions() => new()
    {
        Endpoint = "https://example.openai.azure.com",
        DeploymentName = "deployment-v1",
        TimeoutSeconds = 30,
        MaxOutputTokens = 256,
        MaxInputTokens = 4096
    };

    private static AzureOpenAiModelGateway CreateGateway(
        HttpMessageHandler handler,
        AiRuntimeOptions? options = null)
    {
        return new AzureOpenAiModelGateway(
            CreateResponsesClient(handler),
            Options.Create(options ?? CreateOptions()));
    }

    private static ResponsesClient CreateResponsesClient(HttpMessageHandler handler)
    {
        var options = new ResponsesClientOptions
        {
            Endpoint = new Uri("https://example.openai.azure.com/openai/v1"),
            Transport = new HttpClientPipelineTransport(new HttpClient(handler))
        };
        return new ResponsesClient(new ApiKeyCredential("unit-test-key"), options);
    }

    private static HttpResponseMessage Response(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body)
    };

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;

        public StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send)
            : this((request, _) => send(request))
        {
        }

        public StubHttpMessageHandler(
            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        {
            _send = send;
        }

        public Uri? RequestUri { get; private set; }

        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            RequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return await _send(request, cancellationToken);
        }
    }
}
