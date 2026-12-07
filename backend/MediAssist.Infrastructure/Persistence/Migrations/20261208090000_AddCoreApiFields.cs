using MediAssist.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediAssist.Infrastructure.Persistence.Migrations;

[DbContext(typeof(MediAssistDbContext))]
[Migration("20261208090000_AddCoreApiFields")]
public sealed class AddCoreApiFields : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "Sequence", table: "Messages", type: "integer", nullable: false, defaultValue: 0);
        migrationBuilder.Sql("""
            UPDATE "Messages" AS message
            SET "Sequence" = ranked.sequence
            FROM (
                SELECT "Id", ROW_NUMBER() OVER (PARTITION BY "ConversationId" ORDER BY "CreatedAt", "Id")::integer AS sequence
                FROM "Messages"
            ) AS ranked
            WHERE message."Id" = ranked."Id";
            """);
        migrationBuilder.DropIndex(name: "IX_Messages_ConversationId_CreatedAt", table: "Messages");
        migrationBuilder.CreateIndex(name: "IX_Messages_ConversationId_Sequence", table: "Messages", columns: new[] { "ConversationId", "Sequence" }, unique: true);

        migrationBuilder.AddColumn<string>(name: "SymptomName", table: "SymptomEntries", type: "character varying(200)", maxLength: 200, nullable: false, defaultValue: "");
        migrationBuilder.AddColumn<string>(name: "Status", table: "SymptomSessions", type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Active");
        migrationBuilder.AddCheckConstraint(name: "CK_SymptomSessions_Status", table: "SymptomSessions", sql: "\"Status\" IN ('Active', 'Completed', 'Archived')");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(name: "CK_SymptomSessions_Status", table: "SymptomSessions");
        migrationBuilder.DropIndex(name: "IX_Messages_ConversationId_Sequence", table: "Messages");
        migrationBuilder.DropColumn(name: "Sequence", table: "Messages");
        migrationBuilder.DropColumn(name: "SymptomName", table: "SymptomEntries");
        migrationBuilder.DropColumn(name: "Status", table: "SymptomSessions");
        migrationBuilder.CreateIndex(name: "IX_Messages_ConversationId_CreatedAt", table: "Messages", columns: new[] { "ConversationId", "CreatedAt" });
    }
}
