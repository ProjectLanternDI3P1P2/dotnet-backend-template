namespace Dungeon.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public bool Enabled { get; init; }
    public string HostName { get; init; } = "localhost";
    public int Port { get; init; } = 5672;
    public string VirtualHost { get; init; } = "/";
    public string UserName { get; init; } = "guest";

    /// <summary>No default: a deployed broker gets its password from a secret, never from code.</summary>
    public string Password { get; init; } = string.Empty;
    public string ExchangeName { get; init; } = "dungeon.events";
    public string ProgressionExchangeName { get; init; } = "dungeon.progression";
}
