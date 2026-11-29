namespace Lithograph.Domain.Modules.Access;

/// <summary>
/// Beta permission catalog from architecture §10.
/// <see cref="PermissionDefinition.Enforced"/> is false when no endpoint uses the code yet.
/// </summary>
public static class PermissionCatalog
{
    public static readonly PermissionDefinition ViewSellingPrice = new(
        "sales.view_selling_price",
        "View selling prices",
        "sales",
        "selling_price",
        false,
        "Shows agreed customer prices. It does not approve a price.");

    public const string ViewEstimatedCostCode = "costs.view_estimated";

    public static readonly PermissionDefinition ViewEstimatedCost = new(
        ViewEstimatedCostCode,
        "View estimated costs",
        "costs",
        "estimated_cost",
        true,
        "See whether a saved calculation has a designated estimated cost. No estimated-cost total is designated, so this does not reveal calculator output values. It does not show actual costs or supplier prices.");

    public const string ViewActualCostCode = "costs.view_actual";

    public static readonly PermissionDefinition ViewActualCost = new(
        ViewActualCostCode,
        "View actual costs",
        "costs",
        "actual_cost",
        true,
        "See purchase supplier totals, recoverable tax, and actual cost. This does not record a purchase, allocate cost, or confirm recoverable tax.");

    public const string ViewSupplierPricesCode = "purchasing.view_supplier_prices";

    public static readonly PermissionDefinition ViewSupplierPrices = new(
        ViewSupplierPricesCode,
        "View supplier prices",
        "purchasing",
        "supplier_price",
        true,
        "See supplier quotations, internal rates, and their history. This does not record a purchase, a payable, or a calculation cost.");

    public const string ManageSupplierPricesCode = "purchasing.manage_supplier_prices";

    public static readonly PermissionDefinition ManageSupplierPrices = new(
        ManageSupplierPricesCode,
        "Manage supplier prices",
        "purchasing",
        null,
        true,
        "Create and revise supplier quotations and internal rates. This does not record a purchase, a payable, or a calculation cost.");

    public const string RecordPurchasesCode = "purchasing.record_purchases";

    public static readonly PermissionDefinition RecordPurchases = new(
        RecordPurchasesCode,
        "Record purchases",
        "purchasing",
        null,
        true,
        "Record a purchase and its supplier payable. This does not confirm recoverable tax, allocate cost, correct a purchase, or record a payment.");

    public const string AllocatePurchaseCostsCode = "purchasing.allocate_purchase_costs";

    public static readonly PermissionDefinition AllocatePurchaseCosts = new(
        AllocatePurchaseCostsCode,
        "Allocate purchase costs",
        "purchasing",
        null,
        true,
        "Allocate a purchase's actual cost to an order, a project, or company overhead. This does not record a purchase, confirm tax, change a payable, or record a payment.");

    public const string ViewCustomerMoneyCode = "finance.view_customer_money";

    public static readonly PermissionDefinition ViewCustomerMoney = new(
        ViewCustomerMoneyCode,
        "View customer money",
        "finance",
        "customer_money",
        true,
        "See who paid, receipt notes, and that a receipt is unapplied. This does not show account names or balances, and it does not record a receipt.");

    public const string ViewAccountsCode = "finance.view_accounts";

    public static readonly PermissionDefinition ViewAccounts = new(
        ViewAccountsCode,
        "View accounts",
        "finance",
        "account_money",
        true,
        "See cash and bank accounts, their opening amounts, their balances, and their movement history. A customer receipt is shown as Customer receipt, without the payer. A supplier payment is shown as Supplier payment, without the supplier or the purchase. A supplier advance is shown as Supplier advance, without the supplier. This does not create an account, record a receipt, record a supplier payment, or record a supplier advance.");

    public const string ManageAccountsCode = "finance.manage_accounts";

    public static readonly PermissionDefinition ManageAccounts = new(
        ManageAccountsCode,
        "Manage accounts",
        "finance",
        null,
        true,
        "Create a cash or bank account and record its opening amount. This does not record a transfer, settle an obligation, or change an opening amount.");

    public const string TransferBetweenAccountsCode = "finance.transfer_between_accounts";

    public static readonly PermissionDefinition TransferBetweenAccounts = new(
        TransferBetweenAccountsCode,
        "Transfer between accounts",
        "finance",
        null,
        true,
        "Record an immediate fee-free transfer between two cash or bank accounts. This does not create an account, record a fee, record a customer receipt, or correct a posted transfer.");

    public const string RecordCustomerReceiptsCode = "finance.record_customer_receipts";

    public static readonly PermissionDefinition RecordCustomerReceipts = new(
        RecordCustomerReceiptsCode,
        "Record customer receipts",
        "finance",
        null,
        true,
        "Record money already received from a customer into a cash or bank account. Recording alone leaves the receipt unapplied. This does not allocate it, settle work, transfer between accounts, or correct a receipt.");

    public const string RecordSupplierPaymentsCode = "finance.record_supplier_payments";

    public static readonly PermissionDefinition RecordSupplierPayments = new(
        RecordSupplierPaymentsCode,
        "Record supplier payments",
        "finance",
        null,
        true,
        "Record money already paid to a supplier from one cash or bank account. This does not grant account visibility or purchase reading, correct a payment, send a bank instruction, record a customer receipt, record a supplier advance, or apply a supplier advance.");

    public const string RecordSupplierAdvancesCode = "finance.record_supplier_advances";

    public static readonly PermissionDefinition RecordSupplierAdvances = new(
        RecordSupplierAdvancesCode,
        "Record supplier advances",
        "finance",
        null,
        true,
        "Record money already paid to one supplier company before a purchase exists. This posts one outgoing movement and does not apply the advance. This does not grant account visibility, purchase reading, applying an advance, recording a supplier payment, recording a supplier refund, correcting the advance, or sending a bank instruction.");

    public const string RecordSupplierRefundsCode = "finance.record_supplier_refunds";

    public static readonly PermissionDefinition RecordSupplierRefunds = new(
        RecordSupplierRefundsCode,
        "Record supplier refunds",
        "finance",
        null,
        true,
        "Record money a supplier has already sent back against one existing supplier advance. This posts one incoming movement. This does not grant account visibility or purchase reading, record a deposit, apply an advance, record a supplier payment, correct the refund, send a bank instruction, or refund a customer.");

    public const string RecordCustomerRefundsCode = "finance.record_customer_refunds";

    public static readonly PermissionDefinition RecordCustomerRefunds = new(
        RecordCustomerRefundsCode,
        "Record customer refunds",
        "finance",
        null,
        true,
        "Record money already paid back to a customer against one existing cancellation decision. This posts one outgoing movement from one cash or bank account. This does not authorize the refund, change the amount due, release a receipt commitment, create customer credit, reopen the work, correct the payout, or send a bank instruction.");

    public const string RecordExpenseAdvancesCode = "finance.record_expense_advances";

    public static readonly PermissionDefinition RecordExpenseAdvances = new(
        RecordExpenseAdvancesCode,
        "Record expense advances",
        "finance",
        null,
        true,
        "Issue company money to an employee as an expense advance, or record unused cash the employee has returned. This posts one movement. This does not apply the advance, reveal an account balance by itself, create a reimbursement, or correct a mistaken entry.");

    public const string ApplyExpenseAdvancesCode = "finance.apply_expense_advances";

    public static readonly PermissionDefinition ApplyExpenseAdvances = new(
        ApplyExpenseAdvancesCode,
        "Apply expense advances",
        "finance",
        null,
        true,
        "Apply an existing expense advance to one purchase payable. This posts no account movement and does not grant account visibility. This does not issue an advance, record returned cash, create a reimbursement, or correct a mistaken entry.");

    public const string ConfirmPersonalContributionsCode = "finance.confirm_personal_contributions";

    public const string RecordReimbursementPayoutsCode = "finance.record_reimbursement_payouts";

    public static readonly PermissionDefinition RecordReimbursementPayouts = new(
        RecordReimbursementPayoutsCode, "Record reimbursement payouts", "finance", null, true,
        "Record an already-made payment against one approved reimbursement. Requires account and employee-money visibility. Does not approve reimbursements.");

    public static readonly PermissionDefinition ConfirmPersonalContributions = new(
        ConfirmPersonalContributionsCode,
        "Confirm personal contributions",
        "finance",
        null,
        true,
        "Confirm that an employee already paid one purchase personally, and approve the reimbursement due for that same amount. This posts no account movement. An active Director membership is required. This does not grant account visibility, issue or apply an expense advance, pay the reimbursement, or correct a mistaken entry.");

    public const string ApplySupplierAdvancesCode = "finance.apply_supplier_advances";

    public static readonly PermissionDefinition ApplySupplierAdvances = new(
        ApplySupplierAdvancesCode,
        "Apply supplier advances",
        "finance",
        null,
        true,
        "Apply an existing supplier advance to a purchase for that same supplier company. This posts no account movement. This does not grant account visibility, recording an advance, recording a supplier payment, releasing an application, or a supplier refund.");

    public const string AllocateCustomerReceiptsCode = "finance.allocate_customer_receipts";

    public static readonly PermissionDefinition AllocateCustomerReceipts = new(
        AllocateCustomerReceiptsCode,
        "Allocate customer receipts",
        "finance",
        null,
        true,
        "Allocate a customer receipt to that customer's receivables, or release that allocation. This does not move account money, reveal an account balance, record a receipt, or settle work.");

    public const string ViewEmployeeMoneyCode = "finance.view_employee_money";

    public static readonly PermissionDefinition ViewEmployeeMoney = new(
        ViewEmployeeMoneyCode,
        "View employee money",
        "finance",
        "employee_money",
        true,
        "See employee money balances. This does not show an account balance.");

    public const string UseCalculatorCode = "calculation.use";

    public static readonly PermissionDefinition UseCalculator = new(
        UseCalculatorCode,
        "Use the calculator",
        "calculation",
        null,
        true,
        "Calculate from a published template. This does not show estimated costs or supplier prices, and it does not approve a customer price.");

    public const string DesignTemplatesCode = "calculation.design_templates";

    public static readonly PermissionDefinition DesignTemplates = new(
        DesignTemplatesCode,
        "Design calculator templates",
        "calculation",
        null,
        true,
        "Edit calculator template drafts and choose an order type's template. This does not publish a template, authorize a released output, calculate an order, or approve a customer price.");

    public const string PublishTemplatesCode = "calculation.publish_templates";

    public static readonly PermissionDefinition PublishTemplates = new(
        PublishTemplatesCode,
        "Publish calculator templates",
        "calculation",
        null,
        true,
        "Publish a calculator template. This does not authorize a released output, calculate an order, or approve a customer price.");

    public static readonly PermissionDefinition AgreePrice = new(
        "sales.agree_price",
        "Agree customer prices",
        "sales",
        null,
        false,
        "Director role only. Other roles cannot hold this permission.");

    public static readonly PermissionDefinition ExportReports = new(
        "reports.export",
        "Export reports",
        "reports",
        null,
        false,
        "Not used by a screen yet.");

    public static readonly PermissionDefinition AdministerUsers = new(
        "access.administer_users",
        "Administer users",
        "access",
        null,
        true,
        "Create accounts, assign roles, activate or deactivate, and reset passwords.");

    public static readonly PermissionDefinition AdministerRoles = new(
        "access.administer_roles",
        "Administer roles",
        "access",
        null,
        true,
        "Create roles and choose which permissions they grant.");

    public static readonly PermissionDefinition ViewEmployees = new(
        "people.view_employees",
        "View employees",
        "people",
        null,
        true,
        "See the employee directory.");

    public static readonly PermissionDefinition CreateEmployees = new(
        "people.create_employees",
        "Create employees",
        "people",
        null,
        true,
        "Add an employee record. This does not create a login account.");

    public static readonly PermissionDefinition EditEmployees = new(
        "people.edit_employees",
        "Edit employees",
        "people",
        null,
        true,
        "Edit the name, initials, and avatar color.");

    public static readonly PermissionDefinition DeactivateEmployees = new(
        "people.deactivate_employees",
        "Deactivate employees",
        "people",
        null,
        true,
        "Change whether an employee is active. This does not change the login account.");

    public static readonly PermissionDefinition LinkLogin = new(
        "people.link_login",
        "Link login accounts",
        "people",
        null,
        true,
        "Choose the optional login account for an employee. This does not grant user administration.");

    public const string ViewCompanySettingsCode = "company.view_settings";

    public static readonly PermissionDefinition ViewCompanySettings = new(
        ViewCompanySettingsCode,
        "View company settings",
        "company",
        null,
        true,
        "See the operating company's name, logo, colors, time zone, and default deadline.");

    public const string EditCompanySettingsCode = "company.edit_settings";

    public static readonly PermissionDefinition EditCompanySettings = new(
        EditCompanySettingsCode,
        "Edit company settings",
        "company",
        null,
        true,
        "Change the operating company's name, logo, colors, time zone, and default deadline.");

    public const string ViewPartnersCode = "partners.view_partners";

    public static readonly PermissionDefinition ViewPartners = new(
        ViewPartnersCode,
        "View business partners",
        "partners",
        null,
        true,
        "See companies and contacts.");

    public const string CreatePartnersCode = "partners.create_partners";

    public static readonly PermissionDefinition CreatePartners = new(
        CreatePartnersCode,
        "Create business partners",
        "partners",
        null,
        true,
        "Add a company or a contact.");

    public const string EditPartnersCode = "partners.edit_partners";

    public static readonly PermissionDefinition EditPartners = new(
        EditPartnersCode,
        "Edit business partners",
        "partners",
        null,
        true,
        "Change a company or contact, except whether it is active.");

    public const string DeactivatePartnersCode = "partners.deactivate_partners";

    public static readonly PermissionDefinition DeactivatePartners = new(
        DeactivatePartnersCode,
        "Deactivate business partners",
        "partners",
        null,
        true,
        "Change whether a company or contact is active. Linked contacts stay linked.");

    public const string ViewWorkCode = "work.view_work";

    public static readonly PermissionDefinition ViewWork = new(
        ViewWorkCode,
        "View work",
        "work",
        null,
        true,
        "See projects, orders, order types, and their activity.");

    public const string CreateWorkCode = "work.create_work";

    public static readonly PermissionDefinition CreateWork = new(
        CreateWorkCode,
        "Create work",
        "work",
        null,
        true,
        "Create a project or an order.");

    public const string EditWorkCode = "work.edit_work";

    public static readonly PermissionDefinition EditWork = new(
        EditWorkCode,
        "Edit work",
        "work",
        null,
        true,
        "Change a project or an order while it is open. This does not finish, reopen, or cancel it.");

    public const string FinishWorkCode = "work.finish_work";

    public static readonly PermissionDefinition FinishWork = new(
        FinishWorkCode,
        "Finish work",
        "work",
        null,
        true,
        "Mark a project or an order finished. This does not record payment.");

    public const string ReopenWorkCode = "work.reopen_work";

    public static readonly PermissionDefinition ReopenWork = new(
        ReopenWorkCode,
        "Reopen work",
        "work",
        null,
        true,
        "Reopen finished work. The stored target state is In production.");

    public const string CancelWorkCode = "work.cancel_work";

    public static readonly PermissionDefinition CancelWork = new(
        CancelWorkCode,
        "Cancel work",
        "work",
        null,
        true,
        "Cancel a project or an order and keep the reason. This does not record a refund.");

    public const string ManageOrderTypesCode = "work.manage_order_types";

    public static readonly PermissionDefinition ManageOrderTypes = new(
        ManageOrderTypesCode,
        "Manage order types",
        "work",
        null,
        true,
        "Add an order type and change its name or active state. Calculator binding is not included.");

    public const string ViewParametersCode = "catalog.view_parameters";

    public static readonly PermissionDefinition ViewParameters = new(
        ViewParametersCode,
        "View parameters",
        "catalog",
        null,
        true,
        "See material and service categories, their field definitions, and stored field values.");

    public const string ManageParametersCode = "catalog.manage_parameters";

    public static readonly PermissionDefinition ManageParameters = new(
        ManageParametersCode,
        "Manage parameters",
        "catalog",
        null,
        true,
        "Add, rename, reorder, and retire parameter categories and field definitions.");

    public const string UploadFilesCode = "files.upload";

    public static readonly PermissionDefinition UploadFiles = new(
        UploadFilesCode,
        "Upload images",
        "files",
        null,
        true,
        "Upload JPEG, PNG, and WebP images. An unattached image can be downloaded only by the user who uploaded it.");

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        ViewSellingPrice,
        ViewEstimatedCost,
        ViewActualCost,
        ViewSupplierPrices,
        ManageSupplierPrices,
        RecordPurchases,
        AllocatePurchaseCosts,
        ViewCustomerMoney,
        ViewAccounts,
        ManageAccounts,
        TransferBetweenAccounts,
        RecordCustomerReceipts,
        RecordSupplierPayments,
        RecordSupplierAdvances,
        RecordSupplierRefunds,
        RecordCustomerRefunds,
        RecordExpenseAdvances,
        ApplyExpenseAdvances,
        ConfirmPersonalContributions,
        RecordReimbursementPayouts,
        ApplySupplierAdvances,
        AllocateCustomerReceipts,
        ViewEmployeeMoney,
        UseCalculator,
        DesignTemplates,
        PublishTemplates,
        AgreePrice,
        ExportReports,
        AdministerUsers,
        AdministerRoles,
        ViewEmployees,
        CreateEmployees,
        EditEmployees,
        DeactivateEmployees,
        LinkLogin,
        ViewCompanySettings,
        EditCompanySettings,
        ViewPartners,
        CreatePartners,
        EditPartners,
        DeactivatePartners,
        ViewWork,
        CreateWork,
        EditWork,
        FinishWork,
        ReopenWork,
        CancelWork,
        ManageOrderTypes,
        ViewParameters,
        ManageParameters,
        UploadFiles,
    ];

    public static string? ViewPermissionFor(string sensitivityClass) =>
        All.FirstOrDefault(definition => definition.SensitivityClass == sensitivityClass)?.Code;
}

public sealed record PermissionDefinition(
    string Code,
    string Name,
    string Module,
    string? SensitivityClass,
    bool Enforced,
    string Description);
