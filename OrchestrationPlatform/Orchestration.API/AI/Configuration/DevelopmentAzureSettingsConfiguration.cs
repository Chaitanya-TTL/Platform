using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Orchestration.API.AI.Configuration;

public static class DevelopmentAzureSettingsConfiguration
{
    private static readonly HashSet<string> SupportedSettings = new(StringComparer.Ordinal)
    {
        "AZURE_OPENAI_ENDPOINT",
        "AZURE_OPENAI_DEPLOYMENT",
        "AZURE_OPENAI_API_KEY"
    };

    public static void AddFrontendEnvFile(
        IConfigurationManager configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        if (!environment.IsDevelopment())
        {
            return;
        }

        var envFilePaths = new[]
        {
            Path.Combine(environment.ContentRootPath, "frontend", ".env"),
            Path.Combine(environment.ContentRootPath, "..", "frontend", ".env")
        };
        var envFilePath = envFilePaths.FirstOrDefault(File.Exists);
        if (envFilePath is null)
        {
            return;
        }

        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(envFilePath))
        {
            var entry = line.Trim();
            if (entry.Length == 0 || entry[0] == '#')
            {
                continue;
            }

            var separator = entry.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            var key = entry[..separator].Trim();
            if (!SupportedSettings.Contains(key) || !string.IsNullOrWhiteSpace(configuration[key]))
            {
                continue;
            }

            var value = Unquote(entry[(separator + 1)..].Trim());
            if (!string.IsNullOrWhiteSpace(value))
            {
                values[key] = value;
            }
        }

        if (values.Count > 0)
        {
            configuration.AddInMemoryCollection(values);
        }
    }

    private static string Unquote(string value)
    {
        if (value.Length >= 2 &&
            ((value[0] == '"' && value[^1] == '"') ||
             (value[0] == '\'' && value[^1] == '\'')))
        {
            return value[1..^1];
        }

        return value;
    }
}
