using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Do_an_co_so.Migrations
{
    /// <inheritdoc />
    public partial class ThemSucChuaPhongTro : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CCCDSau",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "CCCDTruoc",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "SoCCCDQuetDuoc",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "TrangThaiXacThuc",
                table: "AspNetUsers");

            migrationBuilder.AddColumn<int>(
                name: "SoNguoiDangO",
                table: "PhongTro",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SucChua",
                table: "PhongTro",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.Sql("UPDATE PhongTro SET SucChua = 1 WHERE SucChua < 1;");
            migrationBuilder.Sql("UPDATE PhongTro SET SoNguoiDangO = 1 WHERE DaChoThue = 1 AND SoNguoiDangO = 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SoNguoiDangO",
                table: "PhongTro");

            migrationBuilder.DropColumn(
                name: "SucChua",
                table: "PhongTro");

            migrationBuilder.AddColumn<string>(
                name: "CCCDSau",
                table: "AspNetUsers",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CCCDTruoc",
                table: "AspNetUsers",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SoCCCDQuetDuoc",
                table: "AspNetUsers",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrangThaiXacThuc",
                table: "AspNetUsers",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");
        }
    }
}
