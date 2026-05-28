namespace Infrastructure.Identity.Helper;

public class Jwt
{
    public string Key { get; init; } 
    public string Issuer { get; init; } 
    public string Audience { get; init; } 
    public int AccessTokenMinutes { get; init; } 
}