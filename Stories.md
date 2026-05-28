# Chat API — SpecKit Stories
> .NET REST API + SignalR | 5 Epics | 28 Stories | 84 Story Points

---

## Table of Contents
1. [Epic: User Features](#epic-user-features)
2. [Epic: Chat Features](#epic-chat-features)
3. [Epic: Notification System](#epic-notification-system)
4. [Epic: Admin Dashboard](#epic-admin-dashboard)
5. [Epic: Analytics](#epic-analytics)

---

# Epic: User Features
> 7 stories · 23 story points

---

## US-01: User Registration with Email Verification [VERIFIED]
**Story points:** 5  
**Tags:** ASP.NET Identity, SMTP, JWT

**User story:**  
As a new user, I want to register with my email and password so that I can create a verified account before accessing the chat application.

**Acceptance criteria:**
- [x] `POST /api/auth/register` accepts email + password and creates a new user record
- [x] A verification email is sent immediately after registration via MailKit or SendGrid
- [ ] User cannot login until their email is verified (returns 403 with clear message)
- [x] Duplicate email registration returns 409 Conflict
- [x] Email verification token expires after 24 hours
- [x] `POST /api/auth/verify-email` marks the user as verified

**Technical notes:**  
Use ASP.NET Core Identity for user management. Store verification token with expiry in a separate `EmailVerificationTokens` table or as a claim. Consider using a background job (Hangfire) for email sending to avoid blocking the response. Hash passwords with Identity's built-in PBKDF2.

---

## US-02: Login with JWT + Refresh Tokens [VERIFIED]
**Story points:** 5  
**Tags:** JWT, Refresh token, Cookie

**User story:**  
As a registered user, I want to login with my credentials and receive a short-lived access token and a long-lived refresh token so that I stay authenticated securely.

**Acceptance criteria:**
- [x] `POST /api/auth/login` returns `accessToken` (15 min expiry) and `refreshToken` (7 days expiry)
- [x] `POST /api/auth/refresh` accepts a valid refresh token and returns a new token pair (rotation)
- [x] `POST /api/auth/logout` revokes the current refresh token
- [x] 401 returned on invalid credentials or expired/revoked refresh token
- [x] Refresh token stored in an HttpOnly cookie and also returned in response body
- [x] Only one active refresh token per user session (old token invalidated on rotation)

**Technical notes:**  
Store refresh tokens in a `RefreshTokens` table with columns: `id`, `userId`, `token` (hashed), `expiresAt`, `revokedAt`, `replacedByToken`. Use `IHttpContextAccessor` to set the HttpOnly cookie. Consider separate JWT audiences for access vs refresh if needed.

---

## US-03: Profile Picture Upload
**Story points:** 3  
**Tags:** File upload, Storage, CDN

**User story:**  
As a user, I want to upload a profile picture so that other users can visually identify me in conversations.

**Acceptance criteria:**
- `PUT /api/users/me/avatar` accepts `multipart/form-data` with an image file
- Accepted formats: JPG, PNG only. Maximum size: 2 MB
- File type validated server-side by magic bytes, not just extension
- Returns a public URL to the stored image in the response
- Old avatar file is deleted from storage when a new one is uploaded
- Avatar URL included in all user response objects

**Technical notes:**  
Use `IFormFile` for upload. Validate MIME type server-side using magic bytes (e.g., `ImageSharp` or a custom byte-header check). Consider resizing to a standard dimension (e.g., 256×256) using `SixLabors.ImageSharp` before storage. Store in Azure Blob Storage (or local `/uploads` in dev). Return a CDN-backed URL in production.

---

## US-04: Online/Offline Presence Status
**Story points:** 3  
**Tags:** SignalR, Presence, Redis

**User story:**  
As a user, I want to see whether my contacts are online or offline so that I know if they are available to chat.

**Acceptance criteria:**
- Hub sets `status = online` for a user upon SignalR connection
- Hub sets `status = offline` on disconnect, with a 30-second grace period to handle brief reconnects
- `GET /api/users/{id}/status` returns the current presence status
- Status change is broadcast to the user's contacts via SignalR
- Status is stored in a fast in-memory store (Redis or `IMemoryCache`), not the main DB

**Technical notes:**  
Use Redis with a short TTL key per user for presence. Override `OnConnectedAsync` and `OnDisconnectedAsync` in the hub. Use `IHubContext<PresenceHub>` to push status updates. For the grace period, use a `CancellationTokenSource` with a 30-second delay before marking offline. Group name for broadcasting = `contacts:{userId}`.

---

## US-05: Last Seen Timestamp
**Story points:** 2  
**Tags:** Timestamp, Privacy

**User story:**  
As a user, I want to see when a contact was last active so that I have context on their availability.

**Acceptance criteria:**
- `LastSeen` field is updated on every authenticated request via middleware or action filter
- `GET /api/users/{id}` includes a `lastSeen` field in the response
- User can hide their `lastSeen` from non-contacts via a privacy setting
- Blocked users cannot see the `lastSeen` of a user who has blocked them
- `lastSeen` is not updated more than once per minute per user (throttled to reduce DB writes)

**Technical notes:**  
Implement as a middleware or `IAsyncActionFilter`. Cache the last update time per user in `IMemoryCache` (TTL = 1 min) to avoid a DB write on every request. Add a `ShowLastSeen` boolean flag to the user's privacy settings. Enforce visibility rules in the user profile query.

---

## US-06: Block and Report Users
**Story points:** 3  
**Tags:** Moderation, Block, Report

**User story:**  
As a user, I want to block or report another user so that I can protect myself from unwanted contact and flag abusive behavior.

**Acceptance criteria:**
- `POST /api/users/{id}/block` adds the target to the requester's block list
- `DELETE /api/users/{id}/block` removes the block
- A blocked user cannot send messages to the blocker or view their profile
- `POST /api/users/{id}/report` creates a report record with a reason enum + optional free text
- Report is added to the admin moderation queue
- User cannot report the same person more than once per 24 hours (rate limited)

**Technical notes:**  
Store blocks in a `UserBlocks(blockerId, blockedId, createdAt)` table with a unique constraint. Enforce block checks in a message-send middleware/pipeline behavior. Report reasons enum: `Spam`, `Harassment`, `InappropriateContent`, `Impersonation`, `Other`. Reports table: `id, reporterId, targetId, reason, description, status, createdAt`.

---

## US-07: Typing Indicator
**Story points:** 2  
**Tags:** SignalR, Real-time

**User story:**  
As a user, I want to see when someone is typing in a conversation so that I know a response is incoming.

**Acceptance criteria:**
- Client calls hub method `StartTyping(conversationId)` when user begins typing
- Hub broadcasts `TypingStarted(userId, conversationId)` to all other participants in the conversation
- Client calls `StopTyping(conversationId)` when done, broadcasting `TypingStopped(userId, conversationId)`
- If no `StopTyping` is received, the typing indicator automatically clears after 3 seconds
- Works in both 1-to-1 and group conversations
- No database writes — purely in-memory event relay

**Technical notes:**  
No DB writes needed. Server-side: relay the event to the conversation's SignalR group. Client-side: implement a debounce (e.g., 500 ms) before calling `StartTyping` and call `StopTyping` on blur or send. The 3-second auto-clear should be handled client-side via a timeout reset on each `TypingStarted` event received.

---

# Epic: Chat Features
> 8 stories · 27 story points

---

## CH-01: 1-to-1 Direct Messaging
**Story points:** 5  
**Tags:** DM, Conversation, SignalR

**User story:**  
As a user, I want to send direct messages to another user so that we can have a private conversation.

**Acceptance criteria:**
- `POST /api/conversations` with a `targetUserId` creates or returns an existing direct conversation
- `POST /api/conversations/{id}/messages` sends a message in that conversation
- Message is delivered in real-time to the recipient via SignalR (`MessageReceived` event)
- Message is persisted in DB with: `id`, `conversationId`, `senderId`, `content`, `createdAt`, `isDeleted`
- Sender cannot message a user who has blocked them (returns 403)
- `GET /api/conversations/{id}/messages` returns paginated message history (cursor-based)

**Technical notes:**  
Use a canonical conversation ID derived from sorted user IDs (e.g., hash or composite key) to prevent duplicate DM conversations. Conversation type: `Direct` vs `Group`. Use cursor-based pagination on `createdAt` for message history. Deliver via `IHubContext<ChatHub>` to the recipient's personal group.

---

## CH-02: Group Chat
**Story points:** 5  
**Tags:** Group, Members, Roles

**User story:**  
As a user, I want to create group conversations and invite others so that we can communicate as a team.

**Acceptance criteria:**
- `POST /api/groups` creates a group with a name and initial member list
- `POST /api/groups/{id}/members` allows admin to add new members
- `DELETE /api/groups/{id}/members/{userId}` allows admin to remove a member
- `DELETE /api/groups/{id}/members/me` allows any member to leave the group
- Messages broadcast in real-time to all active members via a SignalR group
- Group admin can update the group name and picture
- Minimum 2 members; maximum 500 members

**Technical notes:**  
`GroupMembers(groupId, userId, role, joinedAt, leftAt)` table. Soft-delete (set `leftAt`) on member leave. Roles: `Admin`, `Member`. SignalR group name = `group:{groupId}`. Add/remove users from SignalR group on member changes using `IHubContext`. Transfer admin role if the creator leaves.

---

## CH-03: Message Seen/Read Receipts
**Story points:** 3  
**Tags:** Read receipt, Status, SignalR

**User story:**  
As a user, I want to see when my messages have been read so that I know my contacts have seen them.

**Acceptance criteria:**
- A `MessageRead` event is triggered when the recipient views a message
- Read status stored per user per message in a `MessageReceipts(messageId, userId, readAt)` table
- `GET /api/messages/{id}/reads` returns the list of users who have read the message and when
- SignalR broadcasts a `SeenBy(messageId, userId, readAt)` event to the original sender
- Batch read updates supported: `POST /api/conversations/{id}/messages/read` accepts an array of message IDs
- In group chats, receipt shows per-member read status

**Technical notes:**  
Do not write a DB record for every message individually on scroll. Instead, collect message IDs client-side and batch-send to the endpoint. Use a background queue or `Task.Run` to process receipts asynchronously. Add a unique constraint on `(messageId, userId)` to prevent duplicate receipts.

---

## CH-04: Emoji Support
**Story points:** 1  
**Tags:** Unicode, Emoji

**User story:**  
As a user, I want to use emoji in my messages so that I can express tone and emotion in conversations.

**Acceptance criteria:**
- Messages are stored as UTF-8 text (SQL `nvarchar(max)`) and support full Unicode including emoji
- Message content is returned as-is without HTML-escaping or modification
- Database collation supports emoji characters (e.g., `SQL_Latin1_General_CP1_CI_AS` or `Latin1_General_100_CI_AS_SC_UTF8`)
- Maximum message length enforced: 4000 characters
- HTML tags in message content are stripped/sanitized to prevent XSS

**Technical notes:**  
Validate max length with a `[MaxLength(4000)]` attribute or FluentValidation. Sanitize HTML using `HtmlSanitizer` NuGet package — strip all tags but preserve plain text. Ensure EF Core migration sets the column with `nvarchar(max)` collation that supports supplementary characters.

---

## CH-05: File Attachments
**Story points:** 5  
**Tags:** File upload, Attachments, Storage

**User story:**  
As a user, I want to attach images and documents to my messages so that I can share files with my contacts.

**Acceptance criteria:**
- `POST /api/messages/upload` accepts a file and returns an `attachmentUrl`, `mimeType`, and `fileName`
- Accepted types: JPG, PNG, GIF, PDF, DOCX. Maximum file size: 10 MB
- File type validated server-side by magic bytes
- Message body includes `attachmentUrl`, `mimeType`, `fileName`, and `fileSize` fields
- File stored in Blob/disk storage — not stored as binary in the DB
- Download URL is a presigned URL (if using private storage) expiring after 1 hour

**Technical notes:**  
Use `IFormFile` with a custom `AllowedFileTypesAttribute`. Validate MIME by reading first bytes. Store metadata in an `Attachments` table: `id, messageId, storageKey, fileName, mimeType, fileSize, uploadedAt`. Consider a virus-scan hook point (ClamAV or cloud-based). For local dev, serve from `/uploads`. For prod, use Azure Blob with SAS tokens.

---

## CH-06: Message Reactions
**Story points:** 3  
**Tags:** Reactions, SignalR

**User story:**  
As a user, I want to react to messages with emoji so that I can respond quickly without sending a full message.

**Acceptance criteria:**
- `POST /api/messages/{id}/reactions` with `{ emoji: "👍" }` adds a reaction
- `DELETE /api/messages/{id}/reactions/{emoji}` removes the user's own reaction
- `GET /api/messages/{id}/reactions` returns reactions grouped by emoji with count and list of reactors
- `ReactionUpdated(messageId, emoji, count, userId, action)` broadcast via SignalR to all conversation participants
- A user can have at most one reaction of each emoji type per message
- No limit on different emoji types per message

**Technical notes:**  
`MessageReactions(id, messageId, userId, emoji, createdAt)` table with a unique constraint on `(messageId, userId, emoji)`. Broadcast via `IHubContext<ChatHub>` to the conversation group. Support at minimum: 👍 👎 ❤️ 😂 😮 😢. Consider a whitelist of allowed emoji to prevent abuse.

---

## CH-07: Message Editing
**Story points:** 3  
**Tags:** Edit, Audit

**User story:**  
As a user, I want to edit a message I sent so that I can correct mistakes within a reasonable time window.

**Acceptance criteria:**
- `PUT /api/messages/{id}` updates message content if the requester is the sender and within 15 minutes of `createdAt`
- Response includes `isEdited: true` and `editedAt` timestamp
- Original content is preserved in a `MessageHistory(messageId, content, editedAt)` table before overwrite
- SignalR broadcasts `MessageEdited(messageId, newContent, editedAt)` to all conversation participants
- Attempting to edit after 15 minutes returns 403 Forbidden with a clear error message
- Deleted messages cannot be edited

**Technical notes:**  
Calculate edit window: `editedAt <= createdAt + 15 minutes`. Store original content in `MessageHistory` before updating. Enforce ownership with an authorization handler or inline ownership check. Include edit history endpoint for admin: `GET /api/admin/messages/{id}/history`.

---

## CH-08: Message Deletion
**Story points:** 2  
**Tags:** Delete, Soft delete

**User story:**  
As a user, I want to delete a message I sent so that I can remove content I no longer want visible.

**Acceptance criteria:**
- `DELETE /api/messages/{id}` soft-deletes the message if the requester is the sender
- Soft-deleted message: `content = null`, `isDeleted = true`, `deletedAt = now`
- All other users see a "This message was deleted" placeholder where the message was
- SignalR broadcasts `MessageDeleted(messageId, conversationId)` to conversation participants
- Admin can hard-delete via `DELETE /api/admin/messages/{id}` (removes row entirely)
- Attachments associated with a hard-deleted message are also removed from storage

**Technical notes:**  
Never physically delete user-initiated deletions. Use soft delete with `IsDeleted` flag. The "deleted" placeholder text should be rendered client-side based on the `isDeleted` flag, not stored as content. Admin hard-delete should cascade to `MessageReactions`, `MessageReceipts`, and `Attachments`.

---

# Epic: Notification System
> 4 stories · 13 story points

---

## NT-01: In-App Real-Time Notifications
**Story points:** 3  
**Tags:** SignalR, In-app, Real-time

**User story:**  
As a user, I want to receive real-time in-app notifications so that I am informed of new messages and activity while I have the app open.

**Acceptance criteria:**
- `NotificationHub` pushes a `NewNotification` event to the connected user when a notification is created
- Notification payload includes: `type`, `preview`, `senderId`, `conversationId`, `createdAt`
- `GET /api/notifications` returns paginated notification history (newest first)
- `POST /api/notifications/{id}/read` marks a single notification as read
- `POST /api/notifications/read-all` marks all as read
- Unread notification count included in the notifications list response header or summary field

**Technical notes:**  
`Notifications(id, userId, type, payload JSON, isRead, createdAt)` table. Notification types enum: `NewMessage`, `Reaction`, `Mention`, `GroupInvite`, `UserReport`. Push via `IHubContext<NotificationHub>` to the user's personal group. Use a `INotificationService` abstraction so the same service can dispatch both in-app and email notifications.

---

## NT-02: Email Notifications for Missed Messages
**Story points:** 5  
**Tags:** Email, Background job, Hangfire

**User story:**  
As a user, I want to receive an email when I miss messages while offline so that I don't lose track of important conversations.

**Acceptance criteria:**
- A recurring Hangfire job runs every 15 minutes
- Job targets users who have been offline for more than 15 minutes and have unread messages since they went offline
- Email includes: sender name, message preview (truncated to 100 chars), conversation name, and a deep link
- Maximum one email per user per 15-minute window (throttled)
- User can opt out of email notifications via `notificationPreferences.email.newMessage = false`
- Opt-out preference is checked before sending

**Technical notes:**  
Use Hangfire with a recurring job: `RecurringJob.AddOrUpdate(...)`. Query: join `Users` (offline), `Messages` (unread, since `lastSeen`), `NotificationPreferences` (email enabled). Store `lastEmailSentAt` per user to enforce throttle. Use a Razor email template or a simple HTML string builder. MailKit or SendGrid for dispatch.

---

## NT-03: Push Notifications via SignalR
**Story points:** 3  
**Tags:** SignalR, Push, Groups

**User story:**  
As a user, I want to receive push notifications for new messages, reactions, and mentions so that I am kept up to date in real-time.

**Acceptance criteria:**
- Each authenticated user joins a personal SignalR group (`user:{userId}`) on hub connection
- Server pushes the following events: `MessageReceived`, `ReactionAdded`, `UserMentioned`, `GroupInvite`
- Event payload is minimal (IDs + preview only); client fetches full content separately
- Events respect block lists: blocked users do not receive events from blocked parties
- A fallback polling endpoint `GET /api/notifications/poll?since=` is available for non-SignalR clients
- Hub connections require a valid JWT token (`[Authorize]` on the hub)

**Technical notes:**  
Use strongly typed hub interface (`INotificationClient`). Dispatch events from application services via `IHubContext<NotificationHub, INotificationClient>`. Group join in `OnConnectedAsync`. Enforce JWT auth on hub using `services.AddAuthentication()` with `events.OnMessageReceived` to read token from query string for SignalR.

---

## NT-04: Notification Preferences
**Story points:** 2  
**Tags:** Settings, Preferences

**User story:**  
As a user, I want to configure which notifications I receive and how so that I only get notified about things that matter to me.

**Acceptance criteria:**
- `GET /api/users/me/notification-preferences` returns current preferences
- `PUT /api/users/me/notification-preferences` updates preferences
- Supported notification types: `new_message`, `reaction`, `mention`, `group_invite`
- Supported channels per type: `in_app`, `email`
- Default: all types enabled for all channels
- Preferences are respected by all notification dispatchers (in-app hub and email job)

**Technical notes:**  
Store as a JSON column `NotificationPreferences` on the `Users` table, or as a normalized `UserNotificationPreferences(userId, notificationType, channel, isEnabled)` table. Deserialize with a strongly typed DTO. Inject a `INotificationPreferencesService` that is called before dispatching any notification.

---

# Epic: Admin Dashboard
> 6 stories · 16 story points

---

## AD-01: Admin Authentication + Role Guard
**Story points:** 2  
**Tags:** Roles, Authorization, Policy

**User story:**  
As an admin, I want a protected admin area accessible only to users with the Admin role so that regular users cannot access management features.

**Acceptance criteria:**
- Admin role assigned via DB seed script or manual `UserRoles` table update
- All `/api/admin/*` routes decorated with `[Authorize(Roles = "Admin")]` or equivalent policy
- Non-admin user accessing admin routes receives 403 Forbidden (not 401)
- Admin actions are logged to the audit log with `userId`, `ip`, `action`, `timestamp`
- Admin JWT includes a `role: Admin` claim
- Admin login flow is the same as regular login (no separate endpoint)

**Technical notes:**  
Use ASP.NET Core Identity roles. Apply `[Authorize(Policy = "AdminOnly")]` via a policy that checks the `Admin` role. Consider requiring a separate `admin` audience in the JWT for additional security. Register the policy in `Program.cs`. All admin controllers inherit from a base `AdminControllerBase` that applies the policy attribute.

---

## AD-02: User Management
**Story points:** 3  
**Tags:** CRUD, User management

**User story:**  
As an admin, I want to view, search, suspend, and delete user accounts so that I can manage the user base and enforce platform rules.

**Acceptance criteria:**
- `GET /api/admin/users` supports keyword search (name/email), pagination (page/size), and filters (status: active/suspended/deleted)
- `GET /api/admin/users/{id}` returns full profile including registration date, message count, report count
- `POST /api/admin/users/{id}/suspend` with `{ reason, durationDays }` sets `suspendedUntil`
- Suspended user receives 403 on login with a message indicating the suspension end date
- `DELETE /api/admin/users/{id}` soft-deletes the account (sets `deletedAt`, anonymizes PII)
- All actions logged to audit log

**Technical notes:**  
Suspension: add `SuspendedUntil` and `SuspensionReason` to the `Users` table. Check suspension in the JWT validation middleware or login handler. Soft delete: set `DeletedAt`, clear `Email`, `FullName` to anonymized values (`[deleted]`), revoke all refresh tokens. PII anonymization is required for GDPR compliance.

---

## AD-03: Message Moderation
**Story points:** 5  
**Tags:** Moderation, Search, Content

**User story:**  
As an admin, I want to search and review messages across the platform and remove harmful content so that the platform remains safe.

**Acceptance criteria:**
- `GET /api/admin/messages` supports keyword search, date range filter, and user filter with pagination
- `GET /api/admin/messages/{id}` returns the message in context (surrounding messages in conversation)
- `DELETE /api/admin/messages/{id}` hard-deletes the message, cascading to reactions and receipts
- All moderation actions recorded in audit log: `adminId`, `messageId`, `action`, `reason`, `timestamp`
- Moderated message's conversation participants notified that content was removed
- Search results include `conversationId`, `senderId`, `senderName`, `content preview`, `createdAt`

**Technical notes:**  
Enable SQL Server Full-Text Search on the `Messages.Content` column, or integrate Elasticsearch for scalable content search. Index: `Messages(content, senderId, conversationId, createdAt)`. Return a context window of ±5 messages around the target. Admin hard delete should call the same storage cleanup service as file deletion.

---

## AD-04: Reported Users Queue
**Story points:** 3  
**Tags:** Reports, Queue, Moderation

**User story:**  
As an admin, I want to review user reports submitted by other users so that I can investigate and action complaints appropriately.

**Acceptance criteria:**
- `GET /api/admin/reports` returns paginated open reports with reporter details, target details, reason, and timestamp
- `GET /api/admin/reports/{id}` returns full report detail including recent messages from the target user
- `PATCH /api/admin/reports/{id}` accepts `status`: `reviewed`, `dismissed`, or `actioned`
- Setting status to `actioned` optionally triggers a user suspension (if `suspendDays` provided in body)
- Reporter receives an in-app notification when their report is resolved
- Admin cannot resolve a report without providing a `reviewNote`

**Technical notes:**  
`Reports(id, reporterId, targetId, reason, description, status, reviewedBy, reviewNote, reviewedAt, createdAt)` table. Status enum: `Open`, `Reviewed`, `Dismissed`, `Actioned`. Wire resolution notification through `INotificationService`. Add filter support: `GET /api/admin/reports?status=open&reason=harassment`.

---

## AD-05: Audit Logs with Serilog
**Story points:** 3  
**Tags:** Serilog, Audit, Structured logging

**User story:**  
As an admin, I want a searchable audit trail of all admin and sensitive user actions so that I can track changes and investigate incidents.

**Acceptance criteria:**
- Serilog configured with structured JSON output to a dedicated audit sink (separate file or Seq)
- Audit events logged for: login, logout, message delete, user suspend, user delete, role change, report resolution
- Each audit event includes: `userId`, `ipAddress`, `userAgent`, `action`, `targetId`, `timestamp`, `additionalData`
- `GET /api/admin/audit-logs` supports filter by `dateFrom`, `dateTo`, `action`, `userId` with pagination
- Audit logs are stored in the DB (`AuditLogs` table) AND written to Serilog sink
- Audit log records cannot be deleted via any API endpoint

**Technical notes:**  
Configure Serilog in `Program.cs` with `WriteTo.File(formatter: new JsonFormatter(), ...)` and optionally `WriteTo.Seq(...)`. Create an `IAuditLogger` service that writes to both DB and Serilog. Use Serilog enrichers: `WithProperty("UserId", ...)`, `WithProperty("RequestId", ...)`. The `AuditLogs` DB table is append-only — no update/delete endpoints or EF migrations that allow deletion.

---

## AD-06: SignalR Connection Monitoring
**Story points:** 2  
**Tags:** SignalR, Monitoring, Dashboard

**User story:**  
As an admin, I want to monitor active SignalR connections so that I can understand real-time usage and identify anomalies.

**Acceptance criteria:**
- `GET /api/admin/connections` returns: total connected users, list of connected `userId` + `connectionId` + `connectedAt`
- Connect and disconnect events stored in `ConnectionEvents(userId, connectionId, event, ipAddress, timestamp)` table
- `GET /api/admin/connections/stats?period=24h` returns hourly peak and average concurrent connections
- Admin can force-disconnect a specific user: `DELETE /api/admin/connections/{userId}`
- Connection events pruned automatically after 30 days (Hangfire cleanup job)
- Dashboard summary includes current `onlineNow` count

**Technical notes:**  
Track connections in a `ConcurrentDictionary<string, ConnectionInfo>` (in-memory) or Redis for multi-server setups. Use `IHubContext<ChatHub>` to call `AbortAsync()` on a specific connection for force-disconnect. Hourly stats calculated from `ConnectionEvents` table with a SQL window aggregation query. Wire into the analytics summary endpoint.

---

# Epic: Analytics
> 4 stories · 11 story points

---

## AN-01: Messages Per Day Metric
**Story points:** 3  
**Tags:** Aggregation, Background job, SQL

**User story:**  
As an admin, I want to see how many messages are sent per day so that I can track platform engagement over time.

**Acceptance criteria:**
- A nightly Hangfire job aggregates message count by date and type (direct vs group)
- `GET /api/analytics/messages-per-day?from=2024-01-01&to=2024-01-31` returns daily totals
- Response includes: `date`, `directMessages`, `groupMessages`, `total` per day
- Date range defaults to the last 30 days if not specified
- Results sorted by date ascending
- Admin dashboard chart consumes this endpoint

**Technical notes:**  
Store aggregated stats in `MessageStats(date, type, count)` table for query performance — avoid aggregating raw `Messages` table on every request. Run nightly job at 02:00 UTC. Backfill job available for initial population. Add index on `Messages(createdAt, conversationId)` to support the aggregation query efficiently.

---

## AN-02: Most Active Users
**Story points:** 3  
**Tags:** Ranking, Leaderboard, SQL

**User story:**  
As an admin, I want to see which users are most active so that I can identify power users and potential abusers.

**Acceptance criteria:**
- `GET /api/analytics/active-users?period=7d` returns top 20 users ranked by message count
- Response per user: `userId`, `username`, `avatarUrl`, `messageCount`, `lastActive`
- Period options: `1d`, `7d`, `30d` (default: `7d`)
- Results cached for 15 minutes using `IMemoryCache`
- Cache invalidated on period change
- Response includes total users in the given period as metadata

**Technical notes:**  
Query: `SELECT TOP 20 senderId, COUNT(*) as messageCount FROM Messages WHERE createdAt >= @from GROUP BY senderId ORDER BY messageCount DESC`. Join with `Users` for profile data. Add composite index on `Messages(senderId, createdAt)`. Cache key = `active-users:{period}`. Consider a background job to pre-warm this cache every 15 minutes.

---

## AN-03: SignalR Connection Stats
**Story points:** 3  
**Tags:** SignalR, Metrics, Time-series

**User story:**  
As an admin, I want to view SignalR connection statistics over time so that I can understand real-time usage patterns and plan capacity.

**Acceptance criteria:**
- `GET /api/analytics/connections?period=24h` returns data points at hourly intervals
- Each data point includes: `timestamp`, `peakConcurrent`, `averageConcurrent`, `totalConnections`
- Period options: `1h` (by minute), `24h` (by hour), `7d` (by day)
- Data sourced from `ConnectionEvents` table (logged by AD-06)
- Results cached for 5 minutes
- Supports filtering by `from` and `to` query parameters

**Technical notes:**  
Calculate concurrent connections per interval using a sweep-line algorithm over `connect`/`disconnect` events. SQL approach: use a CTE to generate time buckets and count overlapping sessions. `ConnectionEvents` table must be pruned after 30 days (see AD-06 cleanup job). Consider pre-aggregating into a `ConnectionStats` table similar to `MessageStats`.

---

## AN-04: Analytics Dashboard Summary Endpoint
**Story points:** 2  
**Tags:** Summary, Dashboard, Performance

**User story:**  
As an admin, I want a single summary endpoint for the dashboard landing page so that key metrics load quickly in one request.

**Acceptance criteria:**
- `GET /api/analytics/summary` returns a single JSON object with all key metrics
- Fields: `totalUsers`, `activeToday` (sent ≥1 message), `messagesToday`, `onlineNow`, `openReports`
- Response cached for 5 minutes (`IMemoryCache`)
- Cache manually invalidatable via `POST /api/admin/cache/clear` (admin only)
- Response time target: < 200ms (achieved via caching)
- Each field sourced from its respective optimized query or in-memory store

**Technical notes:**  
Run all sub-queries in parallel using `Task.WhenAll(...)` to minimize latency on cache miss. `onlineNow` sourced from the presence Redis store or in-memory dictionary. `openReports` queried directly from `Reports` table (fast indexed count). Cache the entire response object, not individual fields. Log cache miss latency to Serilog for performance monitoring.

---

## Summary

| Epic | Stories | Story Points |
|------|---------|-------------|
| User Features | 7 | 23 |
| Chat Features | 8 | 27 |
| Notification System | 4 | 13 |
| Admin Dashboard | 6 | 16 |
| Analytics | 4 | 11 |
| **Total** | **28** | **84** |

---

## Suggested Sprint Plan

| Sprint | Stories | Points |
|--------|---------|--------|
| Sprint 1 — Foundation | US-01, US-02, CH-01, AD-01 | 17 |
| Sprint 2 — Core Chat | CH-02, CH-03, CH-05, US-04, US-05 | 19 |
| Sprint 3 — Real-time & Presence | US-07, CH-06, CH-07, CH-08, NT-01, NT-03 | 16 |
| Sprint 4 — Users & Notifications | US-03, US-06, CH-04, NT-02, NT-04 | 14 |
| Sprint 5 — Admin & Analytics | AD-02, AD-03, AD-04, AD-05, AD-06, AN-01, AN-02, AN-03, AN-04 | 18 |
