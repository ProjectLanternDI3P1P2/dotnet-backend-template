using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Player.Infrastructure.Persistence;

namespace Player.Test.Integration.Players;

/// <summary>
/// Plays the TrackSessionLifecycle migration on a throw-away database holding sessions written
/// by the previous schema, so that existing rows are proven to move to the new catalogue.
/// </summary>
[Collection(PlayerEndpointCollection.Name)]
public sealed class TrackSessionLifecycleMigrationTests(PlayerEndpointFixture fixture)
{
    private const string PreviousMigration = "20261215173350_HeroDungeonProgression";
    private const string Migration = "20261216081232_TrackSessionLifecycle";

    private static readonly Guid StartedSession = Guid.Parse(
        "11111111-1111-1111-1111-111111111111"
    );
    private static readonly Guid LostSession = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid FailedSession = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid LobbySession = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Fact]
    public async Task Up_MovesExistingSessionsToTheNewCatalogue_AndDownRestoresThePreviousOnes()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        string database = $"migration_{Guid.NewGuid():N}";
        string connectionString = new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
        {
            Database = database,
        }.ConnectionString;
        await ExecuteAdminAsync($"CREATE DATABASE \"{database}\"");
        try
        {
            await using PlayerDbContext context = new(
                new DbContextOptionsBuilder<PlayerDbContext>().UseNpgsql(connectionString).Options
            );
            IMigrator migrator = context.GetService<IMigrator>();

            await migrator.MigrateAsync(PreviousMigration, cancellationToken);
            await SeedPreviousSchemaAsync(connectionString);

            await migrator.MigrateAsync(Migration, cancellationToken);

            (await StatusesAsync(connectionString))
                .Should()
                .BeEquivalentTo(
                    new Dictionary<Guid, string>
                    {
                        [StartedSession] = "Active",
                        [LostSession] = "Defeated",
                        [FailedSession] = "Failed",
                        [LobbySession] = "Lobby",
                    }
                );
            (await TransitionTargetsAsync(connectionString, StartedSession))
                .Should()
                .Equal("Lobby", "Active");
            (await TransitionTargetsAsync(connectionString, LostSession))
                .Should()
                .Equal("Lobby", "Active", "Defeated");
            (await CreatedAtAsync(connectionString, StartedSession))
                .Should()
                .Be(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));
            (await CreatedAtAsync(connectionString, LobbySession))
                .Should()
                .BeAfter(
                    DateTimeOffset.UtcNow.AddMinutes(-5),
                    "a session without history is dated now"
                );
            Func<Task> forgottenCreatedAt = () =>
                ExecuteAsync(
                    connectionString,
                    """
                    INSERT INTO game_session (id, creator_player_id, status, mode, progression_recorded)
                    VALUES (gen_random_uuid(), gen_random_uuid(), 'Lobby', 'Solo', false)
                    """
                );
            (await forgottenCreatedAt.Should().ThrowAsync<PostgresException>())
                .Which.SqlState.Should()
                .Be(PostgresErrorCodes.NotNullViolation);

            await migrator.MigrateAsync(PreviousMigration, cancellationToken);

            (await StatusesAsync(connectionString))[LostSession].Should().Be("Failed");
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await ExecuteAdminAsync($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)");
        }
    }

    private static Task SeedPreviousSchemaAsync(string connectionString) =>
        ExecuteAsync(
            connectionString,
            $"""
            INSERT INTO game_session (id, creator_player_id, status, mode, progression_recorded, termination_reason, started_at, last_active_at) VALUES
              ('{StartedSession}', gen_random_uuid(), 'Started', 'Solo', false, NULL, '2026-12-01 10:05+00', '2026-12-01 10:30+00'),
              ('{LostSession}', gen_random_uuid(), 'Failed', 'Solo', true, 'Defeat', '2026-12-02 10:05+00', '2026-12-02 11:00+00'),
              ('{FailedSession}', gen_random_uuid(), 'Failed', 'Solo', true, 'DungeonFailure', '2026-12-03 10:05+00', '2026-12-03 11:00+00'),
              ('{LobbySession}', gen_random_uuid(), 'Lobby', 'Solo', false, NULL, NULL, NULL);
            INSERT INTO game_session_transition (id, session_id, source_status, target_status, cause, actor, occurred_at) VALUES
              (gen_random_uuid(), '{StartedSession}', 'None', 'Lobby', 'LobbyCreated', 'player', '2026-12-01 10:00+00'),
              (gen_random_uuid(), '{StartedSession}', 'Lobby', 'Started', 'DungeonRunCreated', 'dungeon', '2026-12-01 10:05+00'),
              (gen_random_uuid(), '{LostSession}', 'None', 'Lobby', 'LobbyCreated', 'player', '2026-12-02 10:00+00'),
              (gen_random_uuid(), '{LostSession}', 'Lobby', 'Active', 'DungeonRunCreated', 'dungeon', '2026-12-02 10:05+00'),
              (gen_random_uuid(), '{LostSession}', 'Active', 'Failed', 'Defeat', 'dungeon', '2026-12-02 11:00+00');
            """
        );

    private static async Task<Dictionary<Guid, string>> StatusesAsync(string connectionString)
    {
        var statuses = new Dictionary<Guid, string>();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT id, status FROM game_session",
            connection
        );
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            statuses[reader.GetGuid(0)] = reader.GetString(1);
        return statuses;
    }

    private static async Task<List<string>> TransitionTargetsAsync(
        string connectionString,
        Guid sessionId
    )
    {
        var targets = new List<string>();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT target_status FROM game_session_transition WHERE session_id = @id ORDER BY occurred_at",
            connection
        );
        command.Parameters.AddWithValue("id", sessionId);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            targets.Add(reader.GetString(0));
        return targets;
    }

    private static async Task<DateTimeOffset> CreatedAtAsync(string connectionString, Guid id)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT created_at FROM game_session WHERE id = @id",
            connection
        );
        command.Parameters.AddWithValue("id", id);
        return new DateTimeOffset((DateTime)(await command.ExecuteScalarAsync())!, TimeSpan.Zero);
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private Task ExecuteAdminAsync(string sql) =>
        ExecuteAsync(
            new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
            {
                Database = "postgres",
            }.ConnectionString,
            sql
        );
}
