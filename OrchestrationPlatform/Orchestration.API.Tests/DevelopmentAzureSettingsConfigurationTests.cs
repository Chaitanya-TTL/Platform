using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Orchestration.API.AI.Configuration;

namespace Orchestration.API.Tests;

public sealed class DevelopmentAzureSettingsConfigurationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LoadsOnlySupportedDevelopmentSettingsWithoutOverridingExistingConfiguration(
        bool contentRootIsApiProject)
    {
        var temporaryRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var contentRoot = contentRootIsApiProject
            ? Path.Combine(temporaryRoot, "Orchestration.API")
            : temporaryRoot;
        var frontendDirectory = Path.Combine(temporaryRoot, "frontend");
        Directory.CreateDirectory(contentRoot);
        Directory.CreateDirectory(frontendDirectory);
        File.WriteAllText(
            Path.Combine(frontendDirectory, ".env"),
            """
            AZURE_OPENAI_ENDPOINT="https://example.test"
            AZURE_OPENAI_DEPLOYMENT=deployment-from-file
            AZURE_OPENAI_API_KEY=key-from-file
            UNRELATED_SETTING=not-loaded
            """);

        try
        {
            var configuration = new ConfigurationManager();
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AZURE_OPENAI_API_KEY"] = "key-from-process"
            });
            var environment = new TestHostEnvironment(contentRoot, Environments.Development);

            DevelopmentAzureSettingsConfiguration.AddFrontendEnvFile(configuration, environment);

            Assert.Equal("https://example.test", configuration["AZURE_OPENAI_ENDPOINT"]);
            Assert.Equal("deployment-from-file", configuration["AZURE_OPENAI_DEPLOYMENT"]);
            Assert.Equal("key-from-process", configuration["AZURE_OPENAI_API_KEY"]);
            Assert.Null(configuration["UNRELATED_SETTING"]);
        }
        finally
        {
            Directory.Delete(temporaryRoot, recursive: true);
        }
    }

    [Fact]
    public void DoesNotLoadFrontendEnvFileOutsideDevelopment()
    {
        var temporaryRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var contentRoot = Path.Combine(temporaryRoot, "Orchestration.API");
        var frontendDirectory = Path.Combine(temporaryRoot, "frontend");
        Directory.CreateDirectory(contentRoot);
        Directory.CreateDirectory(frontendDirectory);
        File.WriteAllText(
            Path.Combine(frontendDirectory, ".env"),
            "AZURE_OPENAI_ENDPOINT=https://example.test");

        try
        {
            var configuration = new ConfigurationManager();
            var environment = new TestHostEnvironment(contentRoot, Environments.Production);

            DevelopmentAzureSettingsConfiguration.AddFrontendEnvFile(configuration, environment);

            Assert.Null(configuration["AZURE_OPENAI_ENDPOINT"]);
        }
        finally
        {
            Directory.Delete(temporaryRoot, recursive: true);
        }
    }

    private sealed class TestHostEnvironment(string contentRoot, string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = nameof(DevelopmentAzureSettingsConfigurationTests);

        public string ContentRootPath { get; set; } = contentRoot;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
