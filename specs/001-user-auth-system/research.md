# Research: User Authentication System

**Feature**: `specs/001-user-auth-system`
**Date**: 2026-05-28

---

## Resolved Decisions

### 1. JWT Access Token Expiry

**Problem**: The existing `Jwt` record uses `DurationInDays` — currently configuring tokens that live for days, not minutes. The constitution and spec both mandate 15-minute access tokens.

**Decision**: Replace `DurationInDays` with `AccessTokenMinutes` (default: `15`) in the `Jwt` settings record and update `appsettings.json`. The `CreateJwtToken` method in `AuthenticationService` will use `DateTime.UtcNow.AddMinutes(_jwt.AccessTokenMinutes)`.

**Rationale**: Short-lived access tokens minimize the blast radius of a leaked token. 15 minutes is the industry standard paired with refresh token rotation.

**Alternatives considered**: Keep days-based setting and configure to `0.0104` (15 min in days) — rejected as confusing and error-prone.

---

### 2. Refresh Token Storage Strategy

**Problem**: The existing `RefreshToken.Token` stores the **plaintext** cryptographically secure random value. The constitution mandates hashed storage.

**Decision**: Store a SHA-256 hash of the token in `RefreshToken.TokenHash`. The plaintext token is returned to the client only once (on login/refresh) and never persisted. Lookup is done by hashing the incoming token and comparing to `TokenHash`.

**Rationale**: If the database is compromised, hashed refresh tokens cannot be used directly by an attacker — they would still need to reverse the hash, which is computationally infeasible for a 32-byte random value.

**Alternatives considered**: HMAC-SHA256 with a server-side secret — provides similar protection but adds key management complexity; not needed when the token itself is a 32-byte CSPRNG value (effectively a high-entropy password).

---

### 3. Refresh Token: Owned Type vs. Standalone Table

**Problem**: `RefreshToken` is currently an EF Core `[Owned]` entity navigated from `ApplicationUser`. The spec requires "one active refresh token per user session" with rotation. The owned type approach stores all refresh tokens as rows in the Identity user table.

**Decision**: Retain the `[Owned]` design for now (minimal change, avoids destructive migration). Implement cleanup of expired/revoked tokens on each login to bound table growth. A future refactor to a standalone `RefreshTokens` table is noted as a follow-up.

**Rationale**: Per rule W-7.1 (no unprompted refactoring), the scope is constrained to completing the existing design, not replacing it.

**Alternatives considered**: Standalone `RefreshTokens` table — better for querying, indexing, and audit; deferred to a future story to avoid unnecessary breaking migration in Sprint 1.

---

### 4. Email Verification Token Storage

**Problem**: The spec introduces `EmailVerificationToken` as a new entity. There is no existing implementation.

**Decision**: Create a standalone `EmailVerificationTokens` table (not owned) with: `Id`, `UserId` (FK → `ApplicationUser`), `TokenHash` (hashed, indexed), `ExpiresAt`, `CreatedAt`. On successful verification, the row is **deleted** (per clarification session). This keeps the table lean.

**Rationale**: Standalone table allows indexed lookup by `TokenHash`, proper FK constraints, and clean deletion. Owned type on `ApplicationUser` would force loading all tokens on every user query.

**Alternatives considered**: Store token in ASP.NET Identity's `UserTokens` table via `UserManager.GenerateEmailConfirmationTokenAsync` — rejected because it stores the raw token and doesn't support custom expiry without additional wrapping.

---

### 5. Email Dispatch Strategy

**Problem**: Email must be sent asynchronously to not block the registration response (< 5 s SC-001). Hangfire is the prescribed background job framework.

**Decision**: `RegisterCommandHandler` calls `IEmailService.EnqueueVerificationEmailAsync(userId, email, token)` which schedules a Hangfire background job (`SendVerificationEmailJob`). The job invokes the actual MailKit SMTP send. On transient failure, Hangfire retries automatically (default: 10 attempts with exponential backoff).

**Rationale**: Decouples HTTP response latency from email delivery latency. Aligns with constitution Principle VI (background aggregation jobs via Hangfire) and spec assumption about async email dispatch.

**Alternatives considered**: Fire-and-forget `Task.Run` — rejected (no retry, no observability, thread pool abuse). Synchronous send — rejected (blocks registration response, violates SC-001).

---

### 6. HttpOnly Cookie for Refresh Token

**Problem**: The spec requires refresh token delivery via `HttpOnly` cookie AND response body. The existing `AuthenticationService` returns only via `AuthDto`.

**Decision**: `AuthController` sets the `HttpOnly` cookie (`Secure`, `SameSite=Strict`, path `/api/auth`) from the `AuthDto` after the handler returns. The handler itself remains infrastructure-agnostic (no `HttpContext` dependency in the Application layer).

**Rationale**: HTTP concerns (cookies) belong in the Presentation layer. Keeping `AuthCommandHandler` free of `IHttpContextAccessor` preserves testability and Clean Architecture boundaries.

**Alternatives considered**: Inject `IHttpContextAccessor` into the handler — rejected (violates Clean Architecture: Application layer must not reference HTTP infrastructure).

---

### 7. CQRS Command Wiring

**Problem**: The existing `Features/Auth/Command/` folder has only an empty `Logout/` directory. All auth operations currently go through `IAuthenticationService` directly — there are no MediatR commands.

**Decision**: Create full CQRS command + handler pairs for: `RegisterCommand`, `LoginCommand`, `RefreshTokenCommand`, `LogoutCommand`, `VerifyEmailCommand`, `ResendVerificationCommand`. Each handler calls the appropriate method on `IAuthenticationService` (or on the new `IEmailService`/`ITokenService`).

**Rationale**: Constitution Principle II mandates all use cases be `IRequest<T>` + `IRequestHandler<,>`. This also enables pipeline behaviors (FluentValidation, logging) to apply uniformly.

**Alternatives considered**: Keep the direct service call pattern and add a thin controller — rejected as a constitution violation.

---

### 8. `ITokenService` Extraction

**Problem**: `AuthenticationService` currently both generates JWTs and manages refresh tokens. This mixes two distinct responsibilities.

**Decision**: Extract `ITokenService` with `GenerateAccessToken(ApplicationUser)` and `GenerateRefreshToken()` methods. `AuthenticationService` calls `ITokenService`. `TokenService` is registered in `Infrastructure.Identity`.

**Rationale**: Separation of concerns. `ITokenService` is independently testable and mockable. Aligns with the constitution's service interface pattern (`IEmailService`, `ITokenService` listed in Application layer).

**Alternatives considered**: Keep all token logic in `AuthenticationService` — acceptable for Sprint 1 but flagged as a future refactor risk; extracting now is minimal extra work and pays dividends immediately in testability.
