using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lithograph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierQuotations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "purchasing");

            migrationBuilder.CreateTable(
                name: "internal_rates",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_internal_rates", x => x.id);
                    table.CheckConstraint("purchasing_internal_rates_kind_ck", "kind IN ('machine', 'labor')");
                    table.CheckConstraint("purchasing_internal_rates_version_ck", "version > 0");
                });

            migrationBuilder.CreateTable(
                name: "supplier_quotations",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    catalog_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_quotations", x => x.id);
                    table.CheckConstraint("purchasing_supplier_quotations_version_ck", "version > 0");
                    table.ForeignKey(
                        name: "purchasing_supplier_quotations_catalog_item_id_fkey",
                        column: x => x.catalog_item_id,
                        principalSchema: "catalog",
                        principalTable: "catalog_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "purchasing_supplier_quotations_supplier_id_fkey",
                        column: x => x.supplier_id,
                        principalSchema: "partners",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "internal_rate_versions",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    rate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    price_basis = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    amount = table.Column<decimal>(type: "numeric", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    recorded_on = table.Column<DateOnly>(type: "date", nullable: false),
                    valid_from = table.Column<DateOnly>(type: "date", nullable: true),
                    valid_to = table.Column<DateOnly>(type: "date", nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_internal_rate_versions", x => x.id);
                    table.CheckConstraint("purchasing_internal_rate_versions_amount_ck", "amount > 0 AND amount <= 999999999999.999999 AND scale(amount) <= 6");
                    table.CheckConstraint("purchasing_internal_rate_versions_basis_ck", "char_length(price_basis) BETWEEN 1 AND 80");
                    table.CheckConstraint("purchasing_internal_rate_versions_currency_ck", "currency IN ('AMD', 'USD', 'EUR', 'RUB', 'GBP', 'CNY')");
                    table.CheckConstraint("purchasing_internal_rate_versions_name_ck", "char_length(name) BETWEEN 1 AND 200");
                    table.CheckConstraint("purchasing_internal_rate_versions_notes_ck", "notes IS NULL OR char_length(notes) BETWEEN 1 AND 2000");
                    table.CheckConstraint("purchasing_internal_rate_versions_sequence_ck", "sequence > 0");
                    table.CheckConstraint("purchasing_internal_rate_versions_validity_ck", "valid_from IS NULL OR valid_to IS NULL OR valid_to >= valid_from");
                    table.ForeignKey(
                        name: "purchasing_internal_rate_versions_rate_id_fkey",
                        column: x => x.rate_id,
                        principalSchema: "purchasing",
                        principalTable: "internal_rates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_quotation_versions",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    quotation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    specifications = table.Column<string>(type: "text", nullable: true),
                    source_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    price_basis = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    quoted_batch_quantity = table.Column<decimal>(type: "numeric", nullable: true),
                    quantity_from = table.Column<decimal>(type: "numeric", nullable: true),
                    quantity_to = table.Column<decimal>(type: "numeric", nullable: true),
                    amount = table.Column<decimal>(type: "numeric", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    tax_treatment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quoted_on = table.Column<DateOnly>(type: "date", nullable: false),
                    valid_from = table.Column<DateOnly>(type: "date", nullable: true),
                    valid_to = table.Column<DateOnly>(type: "date", nullable: true),
                    inclusions = table.Column<string>(type: "text", nullable: true),
                    exclusions = table.Column<string>(type: "text", nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_quotation_versions", x => x.id);
                    table.CheckConstraint("purchasing_supplier_quotation_versions_amount_ck", "amount > 0 AND amount <= 999999999999.999999 AND scale(amount) <= 6");
                    table.CheckConstraint("purchasing_supplier_quotation_versions_basis_ck", "char_length(price_basis) BETWEEN 1 AND 80");
                    table.CheckConstraint("purchasing_supplier_quotation_versions_batch_ck", "quoted_batch_quantity IS NULL OR (quoted_batch_quantity >= 1 AND quoted_batch_quantity <= 999999999999 AND scale(quoted_batch_quantity) = 0)");
                    table.CheckConstraint("purchasing_supplier_quotation_versions_currency_ck", "currency IN ('AMD', 'USD', 'EUR', 'RUB', 'GBP', 'CNY')");
                    table.CheckConstraint("purchasing_supplier_quotation_versions_range_from_ck", "quantity_from IS NULL OR (quantity_from >= 1 AND quantity_from <= 999999999999 AND scale(quantity_from) = 0)");
                    table.CheckConstraint("purchasing_supplier_quotation_versions_range_order_ck", "quantity_from IS NULL OR quantity_to IS NULL OR quantity_to >= quantity_from");
                    table.CheckConstraint("purchasing_supplier_quotation_versions_range_to_ck", "quantity_to IS NULL OR (quantity_to >= 1 AND quantity_to <= 999999999999 AND scale(quantity_to) = 0)");
                    table.CheckConstraint("purchasing_supplier_quotation_versions_sequence_ck", "sequence > 0");
                    table.CheckConstraint("purchasing_supplier_quotation_versions_source_ck", "source_kind = 'quotation'");
                    table.CheckConstraint("purchasing_supplier_quotation_versions_tax_ck", "tax_treatment IN ('included', 'excluded', 'unknown')");
                    table.CheckConstraint("purchasing_supplier_quotation_versions_text_ck", "(specifications IS NULL OR char_length(specifications) BETWEEN 1 AND 2000) AND (inclusions IS NULL OR char_length(inclusions) BETWEEN 1 AND 2000) AND (exclusions IS NULL OR char_length(exclusions) BETWEEN 1 AND 2000) AND (notes IS NULL OR char_length(notes) BETWEEN 1 AND 2000)");
                    table.CheckConstraint("purchasing_supplier_quotation_versions_validity_ck", "valid_from IS NULL OR valid_to IS NULL OR valid_to >= valid_from");
                    table.ForeignKey(
                        name: "purchasing_supplier_quotation_versions_quotation_id_fkey",
                        column: x => x.quotation_id,
                        principalSchema: "purchasing",
                        principalTable: "supplier_quotations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "purchasing_internal_rate_versions_sequence_uq",
                schema: "purchasing",
                table: "internal_rate_versions",
                columns: new[] { "rate_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "purchasing_supplier_quotation_versions_sequence_uq",
                schema: "purchasing",
                table: "supplier_quotation_versions",
                columns: new[] { "quotation_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplier_quotations_catalog_item_id",
                schema: "purchasing",
                table: "supplier_quotations",
                column: "catalog_item_id");

            migrationBuilder.CreateIndex(
                name: "purchasing_supplier_quotations_supplier_item_ix",
                schema: "purchasing",
                table: "supplier_quotations",
                columns: new[] { "supplier_id", "catalog_item_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "internal_rate_versions",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "supplier_quotation_versions",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "internal_rates",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "supplier_quotations",
                schema: "purchasing");
        }
    }
}
