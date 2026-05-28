namespace Application.Abstractions.Interfaces.Services;

public interface ITokenService
{
    Task<string> GenerateAccessTokenAsync(object user);
    (string plaintext, string hash) GenerateRefreshToken();
    string HashToken(string plaintext);
}
