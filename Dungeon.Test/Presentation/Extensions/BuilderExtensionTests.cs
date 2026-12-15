using Dungeon.Presentation.Extensions;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Dungeon.Test.Presentation.Extensions;

public class BuilderExtensionTests
{
    [Fact]
    public async Task ConfigureApi_ProductionWithoutRedis_AllowsMigrationStartup()
    {
        WebApplicationBuilder builder = CreateBuilder(Environments.Production);

        Action configure = () => builder.ConfigureApi();

        configure.Should().NotThrow();
        await builder.Build().DisposeAsync();
    }

    [Fact]
    public async Task EnsureRedisBackplaneConfigured_ProductionWithoutRedis_RefusesApiStartup()
    {
        WebApplicationBuilder builder = CreateBuilder(Environments.Production);
        builder.ConfigureApi();
        await using WebApplication app = builder.Build();

        Action validate = () => app.EnsureRedisBackplaneConfigured();

        validate
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage("ConnectionStrings:Redis is required in Production*");
    }

    [Fact]
    public async Task EnsureRedisBackplaneConfigured_ProductionWithRedis_AllowsApiStartup()
    {
        WebApplicationBuilder builder = CreateBuilder(Environments.Production);
        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Redis"] = "redis:6379,abortConnect=false",
            }
        );
        builder.ConfigureApi();
        await using WebApplication app = builder.Build();

        Action validate = () => app.EnsureRedisBackplaneConfigured();

        validate.Should().NotThrow();
    }

    [Fact]
    public async Task EnsureRedisBackplaneConfigured_DevelopmentWithoutRedis_AllowsApiStartup()
    {
        WebApplicationBuilder builder = CreateBuilder(Environments.Development);
        builder.ConfigureApi();
        await using WebApplication app = builder.Build();

        Action validate = () => app.EnsureRedisBackplaneConfigured();

        validate.Should().NotThrow();
    }

    private static WebApplicationBuilder CreateBuilder(string environmentName) =>
        WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = environmentName }
        );
}
