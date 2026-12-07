using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LectureSearch.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRetentionAndUserModelSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DeleteMediaAfterProcessing",
                table: "Videos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "MediaAvailable",
                table: "Videos",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateTable(
                name: "UserLanguageModelSettings",
                columns: table => new
                {
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Provider = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Model = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ProtectedApiKey = table.Column<string>(type: "character varying(6000)", maxLength: 6000, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserLanguageModelSettings", x => x.OwnerId);
                    table.ForeignKey(
                        name: "FK_UserLanguageModelSettings_AspNetUsers_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UserLanguageModelSettings");

            migrationBuilder.DropColumn(
                name: "DeleteMediaAfterProcessing",
                table: "Videos");

            migrationBuilder.DropColumn(
                name: "MediaAvailable",
                table: "Videos");
        }
    }
}
