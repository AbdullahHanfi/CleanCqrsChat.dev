namespace Application.Request.Auth;

public record VerifyEmailRequest(Guid UserId, string Token);
