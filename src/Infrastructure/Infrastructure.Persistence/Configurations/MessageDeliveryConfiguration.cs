using Domain.Entities;
using Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class MessageDeliveryConfiguration : IEntityTypeConfiguration<MessageDelivery>
{
    public void Configure(EntityTypeBuilder<MessageDelivery> builder)
    {
        // Shadow property for foreign key
        builder.Property<Guid>("MessageId");

        // Composite PK using shadow MessageId and UserId
        builder.HasKey("MessageId", "UserId");

        builder.Property(md => md.Status)
            .HasConversion<string>()
            .HasMaxLength(50);

        builder.HasOne<Message>()
            .WithMany(m => m.Deliveries)
            .HasForeignKey("MessageId")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(md => md.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
