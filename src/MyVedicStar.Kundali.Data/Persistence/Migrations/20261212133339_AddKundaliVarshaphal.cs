using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyVedicStar.Kundali.Data.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKundaliVarshaphal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "KundaliVarshaphal",
                schema: "myvedicstarkundali",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceRevision = table.Column<long>(type: "bigint", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ReturnInstantUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    NatalSunSiderealLongitude = table.Column<double>(type: "double precision", nullable: true),
                    Ayanamsa = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ComputedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KundaliVarshaphal", x => x.Id);
                    table.CheckConstraint("CK_KundaliVarshaphal_Instant", "(\"Status\" = 'ready' AND \"ReturnInstantUtc\" IS NOT NULL) OR (\"Status\" <> 'ready' AND \"ReturnInstantUtc\" IS NULL)");
                    table.CheckConstraint("CK_KundaliVarshaphal_Reason", "\"Reason\" IS NULL OR \"Reason\" IN ('natal-sun-unavailable', 'solar-return-not-found', 'not-enabled')");
                    table.CheckConstraint("CK_KundaliVarshaphal_Reason_Status", "(\"Status\" = 'ready' AND \"Reason\" IS NULL) OR (\"Status\" <> 'ready' AND \"Reason\" IS NOT NULL)");
                    table.CheckConstraint("CK_KundaliVarshaphal_SourceRevision", "\"SourceRevision\" > 0");
                    table.CheckConstraint("CK_KundaliVarshaphal_Status", "\"Status\" IN ('ready', 'withheld', 'not-evaluated')");
                    table.CheckConstraint("CK_KundaliVarshaphal_Year", "\"Year\" BETWEEN 1 AND 9999");
                    table.ForeignKey(
                        name: "FK_KundaliVarshaphal_User_UserId",
                        column: x => x.UserId,
                        principalSchema: "myvedicstar",
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_KundaliVarshaphal_UserProfileYear",
                schema: "myvedicstarkundali",
                table: "KundaliVarshaphal",
                columns: new[] { "UserId", "ProfileId", "Year" });

            migrationBuilder.CreateIndex(
                name: "UX_KundaliVarshaphal_UserProfileRevisionYear",
                schema: "myvedicstarkundali",
                table: "KundaliVarshaphal",
                columns: new[] { "UserId", "ProfileId", "SourceRevision", "Year" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KundaliVarshaphal",
                schema: "myvedicstarkundali");
        }
    }
}
