using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediAssist.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAiResponsePersistence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "StructuredResponseJson",
                table: "Messages",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SymptomAnalyses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SymptomSessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ResponseJson = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SymptomAnalyses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SymptomAnalyses_SymptomSessions_SymptomSessionId",
                        column: x => x.SymptomSessionId,
                        principalTable: "SymptomSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SymptomAnalyses_SymptomSessionId_CreatedAt",
                table: "SymptomAnalyses",
                columns: new[] { "SymptomSessionId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SymptomAnalyses");

            migrationBuilder.DropColumn(
                name: "StructuredResponseJson",
                table: "Messages");
        }
    }
}
