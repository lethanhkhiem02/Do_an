using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Do_an_co_so.Migrations
{
    /// <inheritdoc />
    public partial class ThemCacheDiaChiToaDo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DiaChiToaDos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MaHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    DiaChiGoc = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Latitude = table.Column<double>(type: "float", nullable: false),
                    Longitude = table.Column<double>(type: "float", nullable: false),
                    ChinhXac = table.Column<bool>(type: "bit", nullable: false),
                    TenKhuVuc = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiaChiToaDos", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DiaChiToaDos_MaHash",
                table: "DiaChiToaDos",
                column: "MaHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DiaChiToaDos");
        }
    }
}
