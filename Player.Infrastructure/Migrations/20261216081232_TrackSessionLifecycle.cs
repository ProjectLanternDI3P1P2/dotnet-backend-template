using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Player.Infrastructure.Migrations;

/// <summary>
/// Tracks the lifecycle of a game session: the creation timestamp becomes part of the session,
/// and the status catalogue becomes Lobby, Pending, Active, Paused, Completed, Defeated,
/// Abandoned and Failed. Existing rows are moved to the new catalogue: the legacy
/// <c>Started</c> status is folded into <c>Active</c> and a lost run, which was closed as
/// <c>Failed</c> with the <c>Defeat</c> cause, becomes <c>Defeated</c>.
/// </summary>
public partial class TrackSessionLifecycle : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "created_at",
            table: "game_session",
            type: "timestamp with time zone",
            nullable: false,
            defaultValueSql: "now()"
        );

        // A session was created by its first transition; fall back to its first known date.
        migrationBuilder.Sql(
            """
            UPDATE game_session AS session
            SET created_at = COALESCE(
                (SELECT MIN(transition.occurred_at)
                 FROM game_session_transition AS transition
                 WHERE transition.session_id = session.id),
                session.started_at,
                session.last_active_at,
                session.created_at
            );
            """
        );

        // The column is written by the application: a forgotten value must fail, not default.
        migrationBuilder.Sql("ALTER TABLE game_session ALTER COLUMN created_at DROP DEFAULT;");

        migrationBuilder.Sql("UPDATE game_session SET status = 'Active' WHERE status = 'Started';");
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET source_status = 'Active' WHERE source_status = 'Started';"
        );
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET target_status = 'Active' WHERE target_status = 'Started';"
        );

        migrationBuilder.Sql(
            "UPDATE game_session SET status = 'Defeated' WHERE status = 'Failed' AND termination_reason = 'Defeat';"
        );
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET target_status = 'Defeated' WHERE target_status = 'Failed' AND cause = 'Defeat';"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Paused and Pending did not exist: a session in these states was running or starting.
        migrationBuilder.Sql("UPDATE game_session SET status = 'Active' WHERE status = 'Paused';");
        migrationBuilder.Sql("UPDATE game_session SET status = 'Lobby' WHERE status = 'Pending';");
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET source_status = 'Active' WHERE source_status = 'Paused';"
        );
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET target_status = 'Active' WHERE target_status = 'Paused';"
        );
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET source_status = 'Lobby' WHERE source_status = 'Pending';"
        );
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET target_status = 'Lobby' WHERE target_status = 'Pending';"
        );

        // Defeated did not exist: a defeat was closed as Failed. Started was folded into Active,
        // which the previous code reads the same way, so it is not split back.
        migrationBuilder.Sql(
            "UPDATE game_session SET status = 'Failed' WHERE status = 'Defeated';"
        );
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET source_status = 'Failed' WHERE source_status = 'Defeated';"
        );
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET target_status = 'Failed' WHERE target_status = 'Defeated';"
        );

        migrationBuilder.DropColumn(name: "created_at", table: "game_session");
    }
}
