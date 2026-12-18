using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Catalog;
using Lithograph.Domain.Modules.Company;
using Lithograph.Domain.Modules.Files;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Partners;
using Lithograph.Domain.Modules.People;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Domain.Modules.Calculation;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Domain.Modules.Reporting;
using Lithograph.Domain.Modules.Work;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Persistence;

/// <summary>
/// Cross-module foreign keys are configured here, without navigation properties.
/// People and Files may point at an Access user. Access does not point back.
/// The company profile may point at its logo file. A stored file's owner is not a foreign key:
/// one column can point at a future row in another module (architecture §3.2).
/// </summary>
public static class CrossModuleForeignKeys
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AllocatedCostShare>().HasOne<UserAccount>().WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<BalanceCheck>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(check => check.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Employee>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(employee => employee.UserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("employees_user_id_fkey");

        modelBuilder.Entity<StoredFile>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(file => file.UploadedByUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("stored_files_uploaded_by_user_id_fkey");

        modelBuilder.Entity<CompanyProfile>()
            .HasOne<StoredFile>()
            .WithMany()
            .HasForeignKey(profile => profile.LogoFileId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("company_profile_logo_file_id_fkey");

        modelBuilder.Entity<ImageAttachment>()
            .HasOne<StoredFile>()
            .WithMany()
            .HasForeignKey(image => image.FileId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("image_attachments_file_id_fkey");

        modelBuilder.Entity<IdempotencyRecord>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(record => record.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("idempotency_records_actor_user_id_fkey");

        // The customer is one of two foreign keys. A single id cannot reference both companies and contacts.
        modelBuilder.Entity<Project>()
            .HasOne<PartnerCompany>()
            .WithMany()
            .HasForeignKey(project => project.CustomerCompanyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("projects_customer_company_id_fkey");
        modelBuilder.Entity<Project>()
            .HasOne<Contact>()
            .WithMany()
            .HasForeignKey(project => project.CustomerContactId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("projects_customer_contact_id_fkey");
        modelBuilder.Entity<Project>()
            .HasOne<Contact>()
            .WithMany()
            .HasForeignKey(project => project.RepresentativeContactId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("projects_representative_contact_id_fkey");
        modelBuilder.Entity<Project>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(project => project.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("projects_created_by_user_id_fkey");

        modelBuilder.Entity<WorkOrder>()
            .HasOne<PartnerCompany>()
            .WithMany()
            .HasForeignKey(order => order.CustomerCompanyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("orders_customer_company_id_fkey");
        modelBuilder.Entity<WorkOrder>()
            .HasOne<Contact>()
            .WithMany()
            .HasForeignKey(order => order.CustomerContactId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("orders_customer_contact_id_fkey");
        modelBuilder.Entity<WorkOrder>()
            .HasOne<Contact>()
            .WithMany()
            .HasForeignKey(order => order.RepresentativeContactId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("orders_representative_contact_id_fkey");
        modelBuilder.Entity<WorkOrder>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(order => order.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("orders_created_by_user_id_fkey");

        modelBuilder.Entity<TeamAssignment>()
            .HasOne<Employee>()
            .WithMany()
            .HasForeignKey(assignment => assignment.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("team_assignments_employee_id_fkey");

        modelBuilder.Entity<ChecklistAssignment>()
            .HasOne<Employee>()
            .WithMany()
            .HasForeignKey(assignment => assignment.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("checklist_assignments_employee_id_fkey");

        modelBuilder.Entity<ActivityEntry>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(entry => entry.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("activity_actor_user_id_fkey");

        modelBuilder.Entity<AgreedPriceVersion>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(version => version.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("work_agreed_price_versions_actor_user_id_fkey");

        // The obligation owner is an order in S1 and a project from S2, so it is not a foreign key (§3.2).
        modelBuilder.Entity<ObligationAdjustment>()
            .HasOne<AgreedPriceVersion>()
            .WithMany()
            .HasForeignKey(adjustment => adjustment.PriceVersionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_obligation_adjustments_price_version_id_fkey");
        modelBuilder.Entity<MoneyAccount>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(account => account.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_accounts_actor_user_id_fkey");
        modelBuilder.Entity<AccountTransfer>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(transfer => transfer.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_transfers_actor_user_id_fkey");
        modelBuilder.Entity<AccountMovement>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(movement => movement.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_movements_actor_user_id_fkey");
        modelBuilder.Entity<TransferCorrection>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(correction => correction.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_transfer_corrections_actor_user_id_fkey");
        modelBuilder.Entity<CustomerReceipt>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(receipt => receipt.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_receipts_actor_user_id_fkey");
        modelBuilder.Entity<CustomerReceipt>()
            .HasOne<PartnerCompany>()
            .WithMany()
            .HasForeignKey(receipt => receipt.CustomerCompanyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_receipts_customer_company_id_fkey");
        modelBuilder.Entity<CustomerReceipt>()
            .HasOne<Contact>()
            .WithMany()
            .HasForeignKey(receipt => receipt.CustomerContactId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_receipts_customer_contact_id_fkey");
        modelBuilder.Entity<ReceiptCorrection>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(correction => correction.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_receipt_corrections_actor_user_id_fkey");
        modelBuilder.Entity<ReceiptCorrection>()
            .HasOne<PartnerCompany>()
            .WithMany()
            .HasForeignKey(correction => correction.ReplacementCustomerCompanyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_receipt_corrections_replacement_customer_company_id_fkey");
        modelBuilder.Entity<ReceiptCorrection>()
            .HasOne<Contact>()
            .WithMany()
            .HasForeignKey(correction => correction.ReplacementCustomerContactId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_receipt_corrections_replacement_customer_contact_id_fkey");
        modelBuilder.Entity<MoneyAccount>()
            .HasOne<Employee>()
            .WithMany()
            .HasForeignKey(account => account.ResponsibleEmployeeId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_accounts_responsible_employee_id_fkey");
        modelBuilder.Entity<Obligation>()
            .HasOne<PartnerCompany>()
            .WithMany()
            .HasForeignKey(obligation => obligation.CustomerCompanyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_obligations_customer_company_id_fkey");
        modelBuilder.Entity<Obligation>()
            .HasOne<Contact>()
            .WithMany()
            .HasForeignKey(obligation => obligation.CustomerContactId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_obligations_customer_contact_id_fkey");
        modelBuilder.Entity<ReceiptAllocation>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(row => row.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_receipt_allocations_actor_user_id_fkey");
        modelBuilder.Entity<ObligationAdjustment>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(adjustment => adjustment.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_obligation_adjustments_actor_user_id_fkey");
        modelBuilder.Entity<SupplierPayment>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(payment => payment.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_payments_actor_user_id_fkey");
        modelBuilder.Entity<OpeningRevision>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(x => x.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<OpeningFact>()
            .HasOne<PartnerCompany>()
            .WithMany()
            .HasForeignKey(x => x.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SupplierPaymentApplication>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(application => application.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_supplier_payment_applications_actor_user_id_fkey");

        modelBuilder.Entity<CalculatorTemplateVersion>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(version => version.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_versions_created_by_user_id_fkey");
        modelBuilder.Entity<CalculatorTemplateVersion>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(version => version.PublishedByUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_versions_published_by_user_id_fkey");
        modelBuilder.Entity<ReleaseAuthorization>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(release => release.AuthorizedByUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_releases_authorized_by_user_id_fkey");
        modelBuilder.Entity<TemplateElement>()
            .HasOne<FieldDefinition>()
            .WithMany()
            .HasForeignKey(element => element.CatalogFieldId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_elements_catalog_field_id_fkey");
        modelBuilder.Entity<TemplateElement>()
            .HasOne<FieldDefinitionVersion>()
            .WithMany()
            .HasForeignKey(element => element.CatalogVersionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_elements_catalog_version_id_fkey");
        modelBuilder.Entity<OrderType>()
            .HasOne<CalculatorTemplate>()
            .WithMany()
            .HasForeignKey(orderType => orderType.CalculatorTemplateId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("work_order_types_calculator_template_id_fkey");

        modelBuilder.Entity<AgreedPriceVersion>()
            .HasOne<CalculationResult>()
            .WithMany()
            .HasForeignKey(version => version.CalculationResultId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("work_agreed_price_versions_calculation_result_id_fkey");
        modelBuilder.Entity<CalculationResult>()
            .HasOne<WorkOrder>()
            .WithMany()
            .HasForeignKey(result => result.OrderId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_results_order_id_fkey");
        modelBuilder.Entity<CalculationResult>()
            .HasOne<OrderType>()
            .WithMany()
            .HasForeignKey(result => result.OrderTypeId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_results_order_type_id_fkey");
        modelBuilder.Entity<CalculationResult>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(result => result.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_results_actor_user_id_fkey");
        modelBuilder.Entity<CalculationResultInput>()
            .HasOne<CatalogItem>()
            .WithMany()
            .HasForeignKey(input => input.CatalogItemId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_result_inputs_catalog_item_id_fkey");
        modelBuilder.Entity<CalculationResultInput>()
            .HasOne<FieldDefinitionVersion>()
            .WithMany()
            .HasForeignKey(input => input.CatalogFieldVersionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_result_inputs_catalog_field_version_id_fkey");
        modelBuilder.Entity<CalculationResultRate>()
            .HasOne<SupplierQuotationVersion>()
            .WithMany()
            .HasForeignKey(rate => rate.QuotationVersionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_result_rates_quotation_version_id_fkey");
        modelBuilder.Entity<CalculationResultRate>()
            .HasOne<InternalRateVersion>()
            .WithMany()
            .HasForeignKey(rate => rate.InternalRateVersionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_result_rates_internal_rate_version_id_fkey");
        modelBuilder.Entity<CalculationResultRate>()
            .HasOne<PurchaseSupplierPriceVersion>()
            .WithMany()
            .HasForeignKey(rate => rate.PurchasePriceVersionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_result_rates_purchase_price_version_id_fkey");
        modelBuilder.Entity<CalculationResultRate>()
            .HasOne<PartnerCompany>()
            .WithMany()
            .HasForeignKey(rate => rate.SupplierId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_result_rates_supplier_id_fkey");
        modelBuilder.Entity<CalculationResultRate>()
            .HasOne<CatalogItem>()
            .WithMany()
            .HasForeignKey(rate => rate.ItemId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_result_rates_item_id_fkey");
        modelBuilder.Entity<CalculationResultRate>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(rate => rate.AuthorizedByUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("calculation_result_rates_authorized_by_user_id_fkey");

        modelBuilder.Entity<Purchase>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(purchase => purchase.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_purchases_actor_user_id_fkey");
        modelBuilder.Entity<PurchaseCorrection>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(correction => correction.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_purchase_corrections_actor_user_id_fkey");
        modelBuilder.Entity<PurchaseSupplierPriceVersion>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(version => version.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_purchase_supplier_price_versions_actor_user_id_fkey");
        modelBuilder.Entity<ObligationAdjustment>()
            .HasOne<PurchaseCorrection>()
            .WithMany()
            .HasForeignKey(adjustment => adjustment.CorrectionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("finance_obligation_adjustments_correction_id_fkey");
        modelBuilder.Entity<CostAllocationRevision>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(revision => revision.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_cost_allocation_revisions_actor_user_id_fkey");
        modelBuilder.Entity<CostAllocation>()
            .HasOne<WorkOrder>()
            .WithMany()
            .HasForeignKey(allocation => allocation.OrderId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_cost_allocations_order_id_fkey");
        modelBuilder.Entity<CostAllocation>()
            .HasOne<Project>()
            .WithMany()
            .HasForeignKey(allocation => allocation.ProjectId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("purchasing_cost_allocations_project_id_fkey");
    }
}
