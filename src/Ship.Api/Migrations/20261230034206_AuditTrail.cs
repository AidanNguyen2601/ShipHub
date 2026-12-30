using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ship.Api.Migrations
{
    /// <inheritdoc />
    public partial class AuditTrail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Changes",
                table: "Audit",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'");

            migrationBuilder.AddColumn<int>(
                name: "Edits",
                table: "Audit",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Ip",
                table: "Audit",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Who",
                table: "Audit",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            // Dòng cũ chỉ có mã người dùng: giữ tên lúc nâng cấp để còn đọc được nếu tài khoản bị đổi tên.
            migrationBuilder.Sql("UPDATE \"Audit\" a SET \"Who\" = left(u.\"FullName\", 100) FROM \"Users\" u WHERE a.\"UserId\" = u.\"Id\";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Changes",
                table: "Audit");

            migrationBuilder.DropColumn(
                name: "Edits",
                table: "Audit");

            migrationBuilder.DropColumn(
                name: "Ip",
                table: "Audit");

            migrationBuilder.DropColumn(
                name: "Who",
                table: "Audit");
        }
    }
}
