using Dungeon.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dungeon.Infrastructure.Persistence.Configurations;

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_message");
        builder.HasKey(message => message.MessageId);
        builder.Property(message => message.MessageId).HasColumnName("message_id");
        builder
            .Property(message => message.RoutingKey)
            .HasColumnName("routing_key")
            .HasMaxLength(160);
        builder.Property(message => message.OccurredAt).HasColumnName("occurred_at");
        builder.Property(message => message.Body).HasColumnName("body");
        builder.Property(message => message.Attempts).HasColumnName("attempts");
        builder.Property(message => message.PublishedAt).HasColumnName("published_at");
        builder
            .HasIndex(message => new
            {
                message.Attempts,
                message.OccurredAt,
                message.MessageId,
            })
            .HasFilter("published_at IS NULL");
    }
}
