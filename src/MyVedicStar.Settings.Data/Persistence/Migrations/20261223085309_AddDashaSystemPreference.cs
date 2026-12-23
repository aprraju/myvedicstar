using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyVedicStar.Settings.Data.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDashaSystemPreference : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DashaSystem",
                schema: "myvedicstarsettings",
                table: "UserSettings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "vimshottari");

            migrationBuilder.AddCheckConstraint(
                name: "CK_UserSettings_DashaSystem",
                schema: "myvedicstarsettings",
                table: "UserSettings",
                sql: "\"DashaSystem\" IN ('vimshottari','yogini','chara')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_UserSettings_DashaSystem",
                schema: "myvedicstarsettings",
                table: "UserSettings");

            migrationBuilder.DropColumn(
                name: "DashaSystem",
                schema: "myvedicstarsettings",
                table: "UserSettings");
        }
    }
}
