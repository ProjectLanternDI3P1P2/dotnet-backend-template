using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Player.Domain.Entities;

namespace Player.Infrastructure.Persistence.Configurations;

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_message");
        builder.HasKey(message => message.MessageId);
        builder
            .Property(message => message.MessageId)
            .HasColumnName("message_id")
            .ValueGeneratedNever();
        builder.Property(message => message.TransactionId).HasColumnName("transaction_id");
        builder
            .Property(message => message.RoutingKey)
            .HasColumnName("routing_key")
            .HasMaxLength(255);
        builder.Property(message => message.OccurredAt).HasColumnName("occurred_at");
        builder.Property(message => message.Body).HasColumnName("body");
        builder.Property(message => message.PublishedAt).HasColumnName("published_at");
        builder.Property(message => message.Attempts).HasColumnName("attempts");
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
