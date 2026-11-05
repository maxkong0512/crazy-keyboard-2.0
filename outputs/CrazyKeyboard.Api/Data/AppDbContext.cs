using CrazyKeyboard.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace CrazyKeyboard.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<UserExternalLogin> ExternalLogins => Set<UserExternalLogin>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<UserTypingStatistics> TypingStatistics => Set<UserTypingStatistics>();
    public DbSet<UserTypingEvent> TypingEvents => Set<UserTypingEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Username).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Phone).HasMaxLength(32).IsRequired();
            entity.Property(x => x.NormalizedPhone).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Email).HasMaxLength(256).IsRequired();
            entity.Property(x => x.NormalizedEmail).HasMaxLength(256).IsRequired();
            entity.Property(x => x.PasswordHash).IsRequired();
            entity.HasIndex(x => x.NormalizedPhone).IsUnique();
            entity.HasIndex(x => x.NormalizedEmail).IsUnique();
            entity.HasIndex(x => x.Username).IsUnique();
        });

        modelBuilder.Entity<UserExternalLogin>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Provider).HasMaxLength(32).IsRequired();
            entity.Property(x => x.ProviderUserId).HasMaxLength(256).IsRequired();
            entity.HasIndex(x => new { x.Provider, x.ProviderUserId }).IsUnique();
            entity.HasOne(x => x.User).WithMany(x => x.ExternalLogins)
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Subscription>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Status).HasMaxLength(32).IsRequired();
            entity.HasIndex(x => x.UserId).IsUnique();
            entity.HasOne(x => x.User).WithOne(x => x.Subscription)
                .HasForeignKey<Subscription>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserTypingStatistics>(entity =>
        {
            entity.ToTable("UserTypingStatistics");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.UserId).IsUnique();
            entity.HasOne(x => x.User).WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserTypingEvent>(entity =>
        {
            entity.ToTable("UserTypingEvents");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ClientEventId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.ArticleId).HasMaxLength(256).IsRequired();
            entity.HasIndex(x => new { x.UserId, x.ClientEventId }).IsUnique();
        });
    }
}
