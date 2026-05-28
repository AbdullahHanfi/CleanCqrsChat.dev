# Data Model: User Authentication System

**Feature**: `specs/001-user-auth-system`
**Date**: 2026-05-28

---

## Entities

### `ApplicationUser` *(extends `IdentityUser<Guid>`)* — EXISTING, MODIFIED

Lives in: `Infrastructure.Persistence/Models/ApplicationUser.cs`

| Property | Type | Notes |
|---|---|---|
| `Id` | `Guid` | PK (from IdentityUser) |
| `Email` | `string` | Unique (from IdentityUser) |
| `UserName` | `string` | Unique (from IdentityUser) |
| `PasswordHash` | `string` | PBKDF2 via Identity (from IdentityUser) |
| `EmailConfirmed` | `bool` | Set `true` on successful email verification (from IdentityUser) |
| `ProfilePictureUrl` | `string?` | Existing custom field |
| `CreatedAt` | `DateTime` | UTC timestamp, existing |
| `RefreshTokens` | `List<RefreshToken>` | Owned collection (existing) |

**Changes**: No structural changes. `EmailVerificationToken` is a standalone table (not owned on user). `RefreshTokenExpiryTime` field removed — expiry is tracked on individual `RefreshToken` rows.

---

### `RefreshToken` *(EF Core `[Owned]` type on `ApplicationUser`)* — EXISTING, MODIFIED

Lives in: `Infrastructure.Persistence/Models/RefreshToken.cs`

| Property | Type | Notes |
|---|---|---|
| `TokenHash` | `string` | SHA-256 hash of the plaintext token. **Replaces `Token`** (plaintext). Indexed. |
| `ExpiresOn` | `DateTime` | UTC. 7 days from creation. |
| `CreatedOn` | `DateTime` | UTC timestamp. |
| `RevokedOn` | `DateTime?` | Set on rotation or explicit logout. |
| `ReplacedByTokenHash` | `string?` | Hash of the replacement token (audit chain). |
| `IsExpired` | `bool` (computed) | `DateTime.UtcNow >= ExpiresOn` |
| `IsActive` | `bool` (computed) | `RevokedOn == null && !IsExpired` |

**Breaking change from existing**: `Token` (plaintext) → `TokenHash` (hashed). Requires a data migration.

> ⚠️ **DATABASE MIGRATION REQUIRED** — requires explicit `CONFIRM DATABASE MIGRATION` before applying.

---

### `EmailVerificationToken` — NEW

Lives in: `Domain/Entities/EmailVerificationToken.cs` (domain entity, no EF attributes)
EF configuration: `Infrastructure.Persistence/Configurations/EmailVerificationTokenConfiguration.cs`

| Property | Type | Notes |
|---|---|---|
| `Id` | `Guid` | PK |
| `UserId` | `Guid` | FK → `ApplicationUser.Id` (cascade delete) |
| `TokenHash` | `string` | SHA-256 hash of the plaintext verification token. Indexed for lookup. |
| `ExpiresAt` | `DateTime` | UTC. 24 hours from creation. |
| `CreatedAt` | `DateTime` | UTC timestamp. |

**Lifecycle**: Created on registration and on resend-verification. Deleted (hard delete) on successful verification. Only one active token per user enforced by deleting all existing tokens before inserting a new one on resend.

**EF Fluent API configuration**:
- `HasKey(e => e.Id)`
- `HasIndex(e => e.TokenHash).IsUnique()`
- `HasOne<ApplicationUser>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade)`
- `Property(e => e.TokenHash).IsRequired().HasMaxLength(64)`

---

## State Transitions

### Email Verification Token Lifecycle

```
[Registration] → TokenHash stored (24h TTL)
                        │
              ┌─────────┴──────────┐
              │                    │
     [Verify within 24h]   [Token expires]
              │                    │
    EmailConfirmed = true   [Resend requested]
    Token row DELETED       Old token DELETED
                            New token stored (fresh 24h TTL)
```

### Refresh Token Lifecycle

```
[Login / Register] → New TokenHash stored, plaintext returned to client
                              │
                    ┌─────────┴──────────┐
                    │                    │
           [Refresh requested]    [Logout / 7 days elapsed]
                    │                    │
        Old token: RevokedOn = now   RevokedOn = now (or IsExpired)
        New token: stored            No replacement stored
        Plaintext returned once
```

---

## DbContext Changes

**File**: `Infrastructure.Persistence/Data/ApplicationDbContext.cs`

Add:
```csharp
public DbSet<EmailVerificationToken> EmailVerificationTokens { get; set; } = null!;
```

---

## Settings Changes

**File**: `Infrastructure.Identity/Helper/Jwt.cs`

```csharp
// BEFORE
public record Jwt(string Key, string Issuer, string Audience, double DurationInDays);

// AFTER
public record Jwt(string Key, string Issuer, string Audience, int AccessTokenMinutes);
```

**`appsettings.json` JWT section** — replace `DurationInDays` with `AccessTokenMinutes: 15`.
