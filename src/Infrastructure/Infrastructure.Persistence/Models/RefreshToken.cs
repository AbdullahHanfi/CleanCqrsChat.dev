using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence.Models;

[Owned]
public class RefreshToken
{
    // Stored as SHA-256 hash — plaintext is never persisted
    public string TokenHash { get; set; } = string.Empty;
    public string? ReplacedByTokenHash { get; set; }
    public DateTime ExpiresOn { get; set; }
    public DateTime CreatedOn { get; set; }
    public DateTime? RevokedOn { get; set; }
    public bool IsExpired => DateTime.UtcNow >= ExpiresOn;
    public bool IsActive => RevokedOn == null && !IsExpired;
}