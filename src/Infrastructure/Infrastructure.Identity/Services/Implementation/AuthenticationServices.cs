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
        var user = await userManager.Users.Include(u => u.RefreshTokens).SingleOrDefaultAsync(u => u.Email == model.Email);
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
            .Include(u => u.RefreshTokens)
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
            .Include(u => u.RefreshTokens)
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

    public async Task<Result<string>> ResendVerificationEmailAsync(string email)
    {
        // Always return success to prevent email enumeration
        var user = await userManager.FindByEmailAsync(email);
        if (user is null || user.EmailConfirmed)
            return Result.Success(string.Empty);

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