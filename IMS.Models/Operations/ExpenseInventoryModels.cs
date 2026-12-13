using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.Models.Operations
{
    public class OpsUserContext
    {
        public Guid UserId { get; set; }
        public string? UserName { get; set; }
        public bool IsAdmin { get; set; }
        public bool IsApprover { get; set; }
        public bool CanExpenseCreate { get; set; }
        public bool CanExpenseApprove { get; set; }
        public bool CanExpensePay { get; set; }
        public bool CanPettyCash { get; set; }
        public bool CanBudget { get; set; }
        public bool CanInventoryMaster { get; set; }
        public bool CanRequisition { get; set; }
        public bool CanPurchase { get; set; }
        public bool CanIssue { get; set; }
        public bool CanAdjust { get; set; }
        public bool CanAsset { get; set; }
        public bool CanSale { get; set; }
        public bool CanReports { get; set; }
        public bool IsTeacherOnly { get; set; }
        public bool IsStudentOrGuardian { get; set; }
    }

    public class OpsActionResult
    {
        public bool Success { get; set; }
        public bool RequiresOverride { get; set; }
        public bool IsWarning { get; set; }
        public int StatusCode { get; set; } = 200;
        public string Message { get; set; } = string.Empty;
        public Guid? Id { get; set; }
        public string? Code { get; set; }
        public object? Data { get; set; }

        public static OpsActionResult Ok(string msg, Guid? id = null, string? code = null, object? data = null)
            => new() { Success = true, StatusCode = 200, Message = msg, Id = id, Code = code, Data = data };

        public static OpsActionResult Warn(string msg, int code = 422, bool requiresOverride = false)
            => new() { Success = false, IsWarning = true, StatusCode = code, Message = msg, RequiresOverride = requiresOverride };

        public static OpsActionResult Fail(string msg, int code = 400)
            => new() { Success = false, StatusCode = code, Message = msg };
    }

    // ─── Masters ────────────────────────────────────────────────────────────
    public class ExpenseCategoryExtended
    {
        public Guid EC_Id { get; set; }
        public string EC_Name { get; set; } = string.Empty;
        public string EC_Code { get; set; } = string.Empty;
        public string? EC_Description { get; set; }
        public Guid? EC_ParentCategoryId { get; set; }
        public string? ParentCategoryName { get; set; }
        public string? EC_AccountHeadCode { get; set; }
        public string? EC_LedgerName { get; set; }
        public bool EC_IsActive { get; set; } = true;
    }

    public class VendorExtended
    {
        public Guid V_Id { get; set; }
        public string V_Name { get; set; } = string.Empty;
        public string V_Code { get; set; } = string.Empty;
        public string? V_Email { get; set; }
        public string? V_Phone { get; set; }
        public string? V_Address { get; set; }
        public string? V_TaxNumber { get; set; }
        public string? V_PAN { get; set; }
        public string? V_BankName { get; set; }
        public string? V_BankAccountNo { get; set; }
        public string? V_IFSCCode { get; set; }
        public string? V_PaymentTerms { get; set; }
        public string? V_ContactPerson { get; set; }
        public bool V_IsActive { get; set; } = true;
        public decimal TotalPurchased { get; set; }
        public decimal TotalPaid { get; set; }
        public decimal Outstanding => TotalPurchased - TotalPaid;
    }

    public class InventoryStore
    {
        public Guid IS_Id { get; set; }
        public Guid? IS_BranchId { get; set; }
        public string IS_Name { get; set; } = string.Empty;
        public string IS_Code { get; set; } = string.Empty;
        public string IS_StoreType { get; set; } = "MAIN";
        public Guid? IS_InChargeStaffId { get; set; }
        public string? IS_InChargeName { get; set; }
        public string? IS_LocationDesc { get; set; }
        public bool IS_IsActive { get; set; } = true;
    }

    public class InventoryItem
    {
        public Guid II_Id { get; set; }
        public string II_Sku { get; set; } = string.Empty;
        public string? II_Barcode { get; set; }
        public string II_Name { get; set; } = string.Empty;
        public Guid II_CategoryId { get; set; }
        public string? CategoryName { get; set; }
        public Guid II_UnitId { get; set; }
        public string? UnitName { get; set; }
        public Guid? II_BrandId { get; set; }
        public string? BrandName { get; set; }
        public string II_ItemType { get; set; } = "CONSUMABLE"; // CONSUMABLE | ASSET | SALEABLE
        public decimal II_OpeningStock { get; set; }
        public decimal II_ReorderLevel { get; set; } = 5;
        public decimal? II_MaxLevel { get; set; }
        public Guid? II_DefaultVendorId { get; set; }
        public string? VendorName { get; set; }
        public Guid? II_DefaultStoreId { get; set; }
        public string? StoreName { get; set; }
        public decimal II_PurchasePrice { get; set; }
        public decimal II_SellingPrice { get; set; }
        public decimal II_TaxRate { get; set; }
        public string II_PickStrategy { get; set; } = "FIFO";
        public decimal II_DepreciationPercent { get; set; }
        public string? II_LocationRack { get; set; }
        public string? II_PhotoUrl { get; set; }
        public bool II_IsActive { get; set; } = true;
        public decimal CurrentStock { get; set; }
        public decimal StockValuation { get; set; }
    }

    // ─── Expense Operations ─────────────────────────────────────────────────
    public class ExpenseEntryRequest
    {
        public Guid? EXP_Id { get; set; }
        public Guid? EXP_BranchId { get; set; }
        public Guid EXP_ExpenseCategoryId { get; set; }
        public Guid? EXP_SubCategoryId { get; set; }
        public Guid? EXP_DepartmentId { get; set; }
        public Guid? EXP_AcademicYearId { get; set; }
        public Guid? EXP_VendorId { get; set; }
        public DateTime EXP_ExpenseDate { get; set; } = DateTime.UtcNow.Date;
        public decimal EXP_Amount { get; set; }
        public decimal EXP_TaxAmount { get; set; }
        public string EXP_PaymentModeCode { get; set; } = "Cash";
        public Guid? EXP_PaymentMethodId { get; set; }
        public string? EXP_PaymentReference { get; set; }
        public string? EXP_PayeeName { get; set; }
        public string? EXP_BillNumber { get; set; }
        public string? EXP_Description { get; set; }
        public bool SubmitImmediately { get; set; } = true;
        public bool ConfirmDuplicateBill { get; set; }
        public bool ConfirmBudgetOverride { get; set; }
        public string? BudgetOverrideReason { get; set; }
    }

    public class ExpenseRecordDto
    {
        public Guid EXP_Id { get; set; }
        public string EXP_ExpenseNumber { get; set; } = string.Empty;
        public DateTime EXP_ExpenseDate { get; set; }
        public string CategoryName { get; set; } = string.Empty;
        public string? SubCategoryName { get; set; }
        public string? DepartmentName { get; set; }
        public string? VendorName { get; set; }
        public string? PayeeName { get; set; }
        public string? BillNumber { get; set; }
        public decimal EXP_Amount { get; set; }
        public decimal EXP_TaxAmount { get; set; }
        public decimal EXP_TotalAmount { get; set; }
        public string EXP_Status { get; set; } = "Submitted";
        public string? EXP_PaymentModeCode { get; set; }
        public string? EXP_PaymentReference { get; set; }
        public string? EXP_Description { get; set; }
        public string? EXP_RejectionReason { get; set; }
        public Guid EXP_CreatedBy { get; set; }
        public bool EXP_IsReversal { get; set; }
        public bool EXP_BudgetOverrideUsed { get; set; }
        public string? EXP_SourceType { get; set; }
        public DateTime EXP_CreatedAt { get; set; }
        public int AttachmentCount { get; set; }
    }

    public class ExpenseAttachmentDto
    {
        public Guid EXPA_Id { get; set; }
        public Guid EXPA_ExpenseId { get; set; }
        public string EXPA_FileName { get; set; } = string.Empty;
        public string EXPA_StoragePath { get; set; } = string.Empty;
        public string EXPA_MimeType { get; set; } = string.Empty;
        public long EXPA_FileSize { get; set; }
        public DateTime EXPA_UploadedAt { get; set; }
    }

    public class BudgetHeadDto
    {
        public Guid BH_Id { get; set; }
        public Guid BH_AcademicYearId { get; set; }
        public string? SessionName { get; set; }
        public Guid? BH_DepartmentId { get; set; }
        public string? DepartmentName { get; set; }
        public Guid? BH_ExpenseCategoryId { get; set; }
        public string? CategoryName { get; set; }
        public string BH_Name { get; set; } = string.Empty;
        public string BH_PeriodType { get; set; } = "Annual";
        public int? BH_MonthNumber { get; set; }
        public decimal BH_AllocatedAmount { get; set; }
        public decimal SpentAmount { get; set; }
        public decimal UsedPercent => BH_AllocatedAmount > 0 ? Math.Round((SpentAmount / BH_AllocatedAmount) * 100m, 2) : 0m;
        public decimal BH_WarnPercent { get; set; } = 80m;
        public bool BH_BlockAtHundred { get; set; } = true;
        public bool BH_AllowOverride { get; set; } = true;
        public bool BH_IsActive { get; set; } = true;
    }

    public class PettyCashAccountDto
    {
        public Guid PCA_Id { get; set; }
        public string PCA_AccountName { get; set; } = string.Empty;
        public string PCA_CustodianName { get; set; } = string.Empty;
        public decimal PCA_FloatLimit { get; set; }
        public decimal PCA_CurrentBalance { get; set; }
        public DateTime? PCA_LastReconciledAt { get; set; }
    }

    public class PettyCashTransactionDto
    {
        public Guid PCT_Id { get; set; }
        public Guid PCT_AccountId { get; set; }
        public string PCT_TxnType { get; set; } = string.Empty;
        public decimal PCT_Amount { get; set; }
        public decimal PCT_BalanceAfter { get; set; }
        public string PCT_Description { get; set; } = string.Empty;
        public string? PCT_Reference { get; set; }
        public DateTime PCT_TxnDate { get; set; }
    }

    public class RecurringExpenseDto
    {
        public Guid RE_Id { get; set; }
        public string RE_Title { get; set; } = string.Empty;
        public Guid RE_ExpenseCategoryId { get; set; }
        public string? CategoryName { get; set; }
        public Guid? RE_VendorId { get; set; }
        public string? VendorName { get; set; }
        public decimal RE_Amount { get; set; }
        public string RE_Frequency { get; set; } = "Monthly";
        public DateTime RE_NextDueDate { get; set; }
        public bool RE_AutoCreateDraft { get; set; } = true;
        public bool RE_IsActive { get; set; } = true;
    }

    public class StaffReimbursementDto
    {
        public Guid SR_Id { get; set; }
        public string SR_ClaimNumber { get; set; } = string.Empty;
        public string SR_RequesterName { get; set; } = string.Empty;
        public string SR_ClaimType { get; set; } = "REIMBURSEMENT";
        public Guid SR_ExpenseCategoryId { get; set; }
        public string? CategoryName { get; set; }
        public Guid? SR_AcademicYearId { get; set; }
        public decimal SR_Amount { get; set; }
        public string? SR_BillReference { get; set; }
        public string SR_Description { get; set; } = string.Empty;
        public string SR_Status { get; set; } = "Pending";
        public string? SR_RejectionReason { get; set; }
        public Guid? SR_SettledExpenseId { get; set; }
        public string? SR_SettlementRef { get; set; }
        public DateTime SR_CreatedAt { get; set; }
    }

    // ─── Inventory Transactions & Assets ────────────────────────────────────
    public class RequisitionCreateRequest
    {
        public Guid StoreId { get; set; }
        public Guid? DepartmentId { get; set; }
        public string Reason { get; set; } = string.Empty;
        public List<RequisitionLineInput> Lines { get; set; } = new();
    }

    public class RequisitionLineInput
    {
        public Guid ItemId { get; set; }
        public decimal Quantity { get; set; }
    }

    public class RequisitionDto
    {
        public Guid IR_Id { get; set; }
        public string IR_ReqNumber { get; set; } = string.Empty;
        public Guid IR_StoreId { get; set; }
        public string StoreName { get; set; } = string.Empty;
        public string? DepartmentName { get; set; }
        public Guid IR_RequestedBy { get; set; }
        public string IR_RequestedByName { get; set; } = string.Empty;
        public DateTime IR_ReqDate { get; set; }
        public string? IR_Reason { get; set; }
        public string IR_Status { get; set; } = "Pending";
        public string? IR_RejectionReason { get; set; }
        public List<RequisitionLineDto> Lines { get; set; } = new();
    }

    public class RequisitionLineDto
    {
        public Guid IRI_Id { get; set; }
        public Guid IRI_ItemId { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public string ItemSku { get; set; } = string.Empty;
        public decimal IRI_RequestedQty { get; set; }
        public decimal IRI_ApprovedQty { get; set; }
        public decimal IRI_IssuedQty { get; set; }
    }

    public class PurchaseOrderCreateRequest
    {
        public Guid VendorId { get; set; }
        public Guid StoreId { get; set; }
        public Guid? AcademicYearId { get; set; }
        public DateTime? ExpectedDate { get; set; }
        public string? Notes { get; set; }
        public List<PoLineInput> Lines { get; set; } = new();
    }

    public class PoLineInput
    {
        public Guid ItemId { get; set; }
        public decimal OrderedQty { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal TaxRate { get; set; }
    }

    public class PurchaseOrderDto
    {
        public Guid PO_Id { get; set; }
        public string PO_PoNumber { get; set; } = string.Empty;
        public Guid PO_VendorId { get; set; }
        public string VendorName { get; set; } = string.Empty;
        public Guid PO_StoreId { get; set; }
        public string StoreName { get; set; } = string.Empty;
        public DateTime PO_OrderDate { get; set; }
        public decimal PO_Subtotal { get; set; }
        public decimal PO_TaxAmount { get; set; }
        public decimal PO_TotalAmount { get; set; }
        public string PO_Status { get; set; } = "Issued";
        public List<PoLineDto> Lines { get; set; } = new();
    }

    public class PoLineDto
    {
        public Guid POI_Id { get; set; }
        public Guid POI_ItemId { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public string ItemSku { get; set; } = string.Empty;
        public decimal POI_OrderedQty { get; set; }
        public decimal POI_ReceivedQty { get; set; }
        public decimal POI_UnitPrice { get; set; }
        public decimal POI_TaxRate { get; set; }
        public decimal POI_LineTotal { get; set; }
    }

    public class GrnCreateRequest
    {
        public Guid? PurchaseOrderId { get; set; }
        public Guid VendorId { get; set; }
        public Guid StoreId { get; set; }
        public Guid? AcademicYearId { get; set; }
        public string? BillNumber { get; set; }
        public string? BillAttachmentUrl { get; set; }
        public bool CreateLinkedExpense { get; set; } = true;
        public Guid? ExpenseCategoryId { get; set; }
        public string? Notes { get; set; }
        public List<GrnLineInput> Lines { get; set; } = new();
    }

    public class GrnLineInput
    {
        public Guid? PoItemId { get; set; }
        public Guid ItemId { get; set; }
        public decimal OrderedQty { get; set; }
        public decimal ReceivedQty { get; set; }
        public string? BatchNo { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public decimal UnitRate { get; set; }
        public decimal TaxRate { get; set; }
    }

    public class GrnRecordDto
    {
        public Guid GRN_Id { get; set; }
        public string GRN_GrnNumber { get; set; } = string.Empty;
        public string? PoNumber { get; set; }
        public Guid GRN_VendorId { get; set; }
        public string VendorName { get; set; } = string.Empty;
        public string StoreName { get; set; } = string.Empty;
        public DateTime GRN_ReceivedDate { get; set; }
        public string? GRN_BillNumber { get; set; }
        public decimal GRN_Subtotal { get; set; }
        public decimal GRN_TaxAmount { get; set; }
        public decimal GRN_TotalAmount { get; set; }
        public decimal GRN_PaidAmount { get; set; }
        public decimal BalanceDue => GRN_TotalAmount - GRN_PaidAmount;
        public Guid? GRN_LinkedExpenseId { get; set; }
    }

    public class StockIssueRequest
    {
        public Guid StoreId { get; set; }
        public Guid? RequisitionId { get; set; }
        public Guid? DepartmentId { get; set; }
        public string IssuedToType { get; set; } = "Department";
        public string IssuedToName { get; set; } = string.Empty;
        public DateTime IssueDate { get; set; } = DateTime.UtcNow.Date;
        public string? Remarks { get; set; }
        public List<RequisitionLineInput> Lines { get; set; } = new();
    }

    public class StockTransferRequest
    {
        public Guid FromStoreId { get; set; }
        public Guid ToStoreId { get; set; }
        public string? Remarks { get; set; }
        public List<RequisitionLineInput> Lines { get; set; } = new();
    }

    public class StockReturnRequest
    {
        public string ReturnType { get; set; } = "FROM_USER"; // TO_VENDOR | FROM_USER
        public Guid StoreId { get; set; }
        public Guid? VendorId { get; set; }
        public Guid ItemId { get; set; }
        public decimal Quantity { get; set; }
        public decimal UnitCost { get; set; }
        public string? PartyName { get; set; }
        public string Reason { get; set; } = string.Empty;
    }

    public class StockAuditRequest
    {
        public Guid StoreId { get; set; }
        public string Reason { get; set; } = string.Empty;
        public List<StockAuditLineInput> Lines { get; set; } = new();
    }

    public class StockAuditLineInput
    {
        public Guid ItemId { get; set; }
        public decimal PhysicalQty { get; set; }
        public string? Remarks { get; set; }
    }

    public class StockAuditDto
    {
        public Guid SA_Id { get; set; }
        public string SA_AuditNumber { get; set; } = string.Empty;
        public string StoreName { get; set; } = string.Empty;
        public DateTime SA_AuditDate { get; set; }
        public string SA_Status { get; set; } = "Submitted";
        public string? SA_Reason { get; set; }
        public Guid? SA_CreatedBy { get; set; }
        public int LineCount { get; set; }
        public decimal NetVariance { get; set; }
    }

    public class DamageWriteOffRequest
    {
        public Guid StoreId { get; set; }
        public Guid ItemId { get; set; }
        public string WriteOffType { get; set; } = "DAMAGE"; // DAMAGE | LOSS | EXPIRY
        public decimal Quantity { get; set; }
        public string Reason { get; set; } = string.Empty;
    }

    public class StockLedgerRowDto
    {
        public Guid ISL_Id { get; set; }
        public string StoreName { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string ItemSku { get; set; } = string.Empty;
        public string ISL_TxnType { get; set; } = string.Empty;
        public decimal ISL_QtyDelta { get; set; }
        public decimal ISL_UnitCost { get; set; }
        public decimal ISL_TotalValue { get; set; }
        public decimal ISL_BalanceAfter { get; set; }
        public string? ISL_ReferenceNumber { get; set; }
        public string? ISL_Remarks { get; set; }
        public DateTime ISL_CreatedAt { get; set; }
    }

    public class FixedAssetDto
    {
        public Guid FA_Id { get; set; }
        public string FA_AssetTag { get; set; } = string.Empty;
        public Guid FA_ItemId { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public Guid FA_StoreId { get; set; }
        public string StoreName { get; set; } = string.Empty;
        public string? FA_SerialNumber { get; set; }
        public DateTime FA_PurchaseDate { get; set; }
        public decimal FA_PurchaseCost { get; set; }
        public decimal FA_ResidualValue { get; set; }
        public int FA_UsefulLifeYears { get; set; } = 5;
        public decimal FA_DepreciationRatePct { get; set; } = 20m;
        public string? FA_CustodianName { get; set; }
        public string? FA_CustodianType { get; set; }
        public string? FA_Location { get; set; }
        public string FA_Condition { get; set; } = "Good";
        public DateTime? FA_WarrantyExpiry { get; set; }
        public string FA_Status { get; set; } = "Active";
        public decimal BookValue { get; set; }
    }

    public class SaleableSaleRequest
    {
        public Guid StudentId { get; set; }
        public Guid? AcademicYearId { get; set; }
        public Guid StoreId { get; set; }
        public Guid? PaymentMethodId { get; set; }
        public string PaymentMode { get; set; } = "Cash"; // Cash | UPI | Card | LedgerDue
        public bool CollectNow { get; set; } = true;
        public List<RequisitionLineInput> Lines { get; set; } = new();
    }

    public class SaleableSaleDto
    {
        public Guid SIS_Id { get; set; }
        public string SIS_SaleNumber { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public string? AdmissionNo { get; set; }
        public decimal SIS_Subtotal { get; set; }
        public decimal SIS_TaxAmount { get; set; }
        public decimal SIS_TotalAmount { get; set; }
        public string SIS_PaymentStatus { get; set; } = "Paid";
        public Guid? SIS_FeeInvoiceId { get; set; }
        public Guid? SIS_PaymentId { get; set; }
        public DateTime SIS_SaleDate { get; set; }
    }

    // ─── Dashboard & Combined Financial Reports ─────────────────────────────
    public class OpsDashboardSummary
    {
        public decimal MonthExpenseTotal { get; set; }
        public decimal SessionBudgetAllocated { get; set; }
        public decimal SessionBudgetUsed { get; set; }
        public int PendingExpenseApprovals { get; set; }
        public int PendingRequisitions { get; set; }
        public int LowStockCount { get; set; }
        public int OpenPoCount { get; set; }
        public int ExpiringSoonCount { get; set; }
        public decimal PettyCashTotalBalance { get; set; }
        public decimal TotalInventoryValuation { get; set; }
        public decimal SessionFeeIncome { get; set; }
        public decimal SessionTotalExpenses { get; set; }
        public decimal SessionNetSurplus => SessionFeeIncome - SessionTotalExpenses;
        public List<(string Category, decimal Amount)> TopSpendCategories { get; set; } = new();
        public List<InventoryItem> LowStockItems { get; set; } = new();
        public List<(string ItemName, string StoreName, string BatchNo, DateTime ExpiryDate, decimal Qty)> ExpiringBatches { get; set; } = new();
    }

    public class OpsReportBundle
    {
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public Guid? AcademicYearId { get; set; }
        public decimal TotalFeeCollections { get; set; }
        public decimal TotalCounterSales { get; set; }
        public decimal TotalExpensesPaid { get; set; }
        public decimal NetProfitLoss => TotalFeeCollections - TotalExpensesPaid;
        public List<(string MonthLabel, decimal Income, decimal Expense)> MonthlyTrend { get; set; } = new();
        public List<BudgetHeadDto> BudgetActuals { get; set; } = new();
        public List<VendorExtended> VendorLedger { get; set; } = new();
        public List<InventoryItem> StockValuation { get; set; } = new();
        public List<ExpenseRecordDto> Expenses { get; set; } = new();
        public List<FixedAssetDto> Assets { get; set; } = new();
        public List<(DateTime Date, string Account, string Mode, decimal Debit, decimal Credit, string Description)> CashBankBook { get; set; } = new();
    }

    public class OpsWorkspaceViewModel
    {
        public OpsUserContext User { get; set; } = new();
        public OpsDashboardSummary Summary { get; set; } = new();
        public List<SelectListItem> SessionOptions { get; set; } = new();
        public List<SelectListItem> DepartmentOptions { get; set; } = new();
        public List<SelectListItem> CategoryOptions { get; set; } = new();
        public List<SelectListItem> VendorOptions { get; set; } = new();
        public List<SelectListItem> StoreOptions { get; set; } = new();
        public List<SelectListItem> PaymentMethodOptions { get; set; } = new();
        public List<SelectListItem> UnitOptions { get; set; } = new();
        public List<SelectListItem> InventoryCategoryOptions { get; set; } = new();
        public List<SelectListItem> StudentOptions { get; set; } = new();
    }
}
