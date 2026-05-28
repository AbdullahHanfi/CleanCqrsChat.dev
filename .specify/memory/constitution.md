<!--
  SYNC IMPACT REPORT
  ==================
  Version change: 1.0.0 → 1.1.0 (remove MongoDB, full SQL Server persistence)
  Added sections: Unified SQL Server persistence with EF Core.
  Removed sections: MongoDB.
  Modified principles: VI (Database Discipline), I (Clean Architecture Layering).
  Templates requiring updates:
    ✅ .specify/memory/constitution.md (this file)
  Follow-up TODOs:
    - None.
-->

# CleanCqrsChat Constitution

## Core Principles

### I. Clean Architecture Layering (NON-NEGOTIABLE)

Every feature MUST respect the four-layer dependency rule:
**Domain → Application → Infrastructure → Presentation**.
No inner layer may reference an outer layer.

- **Domain**: Entities, value objects, domain events, repository interfaces, enums, and shared
  primitives (`Result<T>`, `Error`). Zero framework dependencies.
- **Application**: CQRS commands/queries + MediatR handlers, DTOs, FluentValidation validators,
  AutoMapper profiles, and external service interfaces (`IEmailService`, `ITokenService`, etc.).
  No direct infrastructure or framework imports.
- **Infrastructure**: EF Core `ApplicationDbContext` (unified context), repositories (`ChatRepository`,
  `MessageRepository`), Hangfire jobs, Redis cache service (`ICacheService`), Identity setup, email/file
  storage implementations.
  Implements interfaces declared in Application.
- **Presentation**: ASP.NET Core Web API controllers (thin — delegate to MediatR), SignalR hubs,
  `Program.cs` wiring, middleware (error handling, rate-limiting, audit logging).

**Rationale**: This boundary enforces testability, replaceability of infrastructure, and prevents
business logic from leaking into HTTP concerns.

### II. CQRS with MediatR (NON-NEGOTIABLE)

All use cases MUST be expressed as a MediatR `IRequest<T>` (command or query) with a paired
`IRequestHandler<TRequest, TResponse>`.

- Commands mutate state; queries are read-only.
- Controllers MUST remain thin: one `_mediator.Send(...)` call per action, no business logic.
- Pipeline behaviors (`IPipelineBehavior<,>`) are the ONLY place to add cross-cutting concerns
  (validation, logging, performance timing) that apply to all requests.
- `IRequestHandler` implementations MUST NOT call other handlers directly — compose via shared
  domain services or application service interfaces instead.

**Rationale**: Keeps each use case independently testable and prevents controller bloat.

### III. Security First

All authentication and authorization concerns MUST follow these non-negotiable rules:

- JWT access tokens: 15-minute expiry; refresh tokens: 7-day expiry, stored **hashed** in the DB.
- Refresh tokens MUST be rotated on use; the old token MUST be invalidated in the same transaction.
- All `/api/admin/*` routes MUST be guarded by the `AdminOnly` authorization policy.
- Block list checks MUST be enforced at the pipeline behavior level before any message is delivered.
- Passwords MUST be hashed via ASP.NET Identity's built-in PBKDF2 — no custom hashing.
- Sensitive user data (PII) MUST be anonymized on soft-delete (GDPR compliance).
- File upload MIME types MUST be validated by magic bytes, not extension alone.

**Rationale**: Security vulnerabilities are CRITICAL severity and block all other work.

### IV. Real-Time with SignalR (Strongly Typed)

All SignalR hubs MUST use a strongly typed client interface (`IHubContext<THub, TClient>`).

- Every authenticated hub MUST enforce JWT via `[Authorize]` and read the token from the
  query string for WebSocket compatibility.
- Hubs MUST NOT contain business logic — delegate to `IHubContext<,>` injected into
  application services for push delivery.
- Personal groups follow the convention `user:{userId}`; conversation groups `group:{groupId}`.
- Presence state MUST be stored in Redis (TTL-based) or `IMemoryCache` — **never** in SQL.
- Typing indicators are purely in-memory relay; zero DB writes are permitted for that flow.

**Rationale**: Keeps hub code minimal, maximizes testability, and prevents state duplication.

### V. Observability & Audit Trail

All operations of business significance MUST be observable:

- Serilog is the **only** logging framework. Use structured logging with enrichers
  (`UserId`, `RequestId`, `IpAddress`). `ILogger<T>` is injected — no static logger calls.
- An `IAuditLogger` service MUST write audit events to **both** the `AuditLogs` SQL table and
  the Serilog sink. Audited actions: login, logout, message delete, user suspend/delete,
  role change, report resolution.
- The `AuditLogs` table is **append-only**: no `UPDATE` or `DELETE` operations are permitted,
  and no API endpoint shall expose such operations.
- Performance-sensitive endpoints (analytics summary, active users) MUST log cache-miss latency.

**Rationale**: Provides an immutable incident-investigation trail and supports capacity planning.

### VI. Data Integrity & Database Discipline

- EF Core **Fluent API** (`OnModelCreating`) MUST be used for all schema configuration;
  Data Annotations are forbidden for schema overrides.
- Soft deletes MUST use `IsDeleted`/`DeletedAt` flags — physical row deletes are reserved for
  admin hard-delete and cascade scenarios only.
- LINQ queries MUST NOT execute inside loops (N+1 guard). Use `.Include()` or batched queries.
- Before any EF Core migration is applied to a shared environment, the developer MUST explicitly
  type: **`CONFIRM DATABASE MIGRATION`**.
- SQL Server is used exclusively for all domain persistence (including chat messages, attachments,
  reactions, and deliveries) mapped via EF Core, alongside Identity (users, roles, and tokens),
  audit logs, and other relational data.
- Background aggregation jobs (Hangfire) MUST pre-compute analytics into summary tables
  (`MessageStats`, `ConnectionStats`) to prevent raw-table aggregation on every request.

**Rationale**: Prevents data corruption, N+1 performance issues, and irreversible migrations.

## Technology Stack Constraints

| Concern | Technology | Notes |
|---|---|---|
| Web API | ASP.NET Core (.NET 8+) | Minimal controllers, thin endpoints |
| CQRS / Mediator | MediatR | One handler per use case |
| ORM | EF Core (SQL Server) | Fluent API only |
| Chat Persistence | EF Core (SQL Server) | Unified persistence model |
| Identity | ASP.NET Core Identity | JWT + refresh token rotation |
| Real-time | SignalR | Strongly typed hubs |
| Caching | Redis + IMemoryCache | Redis for presence; cache for analytics |
| Background Jobs | Hangfire | Email, analytics aggregation, cleanup |
| Validation | FluentValidation | Via MediatR pipeline behavior |
| Mapping | AutoMapper | Profiles in Application layer |
| Logging | Serilog | JSON structured output + Seq optional |
| File Storage | Local `/uploads` (dev) / Azure Blob (prod) | SAS tokens for presigned URLs |
| Email | MailKit or SendGrid | Via `IEmailService` abstraction |

## Development Workflow & Quality Gates

### Definition of Done (per story)

A story is **done** only when ALL of the following are true:

1. `dotnet build` passes with **zero errors** (critical warnings must be reported).
2. `dotnet test` passes with **zero failures**.
3. All acceptance criteria from `Stories.md` are met and verified via the story's acceptance
   test or manual verification.
4. The Constitution Check in `plan.md` passes (no unresolved violations).
5. Audit logging is wired for any admin or security-sensitive action in the story.
6. No placeholder tokens remain in any generated spec/plan/tasks artifact.

### Commit Discipline

- Conventional Commits format is **mandatory**: `feat:`, `fix:`, `refactor:`, `docs:`, `chore:`.
- AI model names (Gemini, Claude, ChatGPT) MUST NOT appear in commit messages.
- File moves/renames MUST use `git mv`; deletions MUST use `git rm`.
- If a file is both moved AND modified, execute `git mv` first, commit, then modify.

### Sprint Plan Alignment

Implementation follows the sprint plan defined in `Stories.md`:

| Sprint | Focus | Stories |
|---|---|---|
| Sprint 1 | Foundation | US-01, US-02, CH-01, AD-01 |
| Sprint 2 | Core Chat | CH-02, CH-03, CH-05, US-04, US-05 |
| Sprint 3 | Real-time & Presence | US-07, CH-06, CH-07, CH-08, NT-01, NT-03 |
| Sprint 4 | Users & Notifications | US-03, US-06, CH-04, NT-02, NT-04 |
| Sprint 5 | Admin & Analytics | AD-02–06, AN-01–04 |

## Governance

This constitution supersedes all other practices documented in the project. It is the authoritative
reference for architectural decisions and code review standards.

**Amendment procedure**:
1. Propose the amendment with a rationale in a pull request description.
2. The amendment requires explicit developer approval before merging.
3. Any amendment that removes or redefines a principle is a **MAJOR** version bump.
4. Any amendment that adds a principle or materially expands guidance is a **MINOR** bump.
5. Clarifications, wording fixes, and non-semantic changes are **PATCH** bumps.
6. `LAST_AMENDED_DATE` MUST be updated in the version line on every change.

**Compliance**: All PRs/code reviews must verify adherence to the principles above.
The `plan.md` Constitution Check gate MUST pass before implementation begins on any story.

**Runtime guidance**: See `Plan.md` for agent-specific execution instructions and `Stories.md`
for the full backlog with acceptance criteria.

**Version**: 1.1.0 | **Ratified**: 2026-05-28 | **Last Amended**: 2026-05-28
