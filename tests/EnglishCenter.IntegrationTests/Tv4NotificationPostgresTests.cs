using EnglishCenter.Modules.MediaNotification.Domain.Feed;
using EnglishCenter.Modules.MediaNotification.Domain.Feedback;
using EnglishCenter.Modules.MediaNotification.Domain.Notifications;
using EnglishCenter.Modules.MediaNotification.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace EnglishCenter.IntegrationTests;

// Chỉ chạy khi có máy chủ PostgreSQL riêng (cùng biến môi trường với các test PostgreSQL khác).
public sealed class Tv4NotificationPostgresTests : IAsyncLifetime
{
    private string _server = string.Empty;
    private string _database = string.Empty;
    private string DbConnection => new NpgsqlConnectionStringBuilder(_server) { Database = _database }.ConnectionString;

    public async Task InitializeAsync()
    {
        var value = Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable);
        if (string.IsNullOrWhiteSpace(value)) return;
        _server = value;
        _database = "ec_tv4_test_" + Guid.NewGuid().ToString("N");
        await using var connection = new NpgsqlConnection(_server);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{_database}\"", connection);
        await command.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        if (_database.Length == 0) return;
        using var own = new NpgsqlConnection(DbConnection);
        NpgsqlConnection.ClearPool(own);
        await using var connection = new NpgsqlConnection(_server);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
    }

    private MediaNotificationDbContext Context() => new(new DbContextOptionsBuilder<MediaNotificationDbContext>().UseNpgsql(DbConnection,
        x => x.MigrationsHistoryTable("__EFMigrationsHistory", MediaNotificationSchema.Name)).Options);

    [PostgresFact]
    public async Task FeedbackReplyMigration_PreservesExistingFeedbackAndRollsBackLosingNotification()
    {
        var id = Guid.NewGuid();
        var student = Guid.NewGuid();
        var now = DateTime.UtcNow;
        await using var db = Context();
        await db.GetService<IMigrator>().MigrateAsync("20261118050706_FeedAuthorRateLimitIndexes");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO media_notification.feedbacks ("Id", "StudentId", "Title", "Content", "Rating", "Status", "CreatedAt", "Revision")
            VALUES ({id}, {student}, {"Original title"}, {"Original content"}, {5}, {"New"}, {now}, {Guid.NewGuid()})
            """);
        await db.Database.MigrateAsync();
        await using var other = Context();
        var first = await db.Feedbacks.SingleAsync();
        var stale = await other.Feedbacks.SingleAsync();
        Assert.Equal("Original content", first.Content);
        Assert.Null(first.Reply);

        first.RecordReply("First reply", Guid.NewGuid(), now);
        stale.RecordReply("Second reply", Guid.NewGuid(), now);
        db.Notifications.Add(Notification.Create(student, "FeedbackReplied", first.Revision, 0, "Reply", "Feedback", id, now));
        other.Notifications.Add(Notification.Create(student, "FeedbackReplied", stale.Revision, 0, "Reply", "Feedback", id, now));
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => other.SaveChangesAsync());
        Assert.Equal("First reply", (await db.Feedbacks.AsNoTracking().SingleAsync()).Reply);
        Assert.Equal(first.Revision, (await db.Notifications.SingleAsync()).SourceId);
    }

    [PostgresFact]
    public async Task Migration_EnforcesNotificationKey_LikeKey_AndRatingRange()
    {
        await using (var setup = Context()) await setup.Database.MigrateAsync();
        var now = DateTime.UtcNow;
        var (user, source) = (Guid.NewGuid(), Guid.NewGuid());
        Notification Make(int version) => Notification.Create(user, "SubmissionGraded", source, version, "t", "Assignment", Guid.NewGuid(), now);

        await using (var db = Context())
        {
            db.Notifications.AddRange(Make(1), Make(2));
            await db.SaveChangesAsync();
        }
        await using (var db = Context())
        {
            db.Notifications.Add(Make(1));
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
        }

        var post = ClassPost.Create(Guid.NewGuid(), user, "Student", "hi", now);
        await using (var db = Context())
        {
            db.Posts.Add(post);
            db.Likes.Add(PostLike.Create(post.Id, user, now));
            await db.SaveChangesAsync();
        }
        await using (var db = Context())
        {
            db.Likes.Add(PostLike.Create(post.Id, user, now));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        await using (var db = Context())
        {
            db.Feedbacks.Add(StudentFeedback.Create(user, "t", "c", 6, now));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }
}
