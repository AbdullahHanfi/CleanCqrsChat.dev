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