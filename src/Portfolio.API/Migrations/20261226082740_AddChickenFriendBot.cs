using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Portfolio.API.Migrations
{
    /// <inheritdoc />
    public partial class AddChickenFriendBot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Bot",
                table: "ChatSessions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "sigma");

            migrationBuilder.AddColumn<string>(
                name: "WorkspaceCode",
                table: "ChatSessions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChatSessions_Bot",
                table: "ChatSessions",
                column: "Bot");

            migrationBuilder.CreateIndex(
                name: "IX_ChatSessions_WorkspaceCode",
                table: "ChatSessions",
                column: "WorkspaceCode");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ChatSessions_Bot",
                table: "ChatSessions");

            migrationBuilder.DropIndex(
                name: "IX_ChatSessions_WorkspaceCode",
                table: "ChatSessions");

            migrationBuilder.DropColumn(
                name: "Bot",
                table: "ChatSessions");

            migrationBuilder.DropColumn(
                name: "WorkspaceCode",
                table: "ChatSessions");
        }
    }
}
