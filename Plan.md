## 1. System Overview & Architectural Context
**Framework:** ASP.NET Core Web API
**Data Access:** Entity Framework Core
**Architecture Style:** Clean Architecture (Domain, Application, Infrastructure, Presentation/API)
**Identity Management:** ASP.NET Core Identity
**Agent Goal:** Complete the implementation of `US-01` and `US-02` while respecting the existing codebase and adhering to Clean Architecture principles.

## 2. Current State (Pre-existing Work)
> **Instructions for the AI Agent (Claude):** Before writing new code, analyze the workspace to identify existing implementations. The developer has already built portions of this module.
>
> **Developer (Action Required):** Briefly list the files or components you have already created below so the agent knows what to integrate with:
- `[e.g., AppDbContext.cs - already contains basic Identity setup]`
- `[e.g., ApplicationUser.cs - custom user entity]`
- `[e.g., AuthController.cs - empty scaffolding]`
- ...

---

## 3. User Stories to Implement

### US-01: User Registration with Email Verification [VERIFIED]
**Story Points:** 5
**Tags:** ASP.NET Identity, SMTP, JWT

**Acceptance Criteria:**
- [ ] `POST /api/auth/register` accepts email + password and creates a new user record.
- [ ] A verification email is sent immediately after registration via MailKit or SendGrid.
- [ ] User cannot login until their email is verified (returns `403 Forbidden` with a clear message).
- [ ] Duplicate email registration returns `409 Conflict`.
- [ ] Email verification token expires after 24 hours.
- [ ] `POST /api/auth/verify-email` marks the user as verified.

**Technical Execution Plan for Agent:**
1. **Domain/Entities:** Ensure `ApplicationUser` exists. If tokens aren't stored as Identity Claims, create an `EmailVerificationToken` entity.
2. **Infrastructure:** - Implement an `IEmailService` using MailKit/SendGrid.
    - Set up a background job (e.g., Hangfire) to handle `SendVerificationEmailCommand` asynchronously so the API response isn't blocked.
3. **Application:** Create MediatR commands/handlers (or service methods) for `RegisterUser` and `VerifyEmail`. Hash passwords using Identity's built-in PBKDF2.
4. **API:** Wire up `AuthController.Register` and `AuthController.VerifyEmail`.

---

### US-02: Login with JWT + Refresh Tokens [VERIFIED]
**Story Points:** 5
**Tags:** JWT, Refresh token, Cookie

**Acceptance Criteria:**
- [ ] `POST /api/auth/login` returns `accessToken` (15 min expiry) and `refreshToken` (7 days expiry).
- [ ] `POST /api/auth/refresh` accepts a valid refresh token and returns a new token pair (rotation).
- [ ] `POST /api/auth/logout` revokes the current refresh token.
- [ ] `401 Unauthorized` returned on invalid credentials or expired/revoked refresh token.
- [ ] Refresh token stored in an `HttpOnly` cookie and also returned in response body.
- [ ] Only one active refresh token per user session (old token invalidated on rotation).

**Technical Execution Plan for Agent:**
1. **Domain/Entities:** Create a `RefreshToken` entity with properties: `Id`, `UserId`, `Token` (hashed), `ExpiresAt`, `RevokedAt`, `ReplacedByToken`.
2. **Infrastructure:** - Implement an `ITokenService` for generating the short-lived JWT (access token) and generating cryptographically secure refresh tokens.
    - Configure EF Core migrations for the `RefreshTokens` table.
3. **Application:** - Implement `LoginCommand` to validate credentials, check email verification status (from US-01), and generate token pairs.
    - Implement `RefreshTokenCommand` to handle token rotation and invalidation of old tokens.
4. **API:** - Use `IHttpContextAccessor` (or direct `HttpContext` in the controller) to set and clear the `HttpOnly` cookie.
    - Wire up `AuthController.Login`, `AuthController.Refresh`, and `AuthController.Logout`.

---

## 4. Strict Agent Coding Guidelines
When generating code for these stories, the AI Agent MUST adhere to the following rules:
1. **No Destructive Overwrites:** Do not completely overwrite existing files. Identify existing methods and append or modify only what is necessary to fulfill the AC.
2. **Entity Framework Core:** Use EF Core for all database operations. Ensure proper configuration of the `RefreshTokens` table (e.g., one-to-many relationship with the User entity).
3. **Separation of Concerns:** Do not put business logic inside `AuthController`. Keep controllers thin and delegate logic to the Application layer.
4. **Security First:** Ensure refresh tokens are hashed before storing in the database. Ensure the API checks the `RevokedAt` flag during token rotation to prevent reuse of compromised tokens.

---

## 5. Deep Review Fixes (Post-Implementation)
During a deep review of the implementation, the following critical bugs were identified and fixed to adhere strictly to the guidelines above:
1. **EF Core Eager Loading Bug**: Fixed a critical issue where `ApplicationUser.RefreshTokens` navigation properties were not loaded, causing `NullReferenceException` and preventing old tokens from being revoked. `.Include(u => u.RefreshTokens)` was added to ensure correct behavior.
2. **ObjectDisposedException Risk**: Removed a background `Task.Run` in `RegisterCommandHandler` that was dangerously keeping the scoped `ApplicationDbContext` open past the HTTP request lifecycle. Verification email processes are now awaited synchronously to ensure stability.