# API Contracts: Auth Endpoints

**Feature**: `specs/001-user-auth-system`
**Date**: 2026-05-28
**Base path**: `/api/auth`

---

## POST `/api/auth/register`

Registers a new user account and dispatches a verification email asynchronously.

### Request Body

```json
{
  "userName": "john_doe",
  "email": "john@example.com",
  "password": "P@ssw0rd!"
}
```

| Field | Type | Required | Constraints |
|---|---|---|---|
| `userName` | string | ✅ | 3–50 chars, alphanumeric + underscore |
| `email` | string | ✅ | Valid email format |
| `password` | string | ✅ | Min 8 chars, requires upper + lower + digit + symbol |

### Responses

| Status | Body | Condition |
|---|---|---|
| `201 Created` | `AuthResponse` | Account created successfully |
| `409 Conflict` | `ErrorResponse` | Email or username already registered |
| `400 Bad Request` | `ValidationErrorResponse` | Validation failure |

### Response Body (`201`)

```json
{
  "userName": "john_doe",
  "email": "john@example.com",
  "accessToken": "<jwt>",
  "accessTokenExpiry": "2026-05-28T19:15:00Z",
  "refreshToken": "<plaintext-token>",
  "refreshTokenExpiry": "2026-06-04T19:00:00Z",
  "isEmailVerified": false
}
```

**Cookie set**: `refreshToken=<plaintext>; HttpOnly; Secure; SameSite=Strict; Path=/api/auth; Expires=<7d>`

---

## POST `/api/auth/login`

Authenticates a registered user and issues a token pair.

### Request Body

```json
{
  "email": "john@example.com",
  "password": "P@ssw0rd!"
}
```

### Responses

| Status | Body | Condition |
|---|---|---|
| `200 OK` | `AuthResponse` | Credentials valid |
| `401 Unauthorized` | `ErrorResponse` | Invalid email or password (generic message) |

### Response Body (`200`)

Same shape as registration `201` response. `isEmailVerified` reflects current verification state.

**Cookie set**: `refreshToken=<plaintext>; HttpOnly; Secure; SameSite=Strict; Path=/api/auth; Expires=<7d>`

---

## POST `/api/auth/refresh`

Exchanges a valid refresh token for a new token pair (rotation).

### Request

Refresh token read from `HttpOnly` cookie **or** request body field `refreshToken` (cookie takes precedence).

```json
{
  "refreshToken": "<optional-if-no-cookie>"
}
```

### Responses

| Status | Body | Condition |
|---|---|---|
| `200 OK` | `AuthResponse` | Token valid and rotated |
| `401 Unauthorized` | `ErrorResponse` | Token expired, revoked, or not found |

**Cookie set**: new `refreshToken` cookie (old one replaced)

---

## POST `/api/auth/logout`

Revokes the current refresh token and clears the cookie.

### Request

Refresh token read from `HttpOnly` cookie **or** request body field `refreshToken`.

### Responses

| Status | Body | Condition |
|---|---|---|
| `204 No Content` | — | Token revoked (or no active token — idempotent) |

**Cookie cleared**: `refreshToken` cookie deleted (expired immediately)

---

## POST `/api/auth/verify-email`

Verifies the user's email address using the token from the verification email link.

### Request Body

```json
{
  "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "token": "<plaintext-verification-token>"
}
```

### Responses

| Status | Body | Condition |
|---|---|---|
| `200 OK` | `{ "message": "Email verified successfully." }` | Token valid and not expired |
| `400 Bad Request` | `ErrorResponse` | Token invalid, expired, or already used |

---

## POST `/api/auth/resend-verification`

Issues a fresh verification email, invalidating any existing token.

### Request Body

```json
{
  "email": "john@example.com"
}
```

### Responses

| Status | Body | Condition |
|---|---|---|
| `200 OK` | `{ "message": "Verification email sent." }` | Email exists in system (always returns 200 to prevent email enumeration) |

---

## Shared Response Shapes

### `AuthResponse`

```json
{
  "userName": "string",
  "email": "string",
  "accessToken": "string",
  "accessTokenExpiry": "ISO-8601 datetime",
  "refreshToken": "string",
  "refreshTokenExpiry": "ISO-8601 datetime",
  "isEmailVerified": "boolean"
}
```

### `ErrorResponse`

```json
{
  "message": "string"
}
```

### `ValidationErrorResponse`

```json
{
  "errors": {
    "fieldName": ["error message"]
  }
}
```

---

## Cookie Specification

| Attribute | Value |
|---|---|
| Name | `refreshToken` |
| HttpOnly | `true` |
| Secure | `true` (dev: `false` if HTTP) |
| SameSite | `Strict` |
| Path | `/api/auth` |
| Max-Age | 7 days |
