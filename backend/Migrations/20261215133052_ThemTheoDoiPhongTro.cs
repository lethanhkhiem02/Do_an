using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Do_an_co_so.Migrations
{
    /// <inheritdoc />
    public partial class ThemTheoDoiPhongTro : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaPhongTro",
                table: "ThongBaos",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TheoDoiPhongTros",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PhongTroId = table.Column<int>(type: "int", nullable: false),
                    NguoiDungId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    NgayTao = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TheoDoiPhongTros", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TheoDoiPhongTros_AspNetUsers_NguoiDungId",
                        column: x => x.NguoiDungId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TheoDoiPhongTros_PhongTro_PhongTroId",
                        column: x => x.PhongTroId,
                        principalTable: "PhongTro",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TheoDoiPhongTros_NguoiDungId",
                table: "TheoDoiPhongTros",
                column: "NguoiDungId");

            migrationBuilder.CreateIndex(
                name: "IX_TheoDoiPhongTros_PhongTroId_NguoiDungId",
                table: "TheoDoiPhongTros",
                columns: new[] { "PhongTroId", "NguoiDungId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TheoDoiPhongTros");

            migrationBuilder.DropColumn(
                name: "MaPhongTro",
                table: "ThongBaos");
        }
    }
}
