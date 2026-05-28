# Feature Specification: User Authentication System

**Created**: 2026-05-28

**Status**: Clarified

**Input**: User description: "Implement US-01 (User Registration with Email Verification) and US-02 (Login with JWT + Refresh Tokens) in a Clean Architecture ASP.NET Core Web API."

---

## User Scenarios & Testing *(mandatory)*

### User Story 1 - New User Self-Registration (Priority: P1)

A new visitor wants to create an account so they can access the chat application. They provide their email address and a password. The system creates their account and sends a verification email. The user can log in immediately — email verification is not a login prerequisite for now. The verification flow exists so users can confirm ownership of their email at their own pace.

**Why this priority**: Registration is the entry point to the entire system. It is the foundational identity flow from which all other features originate.

**Independent Test**: Can be fully tested by submitting a registration request with a valid email/password, confirming the account is created, the verification email is received, the user can log in without verifying, and the verification link correctly marks the account as verified when clicked.

**Acceptance Scenarios**:

1. **Given** a visitor provides a valid, unused email address and a strong password, **When** they submit a registration request, **Then** their account is created (unverified) and a verification email is sent to the provided address within seconds.
2. **Given** a registration request is submitted successfully, **When** the user attempts to log in before verifying their email, **Then** the system allows login and issues a token pair (email verification is not enforced).
3. **Given** a visitor uses an email address that already has an account (verified or unverified), **When** they submit a registration request, **Then** the system rejects the request with a duplicate-email conflict response (no new account is created, no email sent).
4. **Given** a user receives a verification email and clicks the verification link, **When** the link is still within its 24-hour validity window, **Then** their account is marked as verified.
5. **Given** a user receives a verification email but waits more than 24 hours before clicking the link, **When** they click the expired link, **Then** the system rejects the verification attempt with a clear expiry message.
6. **Given** an unverified user whose verification token has expired, **When** they request a new verification email via the resend endpoint, **Then** a fresh 24-hour token is generated and a new verification email is sent; the old token is invalidated.

---

### User Story 2 - Secure Login with Short-Lived Access Token (Priority: P1)

A registered user (verified or unverified) wants to log in to the application. After providing valid credentials, the system issues a short-lived access token (15 minutes) for authorizing API calls and a long-lived refresh token (7 days) stored securely for session continuity.

**Why this priority**: Login is required for all authenticated features. Access token issuance is the primary security gate of the application.

**Independent Test**: Can be fully tested independently by supplying valid credentials of any registered user and confirming the response contains both a valid access token and a refresh token in an HttpOnly cookie, and that the access token can authorize a protected endpoint.

**Acceptance Scenarios**:

1. **Given** a registered user (verified or unverified) provides their correct email and password, **When** they submit a login request, **Then** the system returns a short-lived access token (15-minute expiry) and a long-lived refresh token (7-day expiry) stored in an HttpOnly cookie; the refresh token is also included in the response body.
2. **Given** a user provides an incorrect password or non-existent email, **When** they submit a login request, **Then** the system returns an unauthorized response with no token information leaked.

---

### User Story 3 - Silent Session Renewal via Token Rotation (Priority: P2)

A logged-in user's access token expires after 15 minutes. Rather than forcing the user to re-enter their credentials, the application automatically exchanges the valid refresh token for a new token pair, maintaining the session transparently.

**Why this priority**: Token rotation is essential for security and usability. Without it, users would need to re-authenticate every 15 minutes — an unacceptable experience. It also invalidates old tokens to prevent replay attacks.

**Independent Test**: Can be tested independently by simulating an expired access token scenario, sending a refresh request with a valid refresh token cookie, and confirming a new access token and rotated refresh token are returned while the old refresh token is invalidated.

**Acceptance Scenarios**:

1. **Given** a user holds a valid, non-expired refresh token (in an HttpOnly cookie), **When** they request a token refresh, **Then** the system issues a new access token and a new refresh token, and immediately invalidates the old refresh token (it cannot be used again).
2. **Given** a user presents an already-used (rotated) refresh token, **When** they request a token refresh, **Then** the system rejects the request with an unauthorized response, protecting against token replay attacks.
3. **Given** a user presents an expired refresh token (older than 7 days), **When** they request a token refresh, **Then** the system rejects the request and the user must log in again.

---

### User Story 4 - Explicit Logout & Session Termination (Priority: P2)

A user wants to explicitly end their session (e.g., logging out of a shared device). The system revokes their current refresh token so no further session renewal is possible from that token.

**Why this priority**: Logout is a security-critical feature for shared device scenarios and account safety. It prevents unauthorized access after a user steps away.

**Independent Test**: Can be tested by logging out with a valid refresh token and then immediately attempting a token refresh — the second request must fail.

**Acceptance Scenarios**:

1. **Given** a user is logged in with a valid refresh token, **When** they submit a logout request, **Then** the system revokes that refresh token and clears the HttpOnly cookie; any subsequent refresh attempt with the old token is rejected.
2. **Given** a user submits a logout request with no valid session token, **When** the request is processed, **Then** the system responds gracefully without error (idempotent logout).

---

### Edge Cases

- What happens when a user registers with a valid email but the email delivery fails silently?
- How does the system handle concurrent refresh token requests (race condition where two requests use the same refresh token simultaneously)?
- What happens when an attacker repeatedly submits invalid login credentials for a valid email address (brute-force)?
- What happens when a verification email link contains a tampered or malformed token?
- A user with an unverified, expired verification token is rejected on re-registration and must use the resend-verification endpoint to get a new token.

---

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The system MUST allow a new user to register by providing an email address and password, creating a unique, unverified account.
- **FR-002**: The system MUST send a time-limited verification email to the user upon successful registration.
- **FR-003**: The system MUST allow any registered user (verified or unverified) to log in with valid credentials; email verification is not enforced as a login prerequisite.
- **FR-004**: The system MUST reject duplicate registration attempts for an already-registered email address (regardless of verification status) with a conflict response.
- **FR-005**: The system MUST allow a user to verify their email address via a unique, single-use token delivered in the verification email, valid for 24 hours.
- **FR-006**: The system MUST provide a resend-verification endpoint that generates a new 24-hour token and sends a fresh verification email, invalidating any previously issued unused token for that user.
- **FR-007**: The system MUST allow any registered user to log in with their email and password and receive both an access token (15-minute expiry) and a refresh token (7-day expiry).
- **FR-008**: The system MUST deliver the refresh token via an HttpOnly cookie and also include it in the login response body.
- **FR-009**: The system MUST only allow one active refresh token per user session; receiving a new refresh token MUST invalidate the previous one.
- **FR-010**: The system MUST allow a client to exchange a valid refresh token for a new token pair (token rotation), invalidating the consumed refresh token immediately.
- **FR-011**: The system MUST reject token refresh requests that present a previously consumed or revoked refresh token.
- **FR-012**: The system MUST allow a user to explicitly log out, which revokes their current refresh token and clears the associated cookie.
- **FR-013**: The system MUST reject login requests with invalid credentials without revealing which part of the credentials (email or password) was incorrect.
- **FR-014**: Refresh tokens MUST be stored in a hashed form; the plaintext token is never persisted.

### Key Entities *(include if feature involves data)*

- **User**: A registered individual with an email address, a hashed password, and a verification status. The email address is the unique identifier for authentication purposes.
- **Email Verification Token**: A short-lived, single-use token associated with a user that proves ownership of their email address. It has an expiration timestamp and is invalidated once used.
- **Refresh Token**: A long-lived, single-use session credential associated with a user session. It carries expiration and revocation metadata, and tracks its replacement token to support rotation chain auditing.

---

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A new user can complete registration and receive their verification email in under 5 seconds from form submission.
- **SC-002**: Any registered user can log in and receive a valid token pair in under 2 seconds under normal load conditions.
- **SC-003**: 100% of refresh attempts using a previously consumed or revoked refresh token are rejected.
- **SC-004**: A logged-out user's former refresh token is unusable for session renewal within 1 second of logout completion.
- **SC-005**: Duplicate registration attempts for the same email are rejected 100% of the time with a conflict response, never creating a second account.
- **SC-006**: Email verification links expire reliably after 24 hours; no expired link can be used to verify an account.
- **SC-007**: At no point does a successful token refresh leave the old refresh token active; token rotation is atomic.
- **SC-008**: A resend-verification request always invalidates any previously active verification token for that user before issuing a new one.

---

## Assumptions

- Email verification is built and functional but is **not enforced as a login prerequisite** in v1; this constraint may be revisited in a future iteration.
- Users are assumed to have access to their email inbox to complete email verification; no alternative verification channel (e.g., SMS) is in scope.
- Password strength requirements follow industry-standard defaults (minimum length, common password rejection) without a custom policy needing specification here.
- Email sending is performed asynchronously to avoid blocking the registration response; transient email delivery failures are handled via retry mechanisms without surfacing errors to the user immediately.
- Mobile client support is out of scope for v1; the refresh token cookie strategy is designed for web browser clients.
- The application does not implement OAuth2 social login or SSO in this feature; only email/password authentication is in scope.
- Brute-force protection (rate limiting on login/registration endpoints) is a dependency assumed to be handled at the infrastructure or gateway level, not within this feature's scope.
- The existing `ApplicationUser` entity and `AppDbContext` with ASP.NET Core Identity scaffolding are already present in the codebase and will be extended rather than replaced.
- A single active refresh token per user means per-device sessions are not tracked separately; all devices share a single refresh token chain. Multi-device session management is out of scope.

---

## Clarifications

### Session 2026-05-28

- Q: Should the system allow re-registration with the same email once the verification token has expired? → A: No — re-registration is always rejected for an existing email regardless of verification/token status; users must use the resend-verification endpoint to obtain a new token.
- Q: Should email verification be enforced as a prerequisite for login? → A: No — email verification is not enforced for login in v1; all registered users can log in with valid credentials immediately after registration.
