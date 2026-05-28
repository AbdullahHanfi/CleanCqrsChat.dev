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

public class TokenService(UserManager<ApplicationUser> userManager, IOptionsMonitor<Jwt> jwt) : ITokenService
{
    private readonly Jwt _jwt  = jwt.CurrentValue;

    public async Task<string> GenerateAccessTokenAsync(object userObj)
    {
        if (userObj is not ApplicationUser user)
            throw new ArgumentException("User must be of type ApplicationUser", nameof(userObj));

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
