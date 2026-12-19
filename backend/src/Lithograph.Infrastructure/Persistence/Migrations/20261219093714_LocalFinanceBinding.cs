using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LocalFinanceBinding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "initial_local_director_id",
                schema: "access",
                table: "installation_state",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "local_finance_employee_id",
                schema: "access",
                table: "installation_state",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "initial_local_director_id",
                schema: "access",
                table: "installation_state");

            migrationBuilder.DropColumn(
                name: "local_finance_employee_id",
                schema: "access",
                table: "installation_state");
        }
    }
}
