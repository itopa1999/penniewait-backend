using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PennieWait.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddedAuth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PoolBankAccountId",
                table: "savings_circles");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_users_PublicId",
                table: "users",
                column: "PublicId");

            migrationBuilder.CreateTable(
                name: "two_factor_auth",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserPublicId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Method = table.Column<int>(type: "integer", nullable: false),
                    SecretKeyEncrypted = table.Column<string>(type: "text", nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    EnabledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastVerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ModifiedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DeletedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_two_factor_auth", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_two_factor_auth_UserPublicId",
                table: "two_factor_auth",
                column: "UserPublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_two_factor_auth_UserPublicId_Method",
                table: "two_factor_auth",
                columns: new[] { "UserPublicId", "Method" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_wallets_users_UserPublicId",
                table: "wallets",
                column: "UserPublicId",
                principalTable: "users",
                principalColumn: "PublicId",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_wallets_users_UserPublicId",
                table: "wallets");

            migrationBuilder.DropTable(
                name: "two_factor_auth");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_users_PublicId",
                table: "users");

            migrationBuilder.AddColumn<long>(
                name: "PoolBankAccountId",
                table: "savings_circles",
                type: "bigint",
                nullable: true);
        }
    }
}
