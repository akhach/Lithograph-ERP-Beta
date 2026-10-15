using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseActorForeignKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                name: "purchasing_purchases_actor_user_id_fkey",
                schema: "purchasing",
                table: "purchases",
                column: "actor_user_id",
                principalSchema: "access",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "purchasing_purchases_actor_user_id_fkey",
                schema: "purchasing",
                table: "purchases");
        }
    }
}
