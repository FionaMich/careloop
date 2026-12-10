using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CareLoop.Assistant.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RetrievalStages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "retrieval_stages",
                table: "ai_events",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "retrieval_stages",
                table: "ai_events");
        }
    }
}
