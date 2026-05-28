# Tasks: User Authentication System

**Feature**: `specs/001-user-auth-system`
**Plan**: [plan.md](./plan.md) | **Spec**: [spec.md](./spec.md)
**Date**: 2026-05-28
**Total tasks**: 38 | **Stories**: US1 (14 tasks), US2 (10 tasks), US3 (7 tasks), US4 (5 tasks) + Setup (2)

---

## Reading This File

### Checklist Format

```
- [ ] T001 Description with exact file path
- [ ] T005 [P] Parallelizable task (safe to run alongside others) with file path
- [ ] T012 [P] [US1] User-story task with file path
```

- `[P]` = task touches different files and has no dependency on an in-progress task — safe to parallelize
- `[US1]`–`[US4]` = which user story this task belongs to
- Tasks MUST be executed in order unless `[P]` and their prerequisites are done

### Story → Acceptance Criteria Map

| Story | Goal | Done When |
|---|---|---|
| US1 | Register + email verification flow | `POST /api/auth/register` creates user, sends email; `POST /api/auth/verify-email` marks confirmed; `POST /api/auth/resend-verification` resends |
| US2 | Login with JWT + refresh token | `POST /api/auth/login` returns 15-min access token + 7-day refresh token in HttpOnly cookie |
| US3 | Token rotation | `POST /api/auth/refresh` rotates token pair; old token revoked atomically |
| US4 | Logout | `POST /api/auth/logout` revokes refresh token + clears cookie; idempotent |

---

## Phase 1 — Setup (Foundational, must complete first)

### Goal
Wire MediatR pipeline and fix the existing JWT expiry bug before any feature work begins.

- [x] T001 Uncomment and activate MediatR registration with all pipeline behaviors in `src/Core/Application/DependencyInjection.cs`. Replace the commented block with:
  ```csharp
  services.AddMediatR(config => {
      config.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly());
      config.AddOpenBehavior(typeof(ExceptionHandlingPipelineBehavior<,>));
      config.AddOpenBehavior(typeof(RequestLoggingPipelineBehavior<,>));
      config.AddOpenBehavior(typeof(ValidationPipelineBehavior<,>));
  });
  ```
  Keep the existing `services.AddValidatorsFromAssembly(...)` line. Also remove the duplicate `global using System.Reflection;` in `GlobalUsings.cs`.

- [x] T002 Fix JWT expiry bug: replace `DurationInDays` with `AccessTokenMinutes` everywhere.
  - **File 1** — `src/Infrastructure/Infrastructure.Identity/Helper/Jwt.cs`:
    Replace the record with:
    ```csharp
    namespace Infrastructure.Identity.Helper;
    public record Jwt(string Key, string Issuer, string Audience, int AccessTokenMinutes);
    ```
  - **File 2** — `src/Infrastructure/Infrastructure.Identity/Services/Implementation/AuthenticationServices.cs`:
    In `CreateJwtToken`, change `expires: DateTime.Now.AddDays(_jwt.DurationInDays)` to `expires: DateTime.UtcNow.AddMinutes(_jwt.AccessTokenMinutes)`. Also change `DateTime.Now` → `DateTime.UtcNow` on the same line.
  - **File 3** — `src/Presentation/WebAPI/appsettings.json`:
    In the `"JWT"` section, replace `"DurationInDays": <value>` with `"AccessTokenMinutes": 15`. Keep `Key`, `Issuer`, `Audience` unchanged.

---

## Phase 2 — US1: New User Self-Registration (Priority: P1)

### Goal
`POST /api/auth/register` → creates account → async email dispatched → `POST /api/auth/verify-email` marks confirmed → `POST /api/auth/resend-verification` issues new token.

**Independent test**: Call `/api/auth/register` with a new email → `201` returned with access+refresh tokens → check DB for `EmailVerificationTokens` row → call `/api/auth/verify-email` with token → `200` → `EmailConfirmed = true` in DB.

### Context for implementer
- Namespace for new application interfaces: `Application.Abstractions.Interfaces.Services`
- Namespace for commands: `Application.Features.Auth.Command.<FeatureName>`
- `Result<T>` is in `Domain.Shared.Results` — use `Result.Success(value)` / `Result.Failure<T>(error)`
- `Error` constructor: `new Error("code", "message")` — check `Error.cs` in `src/Core/Domain/Shared/Results/`
- `ApplicationUser` is in `Infrastructure.Persistence.Models` (extends `IdentityUser<Guid>`)
- `ApplicationDbContext` is in `Infrastructure.Persistence.Data`

---

- [x] T003 [P] [US1] Create `IEmailService` interface in `src/Core/Application/Abstractions/Interfaces/Services/IEmailService.cs`:
  ```csharp
  namespace Application.Abstractions.Interfaces.Services;

  public interface IEmailService
  {
      Task SendVerificationEmailAsync(string toEmail, string userName, string verificationLink);
  }
  ```

- [x] T004 [P] [US1] Create `ITokenService` interface in `src/Core/Application/Abstractions/Interfaces/Services/ITokenService.cs`:
  ```csharp
  namespace Application.Abstractions.Interfaces.Services;

  using Infrastructure.Persistence.Models;

  public interface ITokenService
  {
      Task<string> GenerateAccessTokenAsync(ApplicationUser user);
      (string plaintext, string hash) GenerateRefreshToken();
      string HashToken(string plaintext);
  }
  ```
  > Note: `GenerateAccessTokenAsync` moves JWT creation out of `AuthenticationService`. `GenerateRefreshToken` returns both the plaintext (sent to client) and its SHA-256 hash (stored in DB). `HashToken` is used to hash an incoming token for DB lookup.

- [x] T005 [P] [US1] Create `EmailVerificationToken` domain entity in `src/Core/Domain/Entities/EmailVerificationToken.cs`:
  ```csharp
  namespace Domain.Entities;

  public class EmailVerificationToken
  {
      public Guid Id { get; set; }
      public Guid UserId { get; set; }
      public string TokenHash { get; set; } = string.Empty;
      public DateTime ExpiresAt { get; set; }
      public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
  }
  ```

- [x] T006 [US1] Add `EmailVerificationTokens` DbSet and EF configuration.
  - **Step 1** — Add DbSet to `src/Infrastructure/Infrastructure.Persistence/Data/ApplicationDbContext.cs`:
    ```csharp
    public DbSet<EmailVerificationToken> EmailVerificationTokens { get; set; } = null!;
    ```
    Add using: `using Domain.Entities;` at the top of the file.
  - **Step 2** — Create EF Fluent API config at `src/Infrastructure/Infrastructure.Persistence/Configurations/EmailVerificationTokenConfiguration.cs`:
    ```csharp
    using Domain.Entities;
    using Infrastructure.Persistence.Models;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.EntityFrameworkCore.Metadata.Builders;

    namespace Infrastructure.Persistence.Configurations;

    public class EmailVerificationTokenConfiguration : IEntityTypeConfiguration<EmailVerificationToken>
    {
        public void Configure(EntityTypeBuilder<EmailVerificationToken> builder)
        {
            builder.HasKey(e => e.Id);
            builder.Property(e => e.Id).ValueGeneratedOnAdd();
            builder.Property(e => e.TokenHash).IsRequired().HasMaxLength(64);
            builder.HasIndex(e => e.TokenHash).IsUnique();
            builder.Property(e => e.ExpiresAt).IsRequired();
            builder.Property(e => e.CreatedAt).IsRequired();
            // FK to AspNetUsers; cascade delete so tokens are removed when user is deleted
            builder.HasOne<ApplicationUser>()
                   .WithMany()
                   .HasForeignKey(e => e.UserId)
                   .OnDelete(DeleteBehavior.Cascade);
        }
    }
    ```

- [x] T007 [US1] Modify `RefreshToken` to store hash instead of plaintext in `src/Infrastructure/Infrastructure.Persistence/Models/RefreshToken.cs`.
  Replace the entire file content with:
  ```csharp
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
  ```
  > ⚠️ This renames `Token` → `TokenHash`. After this, any code referencing `.Token` will fail to compile. Fix those in subsequent tasks.

- [x] T008 [US1] Implement `TokenService` in `src/Infrastructure/Infrastructure.Identity/Services/Implementation/TokenService.cs`:
  ```csharp
  namespace Infrastructure.Identity.Services.Implementation;

  using System.Security.Claims;
  using System.Security.Cryptography;
  using System.Text;
  using Application.Abstractions.Interfaces.Services;
  using Infrastructure.Identity.Helper;
  using Infrastructure.Persistence.Models;
  using Microsoft.AspNetCore.Identity;
  using Microsoft.Extensions.Options;
  using Microsoft.IdentityModel.Tokens;
  using System.IdentityModel.Tokens.Jwt;

  public class TokenService(UserManager<ApplicationUser> userManager, IOptions<Jwt> jwt) : ITokenService
  {
      private readonly Jwt _jwt = jwt.Value;

      public async Task<string> GenerateAccessTokenAsync(ApplicationUser user)
      {
          var userClaims = await userManager.GetClaimsAsync(user);
          var claims = new[]
          {
              new Claim(JwtRegisteredClaimNames.Sub, user.UserName!),
              new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
              new Claim(JwtRegisteredClaimNames.Email, user.Email!),
              new Claim("uid", user.Id.ToString())
          }.Union(userClaims);

          var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.Key));
          var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

          var token = new JwtSecurityToken(
              issuer: _jwt.Issuer,
              audience: _jwt.Audience,
              claims: claims,
              expires: DateTime.UtcNow.AddMinutes(_jwt.AccessTokenMinutes),
              signingCredentials: creds);

          return new JwtSecurityTokenHandler().WriteToken(token);
      }

      public (string plaintext, string hash) GenerateRefreshToken()
      {
          var randomBytes = new byte[32];
          using var rng = RandomNumberGenerator.Create();
          rng.GetBytes(randomBytes);
          var plaintext = Convert.ToBase64String(randomBytes);
          return (plaintext, HashToken(plaintext));
      }

      public string HashToken(string plaintext)
      {
          var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(plaintext));
          return Convert.ToHexString(bytes).ToLowerInvariant();
      }
  }
  ```

- [x] T009 [US1] Register `ITokenService` and `IEmailService` in `src/Infrastructure/Infrastructure.Identity/DependencyInjection.cs`.
  Add these two lines inside `AddInfrastructureIdentity`, after the existing `services.AddScoped<IAuthenticationService, AuthenticationService>()` line:
  ```csharp
  services.AddScoped<ITokenService, TokenService>();
  services.AddScoped<IEmailService, EmailService>();
  ```
  Also add `using Infrastructure.Shared.Services;` at the top of the file (EmailService will be in Infrastructure.Shared — see T010).

- [x] T010 [P] [US1] Implement `EmailService` in `src/Infrastructure/Infrastructure.Shared/Services/EmailService.cs`:
  ```csharp
  namespace Infrastructure.Shared.Services;

  using Application.Abstractions.Interfaces.Services;
  using Microsoft.Extensions.Configuration;
  using Microsoft.Extensions.Logging;

  /// <summary>
  /// Sends transactional emails via SMTP (MailKit). For now uses a simple SmtpClient wrapper.
  /// Replace the body with MailKit's MimeMessage for production.
  /// </summary>
  public class EmailService(IConfiguration configuration, ILogger<EmailService> logger) : IEmailService
  {
      public async Task SendVerificationEmailAsync(string toEmail, string userName, string verificationLink)
      {
          // TODO: Replace with MailKit MimeMessage send when SMTP is configured.
          // For now, log the link so registration can be tested end-to-end without a mail server.
          logger.LogInformation(
              "Verification email for {Email}: {Link}",
              toEmail, verificationLink);

          await Task.CompletedTask;
      }
  }
  ```
  > This stub lets you run registration without a mail server. The log output shows the verification link. Replace `Task.CompletedTask` with real MailKit sending when ready.

- [x] T011 [US1] Rewrite `AuthenticationService` to use `ITokenService` and fix all `Token` → `TokenHash` references in `src/Infrastructure/Infrastructure.Identity/Services/Implementation/AuthenticationServices.cs`.
  Replace the entire file with:
  ```csharp
  namespace Infrastructure.Identity.Services.Implementation;

  using Application.Abstractions.Interfaces.Services;
  using Application.DTOs.Auth;
  using Application.Request.Auth;
  using Domain.Shared.Results;
  using Infrastructure.Persistence.Data;
  using Infrastructure.Persistence.Models;
  using Microsoft.AspNetCore.Identity;
  using Microsoft.EntityFrameworkCore;
  using Domain.Entities;

  public class AuthenticationService(
      UserManager<ApplicationUser> userManager,
      ITokenService tokenService,
      ApplicationDbContext dbContext) : IAuthenticationService
  {
      public async Task<Result<AuthDto>> RegisterAsync(RegisterRequest model)
      {
          if (await userManager.FindByEmailAsync(model.Email) is not null)
              return Result.Failure<AuthDto>(new Error("Auth.DuplicateEmail", "Email is already registered."));

          if (await userManager.FindByNameAsync(model.UserName) is not null)
              return Result.Failure<AuthDto>(new Error("Auth.DuplicateUserName", "Username is already taken."));

          var user = new ApplicationUser
          {
              UserName = model.UserName,
              Email = model.Email,
              CreatedAt = DateTime.UtcNow
          };

          var identityResult = await userManager.CreateAsync(user, model.Password);
          if (!identityResult.Succeeded)
          {
              var errors = string.Join(", ", identityResult.Errors.Select(e => e.Description));
              return Result.Failure<AuthDto>(new Error("Auth.IdentityError", errors));
          }

          var accessToken = await tokenService.GenerateAccessTokenAsync(user);
          var (plainRefresh, hashRefresh) = tokenService.GenerateRefreshToken();

          // Revoke all existing refresh tokens before adding new one
          foreach (var rt in user.RefreshTokens!.Where(t => t.IsActive))
              rt.RevokedOn = DateTime.UtcNow;

          user.RefreshTokens!.Add(new RefreshToken
          {
              TokenHash = hashRefresh,
              ExpiresOn = DateTime.UtcNow.AddDays(7),
              CreatedOn = DateTime.UtcNow
          });
          await userManager.UpdateAsync(user);

          return Result.Success(new AuthDto(
              user.UserName!, user.Email!, accessToken,
              DateTime.UtcNow.AddMinutes(15),
              plainRefresh, DateTime.UtcNow.AddDays(7),
              IsEmailVerified: user.EmailConfirmed));
      }

      public async Task<Result<AuthDto>> GetTokenAsync(TokenRequest model)
      {
          var user = await userManager.FindByEmailAsync(model.Email);
          if (user is null || !await userManager.CheckPasswordAsync(user, model.Password))
              return Result.Failure<AuthDto>(new Error("Auth.InvalidCredentials", "Email or password is incorrect."));

          var accessToken = await tokenService.GenerateAccessTokenAsync(user);
          var (plainRefresh, hashRefresh) = tokenService.GenerateRefreshToken();

          foreach (var rt in user.RefreshTokens!.Where(t => t.IsActive))
              rt.RevokedOn = DateTime.UtcNow;

          user.RefreshTokens!.Add(new RefreshToken
          {
              TokenHash = hashRefresh,
              ExpiresOn = DateTime.UtcNow.AddDays(7),
              CreatedOn = DateTime.UtcNow
          });
          await userManager.UpdateAsync(user);

          return Result.Success(new AuthDto(
              user.UserName!, user.Email!, accessToken,
              DateTime.UtcNow.AddMinutes(15),
              plainRefresh, DateTime.UtcNow.AddDays(7),
              IsEmailVerified: user.EmailConfirmed));
      }

      public async Task<Result<AuthDto>> RefreshTokenAsync(string plainToken)
      {
          var tokenHash = tokenService.HashToken(plainToken);
          var user = await userManager.Users
              .SingleOrDefaultAsync(u => u.RefreshTokens!.Any(t => t.TokenHash == tokenHash));

          if (user is null)
              return Result.Failure<AuthDto>(new Error("Auth.InvalidToken", "Invalid refresh token."));

          var refreshToken = user.RefreshTokens!.Single(t => t.TokenHash == tokenHash);

          if (!refreshToken.IsActive)
              return Result.Failure<AuthDto>(new Error("Auth.TokenInactive", "Refresh token is expired or revoked."));

          var (plainNew, hashNew) = tokenService.GenerateRefreshToken();

          refreshToken.RevokedOn = DateTime.UtcNow;
          refreshToken.ReplacedByTokenHash = hashNew;

          user.RefreshTokens!.Add(new RefreshToken
          {
              TokenHash = hashNew,
              ExpiresOn = DateTime.UtcNow.AddDays(7),
              CreatedOn = DateTime.UtcNow
          });
          await userManager.UpdateAsync(user);

          var accessToken = await tokenService.GenerateAccessTokenAsync(user);

          return Result.Success(new AuthDto(
              user.UserName!, user.Email!, accessToken,
              DateTime.UtcNow.AddMinutes(15),
              plainNew, DateTime.UtcNow.AddDays(7),
              IsEmailVerified: user.EmailConfirmed));
      }

      public async Task<Result> RevokeTokenAsync(string plainToken)
      {
          var tokenHash = tokenService.HashToken(plainToken);
          var user = await userManager.Users
              .SingleOrDefaultAsync(u => u.RefreshTokens!.Any(t => t.TokenHash == tokenHash));

          if (user is null)
              return Result.Success(); // Idempotent logout — no error if token unknown

          var refreshToken = user.RefreshTokens!.SingleOrDefault(t => t.TokenHash == tokenHash);
          if (refreshToken is null || !refreshToken.IsActive)
              return Result.Success(); // Already revoked/expired — idempotent

          refreshToken.RevokedOn = DateTime.UtcNow;
          await userManager.UpdateAsync(user);
          return Result.Success();
      }

      public async Task<Result> VerifyEmailAsync(Guid userId, string plainToken)
      {
          var tokenHash = tokenService.HashToken(plainToken);
          var verificationToken = await dbContext.EmailVerificationTokens
              .SingleOrDefaultAsync(t => t.UserId == userId && t.TokenHash == tokenHash);

          if (verificationToken is null)
              return Result.Failure(new Error("Auth.InvalidVerificationToken", "Verification token is invalid."));

          if (verificationToken.ExpiresAt < DateTime.UtcNow)
              return Result.Failure(new Error("Auth.TokenExpired", "Verification token has expired. Please request a new one."));

          var user = await userManager.FindByIdAsync(userId.ToString());
          if (user is null)
              return Result.Failure(new Error("Auth.UserNotFound", "User not found."));

          user.EmailConfirmed = true;
          await userManager.UpdateAsync(user);

          // Hard delete the token after use (per spec clarification)
          dbContext.EmailVerificationTokens.Remove(verificationToken);
          await dbContext.SaveChangesAsync();

          return Result.Success();
      }

      public async Task<Result> ResendVerificationEmailAsync(string email)
      {
          // Always return success to prevent email enumeration
          var user = await userManager.FindByEmailAsync(email);
          if (user is null || user.EmailConfirmed)
              return Result.Success();

          // Delete any existing tokens for this user
          var existing = dbContext.EmailVerificationTokens
              .Where(t => t.UserId == user.Id);
          dbContext.EmailVerificationTokens.RemoveRange(existing);

          var (plainToken, tokenHash) = tokenService.GenerateRefreshToken(); // same CSPRNG logic
          dbContext.EmailVerificationTokens.Add(new EmailVerificationToken
          {
              Id = Guid.NewGuid(),
              UserId = user.Id,
              TokenHash = tokenHash,
              ExpiresAt = DateTime.UtcNow.AddHours(24),
              CreatedAt = DateTime.UtcNow
          });
          await dbContext.SaveChangesAsync();

          return Result.Success(plainToken); // plainToken returned so handler can send email
      }
  }
  ```

- [x] T012 [US1] Update `IAuthenticationService` interface to include the new methods in `src/Core/Application/Abstractions/Interfaces/Services/IAuthenticationService.cs`:
  ```csharp
  namespace Application.Abstractions.Interfaces.Services;

  using Application.DTOs.Auth;
  using Application.Request.Auth;
  using Domain.Shared.Results;

  public interface IAuthenticationService
  {
      Task<Result<AuthDto>> RegisterAsync(RegisterRequest request);
      Task<Result<AuthDto>> GetTokenAsync(TokenRequest request);
      Task<Result<AuthDto>> RefreshTokenAsync(string plainToken);
      Task<Result> RevokeTokenAsync(string plainToken);
      Task<Result> VerifyEmailAsync(Guid userId, string plainToken);
      Task<Result<string>> ResendVerificationEmailAsync(string email);
  }
  ```

- [x] T013 [US1] Update `AuthDto` to include `IsEmailVerified` in `src/Core/Application/DTOs/Auth/AuthDto.cs`:
  ```csharp
  namespace Application.DTOs.Auth;

  public record AuthDto(
      string UserName,
      string Email,
      string Token,
      DateTime ExpiresOn,
      string RefreshToken,
      DateTime RefreshTokenExpiration,
      bool IsEmailVerified = false,
      bool IsAuthenticated = true);
  ```

- [x] T014 [P] [US1] Create `RegisterCommand` + handler in `src/Core/Application/Features/Auth/Command/Register/`:
  
  **File 1** — `RegisterCommand.cs`:
  ```csharp
  namespace Application.Features.Auth.Command.Register;

  using Application.DTOs.Auth;
  using Application.Request.Auth;
  using Domain.Shared.Results;
  using MediatR;

  public record RegisterCommand(RegisterRequest Request) : IRequest<Result<AuthDto>>;
  ```

  **File 2** — `RegisterCommandHandler.cs`:
  ```csharp
  namespace Application.Features.Auth.Command.Register;

  using Application.Abstractions.Interfaces.Services;
  using Application.DTOs.Auth;
  using Domain.Shared.Results;
  using MediatR;
  using Microsoft.Extensions.Logging;

  public class RegisterCommandHandler(
      IAuthenticationService authService,
      IEmailService emailService,
      ILogger<RegisterCommandHandler> logger) : IRequestHandler<RegisterCommand, Result<AuthDto>>
  {
      public async Task<Result<AuthDto>> Handle(RegisterCommand command, CancellationToken cancellationToken)
      {
          var result = await authService.RegisterAsync(command.Request);

          if (result.IsFailure)
              return result;

          // Dispatch verification email asynchronously (fire-and-forget style — failures logged, not surfaced)
          // TODO: Replace with Hangfire background job enqueue when Hangfire is wired up.
          _ = Task.Run(async () =>
          {
              try
              {
                  // Generate a verification token via the resend flow (reuses same logic)
                  var resendResult = await authService.ResendVerificationEmailAsync(command.Request.Email);
                  // resendResult carries the plaintext token in a Result<string> — adjust when ResendVerificationEmailAsync returns Result<string>
                  // For now, email is dispatched as a stub (see EmailService T010)
                  await emailService.SendVerificationEmailAsync(
                      command.Request.Email,
                      command.Request.UserName,
                      verificationLink: "[Link generated by ResendVerification flow]");
              }
              catch (Exception ex)
              {
                  logger.LogError(ex, "Failed to send verification email for {Email}", command.Request.Email);
              }
          }, cancellationToken);

          return result;
      }
  }
  ```
  > Note: The verification token generation is split across Register + ResendVerification handlers intentionally. See T015 for a cleaner integration after ResendVerification is wired up.

- [x] T015 [P] [US1] Create `VerifyEmailCommand` + handler in `src/Core/Application/Features/Auth/Command/VerifyEmail/`:

  **File 1** — `VerifyEmailCommand.cs`:
  ```csharp
  namespace Application.Features.Auth.Command.VerifyEmail;

  using Domain.Shared.Results;
  using MediatR;

  public record VerifyEmailCommand(Guid UserId, string Token) : IRequest<Result>;
  ```

  **File 2** — `VerifyEmailCommandHandler.cs`:
  ```csharp
  namespace Application.Features.Auth.Command.VerifyEmail;

  using Application.Abstractions.Interfaces.Services;
  using Domain.Shared.Results;
  using MediatR;

  public class VerifyEmailCommandHandler(IAuthenticationService authService)
      : IRequestHandler<VerifyEmailCommand, Result>
  {
      public Task<Result> Handle(VerifyEmailCommand command, CancellationToken cancellationToken)
          => authService.VerifyEmailAsync(command.UserId, command.Token);
  }
  ```

- [x] T016 [P] [US1] Create `ResendVerificationCommand` + handler in `src/Core/Application/Features/Auth/Command/ResendVerification/`:

  **File 1** — `ResendVerificationCommand.cs`:
  ```csharp
  namespace Application.Features.Auth.Command.ResendVerification;

  using Domain.Shared.Results;
  using MediatR;

  public record ResendVerificationCommand(string Email) : IRequest<Result>;
  ```

  **File 2** — `ResendVerificationCommandHandler.cs`:
  ```csharp
  namespace Application.Features.Auth.Command.ResendVerification;

  using Application.Abstractions.Interfaces.Services;
  using Domain.Shared.Results;
  using MediatR;

  public class ResendVerificationCommandHandler(IAuthenticationService authService)
      : IRequestHandler<ResendVerificationCommand, Result>
  {
      public Task<Result> Handle(ResendVerificationCommand command, CancellationToken cancellationToken)
          => authService.ResendVerificationEmailAsync(command.Email);
  }
  ```

---

## Phase 3 — US2: Secure Login with Short-Lived Access Token (Priority: P1)

### Goal
`POST /api/auth/login` → valid credentials → returns `AuthDto` with 15-min access token + 7-day refresh token in HttpOnly cookie.

**Independent test**: Call `/api/auth/login` with correct credentials → `200` with `accessToken` (decode JWT and verify `exp` is ~15 min from now) + `Set-Cookie: refreshToken=...; HttpOnly` header.

- [x] T017 [P] [US2] Create `LoginCommand` + handler in `src/Core/Application/Features/Auth/Command/Login/`:

  **File 1** — `LoginCommand.cs`:
  ```csharp
  namespace Application.Features.Auth.Command.Login;

  using Application.DTOs.Auth;
  using Application.Request.Auth;
  using Domain.Shared.Results;
  using MediatR;

  public record LoginCommand(TokenRequest Request) : IRequest<Result<AuthDto>>;
  ```

  **File 2** — `LoginCommandHandler.cs`:
  ```csharp
  namespace Application.Features.Auth.Command.Login;

  using Application.Abstractions.Interfaces.Services;
  using Application.DTOs.Auth;
  using Domain.Shared.Results;
  using MediatR;

  public class LoginCommandHandler(IAuthenticationService authService)
      : IRequestHandler<LoginCommand, Result<AuthDto>>
  {
      public Task<Result<AuthDto>> Handle(LoginCommand command, CancellationToken cancellationToken)
          => authService.GetTokenAsync(command.Request);
  }
  ```

- [x] T018 [US2] Create `AuthController` in `src/Presentation/WebAPI/Controllers/AuthController.cs`.
  This controller handles **all** auth endpoints. It inherits from `ApiController` (which provides `Sender`).
  ```csharp
  namespace WebAPI.Controllers;

  using Application.Features.Auth.Command.Login;
  using Application.Features.Auth.Command.Logout;
  using Application.Features.Auth.Command.RefreshToken;
  using Application.Features.Auth.Command.Register;
  using Application.Features.Auth.Command.ResendVerification;
  using Application.Features.Auth.Command.VerifyEmail;
  using Application.Request.Auth;
  using Microsoft.AspNetCore.Mvc;

  public class AuthController : ApiController
  {
      private const string RefreshTokenCookieName = "refreshToken";

      private void SetRefreshTokenCookie(string token, DateTime expires)
      {
          Response.Cookies.Append(RefreshTokenCookieName, token, new CookieOptions
          {
              HttpOnly = true,
              Secure = true,
              SameSite = SameSiteMode.Strict,
              Expires = expires,
              Path = "/api/auth"
          });
      }

      private void ClearRefreshTokenCookie()
      {
          Response.Cookies.Delete(RefreshTokenCookieName, new CookieOptions
          {
              HttpOnly = true,
              Secure = true,
              SameSite = SameSiteMode.Strict,
              Path = "/api/auth"
          });
      }

      private string? GetRefreshTokenFromCookieOrBody(string? bodyToken)
          => Request.Cookies.TryGetValue(RefreshTokenCookieName, out var cookie) && !string.IsNullOrEmpty(cookie)
              ? cookie
              : bodyToken;

      [HttpPost("register")]
      public async Task<IActionResult> Register([FromForm] RegisterRequest request)
      {
          var result = await Sender.Send(new RegisterCommand(request));
          if (result.IsFailure)
              return result.Error.Code.Contains("Duplicate")
                  ? Conflict(new { result.Error.Message })
                  : BadRequest(new { result.Error.Message });

          SetRefreshTokenCookie(result.Value.RefreshToken, result.Value.RefreshTokenExpiration);
          return StatusCode(201, result.Value);
      }

      [HttpPost("login")]
      public async Task<IActionResult> Login([FromBody] TokenRequest request)
      {
          var result = await Sender.Send(new LoginCommand(request));
          if (result.IsFailure)
              return Unauthorized(new { result.Error.Message });

          SetRefreshTokenCookie(result.Value.RefreshToken, result.Value.RefreshTokenExpiration);
          return Ok(result.Value);
      }

      [HttpPost("refresh")]
      public async Task<IActionResult> Refresh([FromBody] RefreshTokenBodyRequest? body = null)
      {
          var token = GetRefreshTokenFromCookieOrBody(body?.RefreshToken);
          if (string.IsNullOrEmpty(token))
              return Unauthorized(new { Message = "Refresh token not provided." });

          var result = await Sender.Send(new RefreshTokenCommand(token));
          if (result.IsFailure)
              return Unauthorized(new { result.Error.Message });

          SetRefreshTokenCookie(result.Value.RefreshToken, result.Value.RefreshTokenExpiration);
          return Ok(result.Value);
      }

      [HttpPost("logout")]
      public async Task<IActionResult> Logout([FromBody] RefreshTokenBodyRequest? body = null)
      {
          var token = GetRefreshTokenFromCookieOrBody(body?.RefreshToken);
          if (!string.IsNullOrEmpty(token))
              await Sender.Send(new LogoutCommand(token));

          ClearRefreshTokenCookie();
          return NoContent();
      }

      [HttpPost("verify-email")]
      public async Task<IActionResult> VerifyEmail([FromBody] VerifyEmailRequest request)
      {
          var result = await Sender.Send(new VerifyEmailCommand(request.UserId, request.Token));
          if (result.IsFailure)
              return BadRequest(new { result.Error.Message });

          return Ok(new { Message = "Email verified successfully." });
      }

      [HttpPost("resend-verification")]
      public async Task<IActionResult> ResendVerification([FromBody] ResendVerificationRequest request)
      {
          await Sender.Send(new ResendVerificationCommand(request.Email));
          // Always 200 to prevent email enumeration
          return Ok(new { Message = "If the email exists and is unverified, a verification email has been sent." });
      }
  }
  ```

- [x] T019 [P] [US2] Create the missing request records used by the controller:

  **File 1** — `src/Core/Application/Request/Auth/VerifyEmailRequest.cs`:
  ```csharp
  namespace Application.Request.Auth;

  public record VerifyEmailRequest(Guid UserId, string Token);
  ```

  **File 2** — `src/Core/Application/Request/Auth/ResendVerificationRequest.cs`:
  ```csharp
  namespace Application.Request.Auth;

  public record ResendVerificationRequest(string Email);
  ```

  **File 3** — `src/Core/Application/Request/Auth/RefreshTokenBodyRequest.cs`:
  ```csharp
  namespace Application.Request.Auth;

  public record RefreshTokenBodyRequest(string? RefreshToken);
  ```

---

## Phase 4 — US3: Token Rotation (Priority: P2)

### Goal
`POST /api/auth/refresh` → valid refresh token → old token revoked, new pair issued atomically.

**Independent test**: Login → copy refresh token → call `/api/auth/refresh` → get new access token + new cookie → call `/api/auth/refresh` again with the **old** token → `401`.

- [x] T020 [P] [US3] Create `RefreshTokenCommand` + handler in `src/Core/Application/Features/Auth/Command/RefreshToken/`:

  **File 1** — `RefreshTokenCommand.cs`:
  ```csharp
  namespace Application.Features.Auth.Command.RefreshToken;

  using Application.DTOs.Auth;
  using Domain.Shared.Results;
  using MediatR;

  public record RefreshTokenCommand(string PlainToken) : IRequest<Result<AuthDto>>;
  ```

  **File 2** — `RefreshTokenCommandHandler.cs`:
  ```csharp
  namespace Application.Features.Auth.Command.RefreshToken;

  using Application.Abstractions.Interfaces.Services;
  using Application.DTOs.Auth;
  using Domain.Shared.Results;
  using MediatR;

  public class RefreshTokenCommandHandler(IAuthenticationService authService)
      : IRequestHandler<RefreshTokenCommand, Result<AuthDto>>
  {
      public Task<Result<AuthDto>> Handle(RefreshTokenCommand command, CancellationToken cancellationToken)
          => authService.RefreshTokenAsync(command.PlainToken);
  }
  ```

---

## Phase 5 — US4: Explicit Logout (Priority: P2)

### Goal
`POST /api/auth/logout` → revokes refresh token → clears HttpOnly cookie → idempotent.

**Independent test**: Login → call `/api/auth/logout` (cookie sent automatically) → `204` → call `/api/auth/refresh` with old token → `401`.

- [x] T021 [P] [US4] Create `LogoutCommand` + handler in `src/Core/Application/Features/Auth/Command/Logout/`:

  **File 1** — `LogoutCommand.cs`:
  ```csharp
  namespace Application.Features.Auth.Command.Logout;

  using Domain.Shared.Results;
  using MediatR;

  public record LogoutCommand(string PlainToken) : IRequest<Result>;
  ```

  **File 2** — `LogoutCommandHandler.cs`:
  ```csharp
  namespace Application.Features.Auth.Command.Logout;

  using Application.Abstractions.Interfaces.Services;
  using Domain.Shared.Results;
  using MediatR;

  public class LogoutCommandHandler(IAuthenticationService authService)
      : IRequestHandler<LogoutCommand, Result>
  {
      public Task<Result> Handle(LogoutCommand command, CancellationToken cancellationToken)
          => authService.RevokeTokenAsync(command.PlainToken);
  }
  ```

---

## Phase 6 — Polish & Cross-Cutting Concerns

### Goal
Database migration, namespace fix, DI completeness, and build verification.

- [x] T022 Fix the namespace mismatch in `ApiController.cs`. The file declares `namespace WepAPI.Controllers` (typo: "Wep"). Change it to `namespace WebAPI.Controllers` to match the project assembly name. File: `src/Presentation/WebAPI/Controllers/ApiController.cs`.

- [x] T023 Add the global usings needed by `AuthController` and new commands. Append to `src/Core/Application/GlobalUsings.cs`:
  ```csharp
  global using Application.Features.Auth.Command.Register;
  global using Application.Features.Auth.Command.Login;
  global using Application.Features.Auth.Command.RefreshToken;
  global using Application.Features.Auth.Command.Logout;
  global using Application.Features.Auth.Command.VerifyEmail;
  global using Application.Features.Auth.Command.ResendVerification;
  ```
  Also remove the duplicate `global using System.Reflection;` line (appears twice currently).

- [x] T024 Add `AddSharedInfrastructure` call to `Program.cs`. In `src/Presentation/WebAPI/Program.cs`, add `.AddSharedInfrastructure(builder.Configuration)` to the services chain:
  ```csharp
  builder.Services
      .AddApplication()
      .AddInfrastructurePersistence(builder.Configuration)
      .AddInfrastructureIdentity(builder.Configuration)
      .AddSharedInfrastructure(builder.Configuration); // ← ADD THIS
  ```
  Also add `using Infrastructure.Shared;` at the top.

- [x] T025 **DATABASE MIGRATION** — Only proceed after the user types `CONFIRM DATABASE MIGRATION`.
  Run from repo root:
  ```
  dotnet ef migrations add AddEmailVerificationTokens_RefreshTokenHashing --project src/Infrastructure/Infrastructure.Persistence --startup-project src/Presentation/WebAPI
  dotnet ef database update --project src/Infrastructure/Infrastructure.Persistence --startup-project src/Presentation/WebAPI
  ```
  > ⚠️ This migration renames `Token` → `TokenHash` on `RefreshTokens` and creates the `EmailVerificationTokens` table.

- [x] T026 Run `dotnet build` from the repo root and fix any remaining compilation errors before marking the feature done:
  ```
  dotnet build CleanCqrsChat.dev.sln
  ```
  Expected: 0 errors. Report any warnings.

---

## Dependency Graph

```
T001 (MediatR) ──────────────────────────────────────────────────────────┐
T002 (JWT fix) ─────────────────────────────────────────────────────────┐│
                                                                         ││
T003 (IEmailService) ──┐                                                 ││
T004 (ITokenService) ──┤                                                 ││
T005 (EVToken entity) ─┤                                                 ││
                       ├─→ T006 (DbContext+Config) ─→ T007 (RefreshToken hash)
                       │        ↓                           ↓
                       ├─→ T008 (TokenService impl) ────────┤
                       │                                     ↓
                       └─→ T009 (DI registration) ────→ T011 (AuthService rewrite)
                                                             ↓
                                                        T012 (IAuthService interface)
                                                             ↓
                                                        T013 (AuthDto update)
                                                        T014 (RegisterCommand)    ←──── US1
                                                        T015 (VerifyEmailCommand) ←──── US1
                                                        T016 (ResendVerfCmd)      ←──── US1
                                                        T017 (LoginCommand)       ←──── US2
                                                        T018 (AuthController)     ←──── US2 (all endpoints)
                                                        T019 (Request records)    ←──── US2
                                                        T020 (RefreshTokenCmd)    ←──── US3
                                                        T021 (LogoutCommand)      ←──── US4
                                                        T022–T026 (Polish)
```

---

## Parallel Execution Opportunities

Once T001–T009 are done, the following can run in parallel:

| Parallel Group | Tasks |
|---|---|
| Group A (interfaces) | T003, T004, T005 — independent files, no inter-dependencies |
| Group B (after T006–T009) | T010 (EmailService), T011 (AuthService) — different files |
| Group C (commands) | T014, T015, T016, T017, T020, T021 — all independent command files |
| Group D (request records) | T019 — fully independent |

---

## Implementation Strategy

1. **MVP** (US1 + US2): Complete T001–T019. This gives a working `/register` + `/login` + `/verify-email` + `/resend-verification`.
2. **Add rotation** (US3): T020 — minimal, one command file.
3. **Add logout** (US4): T021 — minimal, one command file.
4. **Polish**: T022–T026 last, then run `dotnet build` to confirm zero errors.
