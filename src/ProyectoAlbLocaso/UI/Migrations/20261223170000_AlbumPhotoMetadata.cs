using FrontUI.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FrontUI.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261223170000_AlbumPhotoMetadata")]
public sealed class AlbumPhotoMetadata : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(
            name: "PhotoMetadataJson",
            table: "Albums",
            type: "nvarchar(max)",
            nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "PhotoMetadataJson", table: "Albums");
}
