using Domain.Entities;
using Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class ChatMemberConfiguration : IEntityTypeConfiguration<ChatMember>
{
    public void Configure(EntityTypeBuilder<ChatMember> builder)
    {
        builder.HasKey(cm => new { cm.ChatId, cm.UserId });

        builder.Property(cm => cm.Role)
            .HasConversion<string>()
            .HasMaxLength(50);

        // Foreign key relationship with AspNetUsers (ApplicationUser)
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(cm => cm.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
