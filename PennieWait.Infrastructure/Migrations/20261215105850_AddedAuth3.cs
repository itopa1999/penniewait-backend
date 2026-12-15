using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PennieWait.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddedAuth3 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_two_factor_auth_UserPublicId",
                table: "two_factor_auth");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ChallengeExpiresAt",
                table: "two_factor_auth",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChallengeKey",
                table: "two_factor_auth",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "VerifiedAt",
                table: "two_factor_auth",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ChallengeExpiresAt",
                table: "two_factor_auth");

            migrationBuilder.DropColumn(
                name: "ChallengeKey",
                table: "two_factor_auth");

            migrationBuilder.DropColumn(
                name: "VerifiedAt",
                table: "two_factor_auth");

            migrationBuilder.CreateIndex(
                name: "IX_two_factor_auth_UserPublicId",
                table: "two_factor_auth",
                column: "UserPublicId",
                unique: true);
        }
    }
}
