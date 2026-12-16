using Dungeon.Application.Messaging;
using Dungeon.Infrastructure.Messaging;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dungeon.Test.Infrastructure.Messaging;

public class MessagingServiceRegistrationTests
{
    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void AddMessaging_EnabledWithoutPassword_RefusesToStart()
    {
        // Arrange: a deployment that forgot its broker secret.
        IConfiguration configuration = Configuration(new() { ["RabbitMq:Enabled"] = "true" });

        // Act
        Action register = () => new ServiceCollection().AddMessaging(configuration);

        // Assert: no fallback on a well-known password.
        register
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage("RabbitMq:Password is required when enabled.");
    }

    [Fact]
    public void AddMessaging_DisabledWithoutPassword_StartsWithoutBroker()
    {
        // Arrange: the default configuration, RabbitMQ off and no password anywhere.
        IConfiguration configuration = Configuration([]);

        // Act
        Action register = () => new ServiceCollection().AddMessaging(configuration);

        // Assert
        register.Should().NotThrow();
    }

    [Fact]
    public void AddMessaging_EnabledWithPassword_RegistersTheBrokerPublisher()
    {
        // Arrange
        IConfiguration configuration = Configuration(
            new() { ["RabbitMq:Enabled"] = "true", ["RabbitMq:Password"] = "from-a-secret" }
        );

        // Act
        IServiceCollection services = new ServiceCollection().AddMessaging(configuration);

        // Assert
        services
            .Should()
            .Contain(descriptor => descriptor.ServiceType == typeof(RabbitMqMessagePublisher));
    }
}
