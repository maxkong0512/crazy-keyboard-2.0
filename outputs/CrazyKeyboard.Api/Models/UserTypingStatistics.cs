namespace CrazyKeyboard.Api.Models;

public sealed class UserTypingStatistics
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public long TotalTypedCharacters { get; set; }
    public long TotalCompletedArticles { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public User? User { get; set; }
}

public sealed class UserTypingEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string ClientEventId { get; set; } = string.Empty;
    public string ArticleId { get; set; } = string.Empty;
    public int AcceptedCharacters { get; set; }
    public bool ArticleCompleted { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
