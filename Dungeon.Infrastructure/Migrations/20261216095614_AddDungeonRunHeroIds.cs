using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dungeon.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDungeonRunHeroIds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<Guid>>(
                name: "HeroIds",
                table: "DungeonRuns",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'"
            );

            migrationBuilder
                .CreateIndex(
                    name: "IX_DungeonRuns_HeroIds",
                    table: "DungeonRuns",
                    column: "HeroIds"
                )
                .Annotation("Npgsql:IndexMethod", "gin");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_DungeonRuns_HeroIds", table: "DungeonRuns");

            migrationBuilder.DropColumn(name: "HeroIds", table: "DungeonRuns");
        }
    }
}
