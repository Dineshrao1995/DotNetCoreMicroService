namespace Identity.Application;

public sealed record RegisterRequest(string Email, string Password);

public sealed record LoginRequest(string Email, string Password);

public sealed record AuthResponse(string AccessToken, DateTime ExpiresUtc);

public sealed record UserProfileResponse(string UserId, string Email, IReadOnlyCollection<string> Roles);

public interface IAccessTokenService
{
    AuthResponse CreateAccessToken(string userId, string email, IReadOnlyCollection<string> roles);
}
