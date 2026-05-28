using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class MessageAttachmentConfiguration : IEntityTypeConfiguration<MessageAttachment>
{
    public void Configure(EntityTypeBuilder<MessageAttachment> builder)
    {
        builder.HasKey(ma => ma.Id);

        builder.Property(ma => ma.FileName)
            .IsRequired()
            .HasMaxLength(256);

        builder.Property(ma => ma.ContentType)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(ma => ma.FilePath)
            .IsRequired()
            .HasMaxLength(2048);

        // Shadow property for foreign key
        builder.Property<Guid>("MessageId");

        builder.HasOne<Message>()
            .WithMany(m => m.Attachments)
            .HasForeignKey("MessageId")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
