using Dungeon.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dungeon.Infrastructure.Persistence.Configurations;

public sealed class DungeonCommandReceiptConfiguration
    : IEntityTypeConfiguration<DungeonCommandReceipt>
{
    public void Configure(EntityTypeBuilder<DungeonCommandReceipt> builder)
    {
        builder.ToTable("DungeonCommandReceipts");
        builder.HasKey(receipt => new { receipt.RunId, receipt.CommandId });
        builder.Property(receipt => receipt.Request).HasMaxLength(64).IsRequired();
        builder
            .HasOne<DungeonRun>()
            .WithMany()
            .HasForeignKey(receipt => receipt.RunId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
