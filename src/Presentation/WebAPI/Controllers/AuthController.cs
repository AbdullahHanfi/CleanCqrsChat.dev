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
