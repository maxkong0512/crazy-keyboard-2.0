namespace CrazyKeyboard.Api.Models;

public sealed class Subscription
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public string Status { get; set; } = "Inactive";
    public DateTimeOffset? StartAt { get; set; }
    public DateTimeOffset? ExpireAt { get; set; }
    public string? PaymentProvider { get; set; }
    public string? ExternalTransactionId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
