namespace CrazyKeyboard.Api.Dtos;

public sealed record RegisterRequest(string Phone, string Email, string Password);
public sealed record LoginRequest(string Account, string Password);
public sealed record ExternalLoginRequest(string AccessToken, string? AuthorizationCode, string? IdToken);
public sealed record AuthUserResponse(Guid Id, string Username, string Phone, string Email, DateTimeOffset? PhoneVerifiedAt);
public sealed record SubscriptionResponse(bool IsActive, string Status, DateTimeOffset? StartAt, DateTimeOffset? ExpireAt);
public sealed record AuthResponse(string Token, DateTimeOffset ExpiresAt, AuthUserResponse User, SubscriptionResponse Subscription);
