# Implementation Plan: User Authentication System

**Date**: 2026-05-28 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `specs/001-user-auth-system/spec.md`

**Note**: This plan covers US-01 (Registration + Email Verification) and US-02 (Login + JWT + Refresh Tokens).

---

## Summary

Implement user registration with async email verification and JWT-based login with rotating refresh tokens, extending the existing Clean Architecture codebase. The existing `AuthenticationService`, `ApplicationUser`, `RefreshToken`, and `IAuthenticationService` are already partially implemented — this plan completes, corrects, and extends them to meet all acceptance criteria. Key gaps to fill: email verification flow, CQRS commands for all auth use cases, `HttpOnly` cookie delivery of refresh tokens, refresh token hashing, proper 15-min JWT expiry, and a resend-verification endpoint.

---

## Technical Context

**Language/Version**: C# / .NET 8

**Primary Dependencies**: MediatR, ASP.NET Core Identity, EF Core 8 (SQL Server), FluentValidation, MailKit (email), Hangfire (async email dispatch), AutoMapper

**Storage**: SQL Server via EF Core — `ApplicationDbContext` (unified context, `IdentityDbContext`-based)

**Testing**: `dotnet test` (xUnit assumed based on project conventions)

**Target Platform**: ASP.NET Core Web API (Linux/Windows server)

**Project Type**: Web service (REST API)

**Performance Goals**: Login < 2 s p95; registration response < 5 s (email dispatched async via Hangfire)

**Constraints**: Refresh tokens must be hashed before DB storage; JWT access token expiry corrected to 15 min (currently `DurationInDays` — a bug); single active refresh token per user

**Scale/Scope**: Sprint 1 foundation; subsequent sprints build on top of this auth layer

---

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-checked post-design.*

- [x] **I. Clean Architecture**: Domain has zero framework deps. Application defines interfaces (`IAuthenticationService`, `IEmailService`, `ITokenService`). Infrastructure implements them. Controllers delegate to MediatR only.
- [x] **II. CQRS / MediatR**: All auth use cases expressed as `IRequest<T>` + `IRequestHandler<,>`. `AuthController` calls only `_mediator.Send(...)`. Existing `IAuthenticationService` is called from handlers, not controllers.
- [x] **III. Security**: JWT corrected to 15-min expiry. Refresh tokens hashed (SHA-256) before storage. Token rotation invalidates old token in same DB transaction. `RevokedOn` checked on all refresh operations.
- [ ] **IV. SignalR**: N/A for this feature — no real-time concerns in auth.
- [x] **V. Observability**: `IAuditLogger` wired for login, logout, and registration events. Serilog structured logging with `UserId`, `IpAddress` enrichers.
- [x] **VI. Data Integrity**: EF Core Fluent API only. `EmailVerificationToken` soft-deleted on use (deleted from DB per clarification). No N+1 — refresh token lookup uses `.SingleOrDefaultAsync` with predicate. Migration confirmation required before applying.

**Complexity Tracking** (Constitution violations requiring justification):

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|--------------------------------------|
| `RefreshToken` is `[Owned]` entity on `ApplicationUser` (existing) | Existing design uses EF Core owned type stored as separate rows via Identity user navigation | Migrating to a standalone table would require a destructive schema change outside this feature's scope |

---

## Project Structure

### Documentation (this feature)

```text
specs/001-user-auth-system/
├── plan.md              ← this file
├── research.md          ← Phase 0 output
├── data-model.md        ← Phase 1 output
├── contracts/           ← Phase 1 output
│   └── auth-api.md
└── tasks.md             ← Phase 2 output (/speckit-tasks)
```

### Source Code (repository root)

```text
src/
├── Core/
│   ├── Domain/
│   │   └── Entities/
│   │       └── EmailVerificationToken.cs          [NEW]
│   └── Application/
│       ├── Abstractions/Interfaces/Services/
│       │   ├── IAuthenticationService.cs          [MODIFY — add email/verify/resend methods]
│       │   ├── IEmailService.cs                   [NEW]
│       │   └── ITokenService.cs                   [NEW]
│       ├── DTOs/Auth/
│       │   └── AuthDto.cs                         [MODIFY — add IsEmailVerified flag]
│       ├── Request/Auth/
│       │   ├── RegisterRequest.cs                 [EXISTS — keep as-is]
│       │   ├── TokenRequest.cs                    [EXISTS — keep as-is]
│       │   ├── VerifyEmailRequest.cs              [NEW]
│       │   └── ResendVerificationRequest.cs       [NEW]
│       └── Features/Auth/Command/
│           ├── Register/
│           │   ├── RegisterCommand.cs             [NEW]
│           │   └── RegisterCommandHandler.cs      [NEW]
│           ├── Login/
│           │   ├── LoginCommand.cs                [NEW]
│           │   └── LoginCommandHandler.cs         [NEW]
│           ├── RefreshToken/
│           │   ├── RefreshTokenCommand.cs         [NEW]
│           │   └── RefreshTokenCommandHandler.cs  [NEW]
│           ├── Logout/
│           │   ├── LogoutCommand.cs               [NEW]
│           │   └── LogoutCommandHandler.cs        [NEW]
│           ├── VerifyEmail/
│           │   ├── VerifyEmailCommand.cs          [NEW]
│           │   └── VerifyEmailCommandHandler.cs   [NEW]
│           └── ResendVerification/
│               ├── ResendVerificationCommand.cs   [NEW]
│               └── ResendVerificationCommandHandler.cs [NEW]
├── Infrastructure/
│   ├── Infrastructure.Identity/
│   │   ├── Services/Implementation/
│   │   │   └── AuthenticationServices.cs         [MODIFY — fix expiry bug, add hashing, add email/verify/resend]
│   │   └── Helper/
│   │       └── Jwt.cs                            [MODIFY — replace DurationInDays with AccessTokenMinutes]
│   ├── Infrastructure.Persistence/
│   │   ├── Models/
│   │   │   ├── ApplicationUser.cs                [MODIFY — add EmailVerificationTokens nav]
│   │   │   └── RefreshToken.cs                   [MODIFY — add TokenHash field, remove plaintext]
│   │   ├── Configurations/
│   │   │   └── EmailVerificationTokenConfiguration.cs [NEW]
│   │   └── Data/
│   │       └── ApplicationDbContext.cs            [MODIFY — add EmailVerificationTokens DbSet]
│   └── Infrastructure.Shared/
│       └── Services/
│           └── EmailService.cs                   [NEW — IEmailService impl via MailKit]
└── Presentation/
    └── WebAPI/
        └── Controllers/
            └── AuthController.cs                 [NEW]
```
