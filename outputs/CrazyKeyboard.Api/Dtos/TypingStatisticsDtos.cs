namespace CrazyKeyboard.Api.Dtos;

public sealed record TypingStatisticsEventRequest(
    string ClientEventId,
    string? ArticleId,
    int AcceptedCharacters,
    bool ArticleCompleted);

public sealed record TypingStatisticsResponse(
    long TotalTypedCharacters,
    long TotalCompletedArticles,
    int AvatarLevel,
    string AvatarKey,
    DateTimeOffset UpdatedAt);
