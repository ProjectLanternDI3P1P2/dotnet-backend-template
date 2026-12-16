namespace Player.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public bool Enabled { get; init; }
    public string HostName { get; init; } = "localhost";
    public int Port { get; init; } = 5672;
    public string VirtualHost { get; init; } = "/";
    public string UserName { get; init; } = "guest";
    public string Password { get; init; } = "guest";
    public string ExchangeName { get; init; } = "player.events";

    /// <summary>Exchange where Dungeon publishes, read for the end of the runs.</summary>
    public string DungeonExchangeName { get; init; } = "dungeon.events";

    /// <summary>Player's own queue of run ends, declared and bound by Player.</summary>
    public string DungeonRunEndedQueueName { get; init; } = "player.dungeon-run-ended";
    public string LevelUpQueueName { get; init; } = "player.level-up";
}
