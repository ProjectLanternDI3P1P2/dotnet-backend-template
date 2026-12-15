using Dungeon.Application.Features.EncounterUseCase.ResolveEncounter;
using Dungeon.Application.Messaging;
using Dungeon.Contracts.Events.V1;
using Dungeon.Domain.Entities;
using Google.Protobuf;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Dungeon.Infrastructure.Messaging;

/// <summary>RabbitMQ adapter for the broker-independent message publisher seam.</summary>
public sealed class RabbitMqMessagePublisher(
    IOptions<RabbitMqOptions> options,
    ILogger<RabbitMqMessagePublisher> logger
) : IMessagePublisher
{
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(15);

    public async Task PublishAsync(MessageEnvelope message, CancellationToken cancellationToken)
    {
        RabbitMqOptions settings = options.Value;
        ConnectionFactory factory = CreateConnectionFactory(settings);

        await using IConnection connection = await factory.CreateConnectionAsync(cancellationToken);
        await using IChannel channel = await connection.CreateChannelAsync(
            cancellationToken: cancellationToken
        );
        await DeclareExchangeAsync(channel, settings.ExchangeName, cancellationToken);

        MessageEnvelopeMessage envelope = new()
        {
            MessageId = message.MessageId.ToString(),
            CorrelationId = message.CorrelationId,
            CausationId = message.CausationId ?? string.Empty,
            Type = message.Type,
            Version = message.Version,
            OccurredAtUtc = message.OccurredAtUtc.ToString("O"),
            Producer = message.Producer,
            Payload = ByteString.CopyFrom(message.Payload.Span),
        };

        await channel.BasicPublishAsync(
            settings.ExchangeName,
            $"{message.Type}.v{message.Version}",
            mandatory: true,
            body: envelope.ToByteArray(),
            cancellationToken: cancellationToken
        );

        logger.LogInformation(
            "Published integration message {MessageType} with id {MessageId}",
            message.Type,
            message.MessageId
        );
    }

    public async Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(PublishTimeout);
        CancellationToken publishToken = timeout.Token;

        RabbitMqOptions settings = options.Value;
        ConnectionFactory factory = CreateConnectionFactory(settings);
        factory.AutomaticRecoveryEnabled = false;
        factory.RequestedConnectionTimeout = PublishTimeout;
        factory.HandshakeContinuationTimeout = PublishTimeout;
        factory.ContinuationTimeout = PublishTimeout;

        await using IConnection connection = await factory.CreateConnectionAsync(publishToken);
        await using IChannel channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true
            ),
            cancellationToken: publishToken
        );
        // The collection exchange has a wildcard binding for GameEventEnvelope only.
        string exchange =
            message.RoutingKey == CombatResolvedMessage.RoutingKey
                ? settings.ProgressionExchangeName
                : settings.ExchangeName;
        await DeclareExchangeAsync(channel, exchange, publishToken);

        string messageId = message.MessageId.ToString("D");
        var properties = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/x-protobuf",
            MessageId = messageId,
        };
        await channel.BasicPublishAsync(
            exchange,
            message.RoutingKey,
            mandatory: true,
            basicProperties: properties,
            body: message.Body,
            cancellationToken: publishToken
        );

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Confirmed publication of {RoutingKey} with message {MessageId}",
                message.RoutingKey,
                messageId
            );
        }
    }

    private static ConnectionFactory CreateConnectionFactory(RabbitMqOptions settings) =>
        new()
        {
            HostName = settings.HostName,
            Port = settings.Port,
            VirtualHost = settings.VirtualHost,
            UserName = settings.UserName,
            Password = settings.Password,
        };

    private static Task DeclareExchangeAsync(
        IChannel channel,
        string exchangeName,
        CancellationToken cancellationToken
    ) =>
        channel.ExchangeDeclareAsync(
            exchangeName,
            ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken
        );
}
