using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobRadar.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ListingIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RequisitionKey",
                table: "Listings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Listings_OriginalUrl",
                table: "Listings",
                column: "OriginalUrl");

            migrationBuilder.CreateIndex(
                name: "IX_Listings_RequisitionKey",
                table: "Listings",
                column: "RequisitionKey");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Listings_OriginalUrl",
                table: "Listings");

            migrationBuilder.DropIndex(
                name: "IX_Listings_RequisitionKey",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "RequisitionKey",
                table: "Listings");
        }
    }
}
