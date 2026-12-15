using Leaderboard.Contracts.Collection.V1;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Player.Application.Features.GameSessionUseCase.CloseEndedRun;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Player.Infrastructure.Messaging;

/// <summary>
/// Reads <c>dungeon.dungeon-run-ended.v1</c> and closes the game session of the run
/// (ADR-GLOB-011). Every replica consumes the same queue; closing twice changes nothing.
/// </summary>
public sealed class DungeonRunEndedConsumer(
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqOptions> options,
    ILogger<DungeonRunEndedConsumer> logger
) : BackgroundService
{
    public const string RoutingKey = "dungeon.dungeon-run-ended.v1";
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeUntilDisconnectedAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Consuming {RoutingKey} failed", RoutingKey);
            }

            await Task.Delay(RetryDelay, stoppingToken);
        }
    }

    /// <summary>
    /// The command carried by a delivery, or null when it is not a valid run end: such a
    /// message can never succeed and is dropped instead of being redelivered forever.
    /// </summary>
    public static CloseEndedRunCommand? ToCommand(ReadOnlyMemory<byte> body)
    {
        GameEventEnvelope envelope;
        try
        {
            envelope = GameEventEnvelope.Parser.ParseFrom(body.Span);
        }
        catch (Google.Protobuf.InvalidProtocolBufferException)
        {
            return null;
        }

        if (
            envelope.PayloadCase != GameEventEnvelope.PayloadOneofCase.DungeonRunEnded
            || GameEventContract.Validate(envelope).Count != 0
        )
            return null;

        DungeonRunEnded ended = envelope.DungeonRunEnded;
        return new CloseEndedRunCommand(
            Guid.Parse(ended.GameSessionId),
            Guid.Parse(ended.DungeonId),
            ended.Outcome
        );
    }

    private async Task ConsumeUntilDisconnectedAsync(CancellationToken stoppingToken)
    {
        RabbitMqOptions settings = options.Value;
        ConnectionFactory factory = new()
        {
            HostName = settings.HostName,
            Port = settings.Port,
            VirtualHost = settings.VirtualHost,
            UserName = settings.UserName,
            Password = settings.Password,
            // The loop above reconnects and declares the queue again.
            AutomaticRecoveryEnabled = false,
        };

        await using IConnection connection = await factory.CreateConnectionAsync(stoppingToken);
        await using IChannel channel = await connection.CreateChannelAsync(
            cancellationToken: stoppingToken
        );
        await channel.QueueDeclareAsync(
            settings.DungeonRunEndedQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum" },
            cancellationToken: stoppingToken
        );
        await channel.QueueBindAsync(
            settings.DungeonRunEndedQueueName,
            settings.DungeonExchangeName,
            RoutingKey,
            cancellationToken: stoppingToken
        );
        await channel.BasicQosAsync(0, 1, false, stoppingToken);

        TaskCompletionSource disconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.ChannelShutdownAsync += (_, _) =>
        {
            disconnected.TrySetResult();
            return Task.CompletedTask;
        };

        AsyncEventingBasicConsumer consumer = new(channel);
        consumer.ReceivedAsync += (_, delivery) => HandleAsync(channel, delivery, stoppingToken);
        await channel.BasicConsumeAsync(
            settings.DungeonRunEndedQueueName,
            autoAck: false,
            consumer,
            stoppingToken
        );
        logger.LogInformation(
            "Consuming {RoutingKey} from {Queue}",
            RoutingKey,
            settings.DungeonRunEndedQueueName
        );

        await disconnected.Task.WaitAsync(stoppingToken);
    }

    private async Task HandleAsync(
        IChannel channel,
        BasicDeliverEventArgs delivery,
        CancellationToken stoppingToken
    )
    {
        CloseEndedRunCommand? command = ToCommand(delivery.Body);
        if (command is null)
        {
            logger.LogError(
                "Dropped invalid {RoutingKey} message {MessageId}",
                RoutingKey,
                delivery.BasicProperties.MessageId
            );
            await channel.BasicNackAsync(delivery.DeliveryTag, false, false, stoppingToken);
            return;
        }

        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            await scope
                .ServiceProvider.GetRequiredService<IMediator>()
                .Send(command, stoppingToken);
            await channel.BasicAckAsync(delivery.DeliveryTag, false, stoppingToken);
            logger.LogInformation(
                "Handled the end of run {DungeonRunId} of game session {GameSessionId}: {Outcome}",
                command.DungeonRunId,
                command.GameSessionId,
                command.Outcome
            );
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogWarning(
                exception,
                "Will retry the end of run {DungeonRunId} for game session {GameSessionId}",
                command.DungeonRunId,
                command.GameSessionId
            );
            // Paced so that a database outage does not spin through the redeliveries.
            await Task.Delay(RetryDelay, stoppingToken);
            await channel.BasicNackAsync(delivery.DeliveryTag, false, true, stoppingToken);
        }
    }
}
