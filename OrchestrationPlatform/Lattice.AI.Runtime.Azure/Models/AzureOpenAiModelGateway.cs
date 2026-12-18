#pragma warning disable OPENAI001

using System.ClientModel;
using System.Diagnostics;
using System.Net;
using Azure;
using Azure.Identity;
using Lattice.AI.Runtime.Contracts.Generation;
using Lattice.AI.Runtime.Generation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenAI.Responses;
using System.ClientModel.Primitives;

namespace Lattice.AI.Runtime.Azure.Models;

public sealed class AzureOpenAiModelGateway : IModelGateway
{
    private readonly ResponsesClient _responsesClient;
    private readonly AiRuntimeOptions _options;

    public AzureOpenAiModelGateway(IOptions<AiRuntimeOptions> options)
        : this(CreateResponsesClient(options), options)
    {
    }

    public AzureOpenAiModelGateway(
        IOptions<AiRuntimeOptions> options,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<AzureOpenAiModelGateway> logger)
        : this(CreateResponsesClient(options, configuration, environment, logger), options)
    {
    }

    public AzureOpenAiModelGateway(ResponsesClient responsesClient, IOptions<AiRuntimeOptions> options)
    {
        ArgumentNullException.ThrowIfNull(responsesClient);
        ArgumentNullException.ThrowIfNull(options);
        options.Value.Validate();

        _responsesClient = responsesClient;
        _options = options.Value;
    }

    public async Task<ModelResponse> GenerateAsync(ModelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.RequestContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ModelConfigurationId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ContextPackageId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.PromptBundleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.PromptBundleVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.OutputSchemaVersion);
        ArgumentNullException.ThrowIfNull(request.Messages);
        if (request.PreviousResponseId is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(request.PreviousResponseId);
        }
        cancellationToken.ThrowIfCancellationRequested();

        var responseOptions = new CreateResponseOptions
        {
            Model = _options.DeploymentName,
            MaxOutputTokenCount = _options.MaxOutputTokens,
            StoredOutputEnabled = true,
            TextOptions = new ResponseTextOptions
            {
                TextFormat = ResponseTextFormat.CreateJsonObjectFormat()
            }
        };
        if (request.PreviousResponseId is not null)
        {
            responseOptions.PreviousResponseId = request.PreviousResponseId;
        }
        foreach (var message in request.Messages)
        {
            ArgumentNullException.ThrowIfNull(message);
            responseOptions.InputItems.Add(message.Role switch
            {
                "system" => ResponseItem.CreateSystemMessageItem(message.Content),
                "user" => ResponseItem.CreateUserMessageItem(message.Content),
                "assistant" => ResponseItem.CreateAssistantMessageItem(message.Content),
                _ => throw new ArgumentException($"Unsupported model message role '{message.Role}'.", nameof(request))
            });
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(_options.TimeoutSeconds));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var stopwatch = Stopwatch.StartNew();
        ResponseResult response;
        try
        {
            response = await _responsesClient.CreateResponseAsync(responseOptions, linked.Token).ConfigureAwait(false);
        }
        catch (ClientResultException exception)
        {
            HttpStatusCode? statusCode = exception.Status is >= 100 and <= 599
                ? (HttpStatusCode)exception.Status
                : null;
            throw new HttpRequestException(
                HttpRequestError.Unknown,
                "Azure OpenAI returned a provider error.",
                exception,
                statusCode);
        }
        catch (global::Azure.RequestFailedException exception)
        {
            throw new HttpRequestException(
                HttpRequestError.Unknown,
                "Azure OpenAI returned a provider error.",
                exception);
        }
        catch (AuthenticationFailedException exception)
        {
            throw new HttpRequestException(
                HttpRequestError.Unknown,
                "Azure OpenAI authentication failed.",
                exception);
        }
        stopwatch.Stop();
        if (!string.Equals(response.Status.ToString(), "Completed", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Azure OpenAI returned an incomplete model response.");
        }
        if (string.IsNullOrWhiteSpace(response.Id))
        {
            throw new InvalidOperationException("Azure OpenAI returned a response without a provider response ID.");
        }

        var responseText = response.GetOutputText();
        if (string.IsNullOrWhiteSpace(responseText))
        {
            throw new InvalidOperationException("Azure OpenAI returned an empty model response.");
        }

        return new ModelResponse(
            request.RequestContext,
            responseText,
            "azure-openai",
            response.Model ?? _options.DeploymentName,
            null,
            ToTokenCount(response.Usage?.InputTokenCount),
            ToTokenCount(response.Usage?.OutputTokenCount),
            stopwatch.Elapsed)
        {
            ProviderResponseId = response.Id
        };
    }

    private static ResponsesClient CreateResponsesClient(IOptions<AiRuntimeOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Value.Validate();
        var endpoint = ResponsesEndpoint(options.Value.Endpoint);
        var authenticationPolicy = new BearerTokenPolicy(
            new DefaultAzureCredential(),
            "https://ai.azure.com/.default");
        return new ResponsesClient(
            authenticationPolicy,
            new ResponsesClientOptions { Endpoint = endpoint });
    }

    private static ResponsesClient CreateResponsesClient(
        IOptions<AiRuntimeOptions> options,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<AzureOpenAiModelGateway> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(logger);
        options.Value.Validate();

        var endpoint = ResponsesEndpoint(options.Value.Endpoint);
        var apiKey = environment.IsDevelopment()
            ? configuration["AZURE_OPENAI_API_KEY"]?.Trim()
            : null;
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            logger.LogInformation(
                "Azure OpenAI credential provider path: {CredentialProviderPath}",
                "DevelopmentApiKey");
            return new ResponsesClient(
                new ApiKeyCredential(apiKey),
                new ResponsesClientOptions { Endpoint = endpoint });
        }

        logger.LogInformation(
            "Azure OpenAI credential provider path: {CredentialProviderPath}",
            "DefaultAzureCredential");
        return new ResponsesClient(
            new BearerTokenPolicy(
                new DefaultAzureCredential(),
                "https://ai.azure.com/.default"),
            new ResponsesClientOptions { Endpoint = endpoint });
    }

    private static Uri ResponsesEndpoint(string endpoint)
    {
        return new Uri($"{endpoint.TrimEnd('/')}/openai/v1", UriKind.Absolute);
    }

    private static int? ToTokenCount(long? count)
    {
        return count is >= 0 and <= int.MaxValue ? (int)count.Value : null;
    }
}
