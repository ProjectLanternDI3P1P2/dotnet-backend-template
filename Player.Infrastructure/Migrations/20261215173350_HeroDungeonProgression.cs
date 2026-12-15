using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Player.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class HeroDungeonProgression : Migration
    {
        private static readonly string[] RunHeroColumns = ["dungeon_run_id", "hero_id"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "dungeon_level",
                table: "hero",
                type: "integer",
                nullable: false,
                defaultValue: 1
            );

            migrationBuilder.AddColumn<int>(
                name: "dungeon_level_after",
                table: "game_session_member",
                type: "integer",
                nullable: true
            );

            migrationBuilder.AddColumn<int>(
                name: "dungeon_level_at_start",
                table: "game_session_member",
                type: "integer",
                nullable: true
            );

            migrationBuilder.AddColumn<Guid>(
                name: "dungeon_run_id",
                table: "game_session_member",
                type: "uuid",
                nullable: true
            );

            migrationBuilder.AddColumn<int>(
                name: "dungeon_level",
                table: "game_session",
                type: "integer",
                nullable: true
            );

            migrationBuilder.AddCheckConstraint(
                name: "CK_hero_dungeon_level",
                table: "hero",
                sql: "dungeon_level >= 1"
            );

            migrationBuilder.CreateIndex(
                name: "IX_game_session_member_dungeon_run_id_hero_id",
                table: "game_session_member",
                columns: RunHeroColumns,
                unique: true,
                filter: "dungeon_run_id IS NOT NULL"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "CK_hero_dungeon_level", table: "hero");

            migrationBuilder.DropIndex(
                name: "IX_game_session_member_dungeon_run_id_hero_id",
                table: "game_session_member"
            );

            migrationBuilder.DropColumn(name: "dungeon_level", table: "hero");

            migrationBuilder.DropColumn(name: "dungeon_level_after", table: "game_session_member");

            migrationBuilder.DropColumn(
                name: "dungeon_level_at_start",
                table: "game_session_member"
            );

            migrationBuilder.DropColumn(name: "dungeon_run_id", table: "game_session_member");

            migrationBuilder.DropColumn(name: "dungeon_level", table: "game_session");
        }
    }
}
