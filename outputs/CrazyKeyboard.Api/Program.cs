using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CrazyKeyboard.Api.Data;
using CrazyKeyboard.Api.Dtos;
using CrazyKeyboard.Api.Models;
using CrazyKeyboard.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Default")
        ?? "Data Source=crazy-keyboard.db"));
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<ContentCatalogService>();

string jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Jwt:Key is required.");
if (jwtKey.Length < 32)
    throw new InvalidOperationException("Jwt:Key must be at least 32 characters.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"],
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.EnsureCreatedAsync();
    await db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS UserTypingStatistics (
            Id TEXT NOT NULL CONSTRAINT PK_UserTypingStatistics PRIMARY KEY,
            UserId TEXT NOT NULL,
            TotalTypedCharacters INTEGER NOT NULL DEFAULT 0,
            TotalCompletedArticles INTEGER NOT NULL DEFAULT 0,
            UpdatedAt TEXT NOT NULL,
            CONSTRAINT FK_UserTypingStatistics_Users_UserId FOREIGN KEY (UserId) REFERENCES Users (Id) ON DELETE CASCADE
        );
        CREATE UNIQUE INDEX IF NOT EXISTS IX_UserTypingStatistics_UserId ON UserTypingStatistics (UserId);
        CREATE TABLE IF NOT EXISTS UserTypingEvents (
            Id TEXT NOT NULL CONSTRAINT PK_UserTypingEvents PRIMARY KEY,
            UserId TEXT NOT NULL,
            ClientEventId TEXT NOT NULL,
            ArticleId TEXT NOT NULL,
            AcceptedCharacters INTEGER NOT NULL,
            ArticleCompleted INTEGER NOT NULL,
            CreatedAt TEXT NOT NULL,
            CONSTRAINT FK_UserTypingEvents_Users_UserId FOREIGN KEY (UserId) REFERENCES Users (Id) ON DELETE CASCADE
        );
        CREATE UNIQUE INDEX IF NOT EXISTS IX_UserTypingEvents_UserId_ClientEventId ON UserTypingEvents (UserId, ClientEventId);
        """);
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Json(new { service = "crazy-keyboard-api", status = "running" }));
app.MapGet("/health", () => Results.Json(new
{
    status = "ok",
    service = "crazy-keyboard-api",
    serverTime = DateTimeOffset.UtcNow
}));

var auth = app.MapGroup("/api/auth");

auth.MapPost("/register", async (
    RegisterRequest request,
    AppDbContext db,
    IPasswordHasher<User> passwordHasher,
    JwtTokenService tokens) =>
{
    string phone = NormalizePhone(request.Phone);
    string email = NormalizeEmail(request.Email);
    if (!IsValidPhone(phone)) return Results.BadRequest(new { error = "invalid_phone" });
    if (!IsValidEmail(email)) return Results.BadRequest(new { error = "invalid_email" });
    if (!IsValidPassword(request.Password))
        return Results.BadRequest(new { error = "password_must_be_at_least_8_characters" });

    if (await db.Users.AnyAsync(x => x.NormalizedPhone == phone))
        return Results.Conflict(new { error = "phone_already_registered" });
    if (await db.Users.AnyAsync(x => x.NormalizedEmail == email))
        return Results.Conflict(new { error = "email_already_registered" });

    var user = new User
    {
        Phone = phone,
        NormalizedPhone = phone,
        Email = email,
        NormalizedEmail = email,
        Username = await GenerateUniqueUsernameAsync(db, phone)
    };
    user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
    user.Subscription = new Subscription { UserId = user.Id, Status = "Inactive" };
    db.Users.Add(user);

    try
    {
        await db.SaveChangesAsync();
    }
    catch (DbUpdateException)
    {
        return Results.Conflict(new { error = "phone_or_email_already_registered" });
    }

    return Results.Created($"/api/auth/me", BuildAuthResponse(user, tokens));
});

auth.MapPost("/login", async (
    LoginRequest request,
    AppDbContext db,
    IPasswordHasher<User> passwordHasher,
    JwtTokenService tokens) =>
{
    string account = request.Account.Trim();
    string normalizedEmail = NormalizeEmail(account);
    string normalizedPhone = NormalizePhone(account);
    User? user = await db.Users.Include(x => x.Subscription)
        .SingleOrDefaultAsync(x => x.NormalizedEmail == normalizedEmail || x.NormalizedPhone == normalizedPhone);

    if (user == null || !user.IsEnabled)
        return Results.Unauthorized();
    PasswordVerificationResult verification = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
    if (verification == PasswordVerificationResult.Failed)
        return Results.Unauthorized();

    user.LastLoginAt = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(BuildAuthResponse(user, tokens));
});

auth.MapGet("/me", async (ClaimsPrincipal principal, AppDbContext db, JwtTokenService tokens) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId))
        return Results.Unauthorized();
    User? user = await db.Users.Include(x => x.Subscription).SingleOrDefaultAsync(x => x.Id == userId);
    return user == null || !user.IsEnabled ? Results.Unauthorized() : Results.Ok(BuildAuthResponse(user, tokens));
}).RequireAuthorization();

auth.MapPost("/logout", () => Results.NoContent()).RequireAuthorization();

foreach (string provider in new[] { "wechat", "google", "apple" })
{
    auth.MapPost($"/external/{provider}", (ExternalLoginRequest _) =>
        Results.StatusCode(StatusCodes.Status501NotImplemented));
}

var subscription = app.MapGroup("/api/subscription").RequireAuthorization();
subscription.MapGet("/status", async (ClaimsPrincipal principal, AppDbContext db) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId))
        return Results.Unauthorized();
    Subscription? item = await db.Subscriptions.SingleOrDefaultAsync(x => x.UserId == userId);
    return Results.Ok(ToSubscriptionResponse(item));
});

var content = app.MapGroup("/api/v1").RequireAuthorization();
content.AddEndpointFilter(async (context, next) =>
{
    ClaimsPrincipal principal = context.HttpContext.User;
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId))
        return Results.Unauthorized();

    AppDbContext db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
    Subscription? subscription = await db.Subscriptions.SingleOrDefaultAsync(x => x.UserId == userId);
    bool active = subscription != null
        && string.Equals(subscription.Status, "Active", StringComparison.OrdinalIgnoreCase)
        && subscription.ExpireAt.HasValue
        && subscription.ExpireAt.Value > DateTimeOffset.UtcNow;
    if (!active)
        return Results.Json(new { error = "subscription_required" }, statusCode: StatusCodes.Status403Forbidden);

    return await next(context);
});

content.MapGet("/fighters/recommendation", (IConfiguration configuration) =>
{
    string fighterId = configuration["Fighters:DefaultRecommendationId"]?.Trim() ?? string.Empty;
    long catalogRevision = long.TryParse(configuration["Fighters:CatalogRevision"], out long revision)
        ? revision : 0;
    return Results.Ok(new FighterRecommendationResponse(fighterId, catalogRevision));
});

content.MapGet("/menu/collections", async (ContentCatalogService catalogService, CancellationToken cancellationToken) =>
{
    ContentCatalogDocument catalog = await catalogService.LoadCatalogAsync(cancellationToken);
    List<ContentCollectionMetadata> collections = catalog.Collections
        .Where(x => x.ShowInMenu)
        .OrderBy(x => x.SortOrder)
        .ThenBy(x => x.MenuSlot)
        .Select(ToPublicCollectionMetadata)
        .ToList();
    return Results.Ok(new ContentCatalogResponse
    {
        CatalogVersion = catalog.CatalogVersion,
        Collections = collections
    });
});

content.MapGet("/search/articles", async (
    string? q,
    ContentCatalogService catalogService,
    CancellationToken cancellationToken) =>
{
    ContentCatalogDocument catalog = await catalogService.LoadCatalogAsync(cancellationToken);
    string query = (q ?? string.Empty).Trim();
    List<ContentArticleMetadata> articles = catalog.Articles
        .Where(x => string.IsNullOrEmpty(query) || MatchesArticle(x, query))
        .Select(article => ToPublicArticleMetadata(article))
        .ToList();
    return Results.Ok(new ContentCatalogResponse
    {
        CatalogVersion = catalog.CatalogVersion,
        Articles = articles
    });
});

content.MapGet("/search/collections", async (
    string? q,
    ContentCatalogService catalogService,
    CancellationToken cancellationToken) =>
{
    ContentCatalogDocument catalog = await catalogService.LoadCatalogAsync(cancellationToken);
    string query = (q ?? string.Empty).Trim();
    List<ContentCollectionMetadata> collections = catalog.Collections
        .Where(x => string.IsNullOrEmpty(query) || MatchesCollection(x, query))
        .Select(ToPublicCollectionMetadata)
        .ToList();
    return Results.Ok(new ContentCatalogResponse
    {
        CatalogVersion = catalog.CatalogVersion,
        Collections = collections
    });
});

content.MapGet("/collections/{collectionId}", async (
    string collectionId,
    ContentCatalogService catalogService,
    CancellationToken cancellationToken) =>
{
    ContentCatalogDocument catalog = await catalogService.LoadCatalogAsync(cancellationToken);
    ContentCollectionMetadata? collection = await catalogService.LoadCollectionAsync(collectionId, cancellationToken)
        ?? ContentCatalogService.FindCollection(catalog, collectionId);
    if (collection == null) return Results.NotFound(new { error = "collection_not_found" });

    List<ContentArticleMetadata> articles = collection.ArticleIds
        .Select(id => ContentCatalogService.FindArticle(catalog, id))
        .Where(article => article != null)
        .Select(article => ToPublicArticleMetadata(article!))
        .ToList();
    return Results.Ok(new ContentCollectionDetailResponse
    {
        CollectionId = collection.CollectionId,
        Title = collection.Title,
        Description = collection.Description,
        CoverImageUrl = collection.CoverImageUrl,
        Category = collection.Category,
        Tags = collection.Tags,
        Difficulty = collection.Difficulty,
        ContentVersion = collection.ContentVersion,
        PracticeCount = collection.PracticeCount <= 0 ? 8 : collection.PracticeCount,
        ArticleIds = collection.ArticleIds ?? [],
        Articles = articles
    });
});

content.MapGet("/articles/metadata", async (
    string? ids,
    ContentCatalogService catalogService,
    CancellationToken cancellationToken) =>
{
    string[] articleIds = (ids ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();
    if (articleIds.Length == 0) return Results.BadRequest(new { error = "article_ids_required" });

    ContentCatalogDocument catalog = await catalogService.LoadCatalogAsync(cancellationToken);
    List<ContentArticleMetadata> articles = articleIds
        .Select(id => ContentCatalogService.FindArticle(catalog, id))
        .Where(article => article != null)
        .Select(article => ToPublicArticleMetadata(article!))
        .ToList();
    return Results.Ok(new ContentCatalogResponse
    {
        CatalogVersion = catalog.CatalogVersion,
        Articles = articles
    });
});

content.MapGet("/articles/{articleId}/content", async (
    string articleId,
    ContentCatalogService catalogService,
    CancellationToken cancellationToken) =>
{
    ContentArticleContentResponse? article = await catalogService.LoadArticleContentAsync(articleId, cancellationToken);
    return article == null
        ? Results.NotFound(new { error = "article_not_found" })
        : Results.Ok(article);
});

content.MapGet("/articles/{articleId}/audio/catalog", (
    string articleId,
    ContentCatalogService catalogService) =>
{
    string? path = catalogService.ResolveAudioFilePath(articleId, "audio-catalog.json");
    return path == null
        ? Results.NotFound(new { error = "audio_catalog_not_found" })
        : Results.File(path, "application/json");
});

content.MapGet("/articles/{articleId}/audio/{voiceId}/manifest", (
    string articleId,
    string voiceId,
    ContentCatalogService catalogService) =>
{
    string? path = catalogService.ResolveAudioFilePath(articleId, voiceId + "/manifest.json");
    return path == null
        ? Results.NotFound(new { error = "audio_manifest_not_found" })
        : Results.File(path, "application/json");
});

content.MapGet("/articles/{articleId}/audio/{voiceId}/{fileName}", (
    string articleId,
    string voiceId,
    string fileName,
    ContentCatalogService catalogService) =>
{
    string? path = catalogService.ResolveAudioFilePath(articleId, voiceId + "/" + fileName);
    if (path == null) return Results.NotFound(new { error = "audio_file_not_found" });
    string contentType = Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".mp3" => "audio/mpeg",
        ".ogg" => "audio/ogg",
        ".wav" => "audio/wav",
        _ => "application/octet-stream"
    };
    return Results.File(path, contentType);
});

content.MapGet("/profile/typing-statistics", async (
    ClaimsPrincipal principal,
    AppDbContext db) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId))
        return Results.Unauthorized();

    UserTypingStatistics statistics = await GetOrCreateTypingStatisticsAsync(db, userId);
    return Results.Ok(ToTypingStatisticsResponse(statistics));
});

content.MapGet("/menu/background", (ContentCatalogService catalogService) =>
{
    string metadataPath = catalogService.ResolveMenuBackgroundPath("menu-background.json");
    if (metadataPath == null) return Results.NotFound(new { error = "menu_background_not_configured" });
    using JsonDocument document = JsonDocument.Parse(File.ReadAllText(metadataPath));
    JsonElement root = document.RootElement;
    string backgroundId = root.TryGetProperty("backgroundId", out JsonElement id) ? id.GetString() ?? "main_menu" : "main_menu";
    string version = root.TryGetProperty("version", out JsonElement versionValue) ? versionValue.GetString() ?? "1" : "1";
    string fileName = root.TryGetProperty("fileName", out JsonElement file) ? file.GetString() ?? string.Empty : string.Empty;
    if (string.IsNullOrWhiteSpace(fileName)) return Results.NotFound(new { error = "menu_background_file_required" });
    if (catalogService.ResolveMenuBackgroundPath(fileName) == null)
        return Results.NotFound(new { error = "menu_background_file_not_found" });
    return Results.Ok(new MenuBackgroundResponse(
        backgroundId,
        version,
        "/api/v1/menu/background/image/" + Uri.EscapeDataString(fileName)));
});

content.MapGet("/menu/background/image/{fileName}", (string fileName, ContentCatalogService catalogService) =>
{
    string? path = catalogService.ResolveMenuBackgroundPath(fileName);
    if (path == null) return Results.NotFound(new { error = "menu_background_file_not_found" });
    string contentType = Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        _ => "application/octet-stream"
    };
    return Results.File(path, contentType);
});

content.MapPost("/profile/typing-statistics/events", async (
    TypingStatisticsEventRequest request,
    ClaimsPrincipal principal,
    AppDbContext db) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId))
        return Results.Unauthorized();
    if (string.IsNullOrWhiteSpace(request.ClientEventId))
        return Results.BadRequest(new { error = "client_event_id_required" });
    if (request.ClientEventId.Length > 128)
        return Results.BadRequest(new { error = "client_event_id_too_long" });
    if (request.AcceptedCharacters < 0)
        return Results.BadRequest(new { error = "accepted_characters_invalid" });

    UserTypingEvent? existingEvent = await db.TypingEvents.SingleOrDefaultAsync(x =>
        x.UserId == userId && x.ClientEventId == request.ClientEventId);
    if (existingEvent != null)
    {
        UserTypingStatistics existingStatistics = await GetOrCreateTypingStatisticsAsync(db, userId);
        return Results.Ok(ToTypingStatisticsResponse(existingStatistics));
    }

    UserTypingStatistics statistics = await GetOrCreateTypingStatisticsAsync(db, userId);
    statistics.TotalTypedCharacters += request.AcceptedCharacters;
    if (request.ArticleCompleted) statistics.TotalCompletedArticles++;
    statistics.UpdatedAt = DateTimeOffset.UtcNow;

    db.TypingEvents.Add(new UserTypingEvent
    {
        UserId = userId,
        ClientEventId = request.ClientEventId,
        ArticleId = (request.ArticleId ?? string.Empty).Trim(),
        AcceptedCharacters = request.AcceptedCharacters,
        ArticleCompleted = request.ArticleCompleted
    });
    await db.SaveChangesAsync();
    return Results.Ok(ToTypingStatisticsResponse(statistics));
});

app.Run();

static async Task<UserTypingStatistics> GetOrCreateTypingStatisticsAsync(AppDbContext db, Guid userId)
{
    UserTypingStatistics? statistics = await db.TypingStatistics.SingleOrDefaultAsync(x => x.UserId == userId);
    if (statistics != null) return statistics;

    statistics = new UserTypingStatistics { UserId = userId };
    db.TypingStatistics.Add(statistics);
    await db.SaveChangesAsync();
    return statistics;
}

static TypingStatisticsResponse ToTypingStatisticsResponse(UserTypingStatistics statistics)
{
    int level = statistics.TotalTypedCharacters < 1000 ? 1
        : statistics.TotalTypedCharacters < 10000 ? 2
        : statistics.TotalTypedCharacters < 100000 ? 3
        : 4;
    return new TypingStatisticsResponse(
        statistics.TotalTypedCharacters,
        statistics.TotalCompletedArticles,
        level,
        "typing_level_" + level,
        statistics.UpdatedAt);
}

static ContentArticleMetadata ToPublicArticleMetadata(ContentArticleMetadata article)
{
    return new ContentArticleMetadata
    {
        ArticleId = article.ArticleId,
        Title = article.Title,
        AuthorId = article.AuthorId,
        AuthorName = article.AuthorName,
        Dynasty = article.Dynasty,
        Tags = article.Tags ?? [],
        ContentVersion = article.ContentVersion,
        ContentUrl = $"/api/v1/articles/{Uri.EscapeDataString(article.ArticleId)}/content",
        ContentHash = article.ContentHash,
        ContentSize = article.ContentSize,
        Layout = article.Layout,
        AudioCatalogUrl = $"/api/v1/articles/{Uri.EscapeDataString(article.ArticleId)}/audio/catalog",
        CoverImageUrl = article.CoverImageUrl
    };
}

static ContentCollectionMetadata ToPublicCollectionMetadata(ContentCollectionMetadata collection)
{
    return new ContentCollectionMetadata
    {
        CollectionId = collection.CollectionId,
        Title = collection.Title,
        Description = collection.Description,
        CoverImageUrl = collection.CoverImageUrl,
        Category = collection.Category,
        Tags = collection.Tags ?? [],
        Difficulty = collection.Difficulty,
        ShowInMenu = collection.ShowInMenu,
        SortOrder = collection.SortOrder,
        MenuDisplayType = collection.MenuDisplayType,
        MenuSlot = collection.MenuSlot,
        ContentVersion = collection.ContentVersion,
        PracticeCount = collection.PracticeCount <= 0 ? 8 : collection.PracticeCount,
        CollectionUrl = $"/api/v1/collections/{Uri.EscapeDataString(collection.CollectionId)}",
        ArticleIds = []
    };
}

static bool MatchesArticle(ContentArticleMetadata article, string query) =>
    Contains(article.ArticleId, query) || Contains(article.Title, query) ||
    Contains(article.AuthorName, query) || Contains(article.Dynasty, query) ||
    (article.Tags ?? []).Any(tag => Contains(tag, query));

static bool MatchesCollection(ContentCollectionMetadata collection, string query) =>
    Contains(collection.CollectionId, query) || Contains(collection.Title, query) ||
    Contains(collection.Description, query) || Contains(collection.Category, query) ||
    (collection.Tags ?? []).Any(tag => Contains(tag, query));

static bool Contains(string? value, string query) =>
    !string.IsNullOrEmpty(value) && value.Contains(query, StringComparison.OrdinalIgnoreCase);

static AuthResponse BuildAuthResponse(User user, JwtTokenService tokens)
{
    var token = tokens.Create(user);
    return new AuthResponse(
        token.Token,
        token.ExpiresAt,
        new AuthUserResponse(user.Id, user.Username, user.Phone, user.Email, user.PhoneVerifiedAt),
        ToSubscriptionResponse(user.Subscription));
}

static SubscriptionResponse ToSubscriptionResponse(Subscription? item)
{
    bool active = item != null && string.Equals(item.Status, "Active", StringComparison.OrdinalIgnoreCase)
        && item.ExpireAt.HasValue && item.ExpireAt.Value > DateTimeOffset.UtcNow;
    return new SubscriptionResponse(active, item?.Status ?? "Inactive", item?.StartAt, item?.ExpireAt);
}

static string NormalizeEmail(string value) => value.Trim().ToLowerInvariant();

static string NormalizePhone(string value)
{
    string trimmed = value.Trim();
    string plus = trimmed.StartsWith('+') ? "+" : string.Empty;
    return plus + Regex.Replace(trimmed, "[^0-9]", string.Empty);
}

static bool IsValidEmail(string value) =>
    Regex.IsMatch(value, "^[^@\\s]+@[^@\\s]+\\.[^@\\s]+$", RegexOptions.CultureInvariant);

static bool IsValidPhone(string value) => Regex.IsMatch(value, "^\\+?[0-9]{6,20}$");
static bool IsValidPassword(string value) => !string.IsNullOrWhiteSpace(value) && value.Length >= 8;

static async Task<string> GenerateUniqueUsernameAsync(AppDbContext db, string phone)
{
    string suffix = phone.Length >= 4 ? phone[^4..] : phone.PadLeft(4, '0');
    const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    for (int attempt = 0; attempt < 100; attempt++)
    {
        int seed = Random.Shared.Next(0, letters.Length * letters.Length);
        string candidate = $"{letters[seed / letters.Length]}{letters[seed % letters.Length]}{suffix}";
        if (!await db.Users.AnyAsync(x => x.Username == candidate)) return candidate;
    }
    throw new InvalidOperationException("Could not generate a unique username.");
}
