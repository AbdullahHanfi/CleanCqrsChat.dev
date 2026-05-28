using Domain.Entities;
using Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class MessageReactionConfiguration : IEntityTypeConfiguration<MessageReaction>
{
    public void Configure(EntityTypeBuilder<MessageReaction> builder)
    {
        // Shadow property for foreign key
        builder.Property<Guid>("MessageId");

        // Composite PK using shadow MessageId, UserId, and Emoji
        builder.HasKey("MessageId", "UserId", "Emoji");

        builder.Property(mr => mr.Emoji)
            .IsRequired()
            .HasMaxLength(32);

        builder.HasOne<Message>()
            .WithMany(m => m.Reactions)
            .HasForeignKey("MessageId")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(mr => mr.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
