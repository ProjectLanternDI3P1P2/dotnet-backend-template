using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Player.Infrastructure.Migrations;

/// <summary>
/// Tracks the lifecycle of a game session: the creation timestamp becomes part of the session,
/// and the legacy <c>Started</c> status is folded into <c>Active</c> now that the status
/// catalogue is Lobby, Pending, Active, Paused, Completed, Defeated, Abandoned and Failed.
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
            defaultValue: new DateTimeOffset(
                new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified),
                new TimeSpan(0, 0, 0, 0, 0)
            )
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
                now()
            );
            """
        );

        migrationBuilder.Sql("UPDATE game_session SET status = 'Active' WHERE status = 'Started';");
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET source_status = 'Active' WHERE source_status = 'Started';"
        );
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET target_status = 'Active' WHERE target_status = 'Started';"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "created_at", table: "game_session");
    }
}
