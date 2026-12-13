using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using IMS.Models.Operations;

namespace IMS.Services.Interfaces
{
    public interface IExpenseOpsService
    {
        Task<OpsWorkspaceViewModel> GetWorkspaceAsync(Guid tenantId, OpsUserContext user, Guid? sessionId = null);
        Task<List<ExpenseCategoryExtended>> GetExpenseCategoriesAsync(Guid tenantId, bool activeOnly = false);
        Task<OpsActionResult> SaveExpenseCategoryAsync(Guid tenantId, ExpenseCategoryExtended cat, OpsUserContext user);
        Task<OpsActionResult> DeleteExpenseCategoryAsync(Guid tenantId, Guid id, OpsUserContext user);

        Task<List<VendorExtended>> GetVendorsAsync(Guid tenantId, bool activeOnly = false);
        Task<OpsActionResult> SaveVendorAsync(Guid tenantId, VendorExtended vendor, OpsUserContext user);
        Task<OpsActionResult> DeleteVendorAsync(Guid tenantId, Guid id, OpsUserContext user);

        Task<List<ExpenseRecordDto>> GetExpensesAsync(Guid tenantId, string? status = null, Guid? categoryId = null, Guid? departmentId = null, Guid? vendorId = null, DateTime? fromDate = null, DateTime? toDate = null, string? search = null);
        Task<ExpenseRecordDto?> GetExpenseByIdAsync(Guid tenantId, Guid id);
        Task<OpsActionResult> SaveOrSubmitExpenseAsync(Guid tenantId, ExpenseEntryRequest req, OpsUserContext user);
        Task<OpsActionResult> ApproveExpenseAsync(Guid tenantId, Guid expenseId, OpsUserContext user);
        Task<OpsActionResult> RejectExpenseAsync(Guid tenantId, Guid expenseId, string reason, OpsUserContext user);
        Task<OpsActionResult> MarkExpensePaidAsync(Guid tenantId, Guid expenseId, string? paymentRef, OpsUserContext user);
        Task<OpsActionResult> CancelOrReverseExpenseAsync(Guid tenantId, Guid expenseId, string reason, OpsUserContext user);

        Task<OpsActionResult> UploadAttachmentAsync(Guid tenantId, Guid expenseId, string originalFileName, string contentType, Stream fileStream, long length, OpsUserContext user);
        Task<List<ExpenseAttachmentDto>> GetAttachmentsAsync(Guid tenantId, Guid expenseId);
        string GenerateSignedAttachmentUrl(Guid tenantId, Guid attachmentId);
        Task<(bool Ok, string Error, byte[] Bytes, string ContentType, string FileName)> DownloadAttachmentByTokenAsync(string token);

        Task<List<BudgetHeadDto>> GetBudgetsAsync(Guid tenantId, Guid? academicYearId = null);
        Task<OpsActionResult> SaveBudgetAsync(Guid tenantId, BudgetHeadDto budget, OpsUserContext user);

        Task<List<PettyCashAccountDto>> GetPettyCashAccountsAsync(Guid tenantId);
        Task<List<PettyCashTransactionDto>> GetPettyCashTransactionsAsync(Guid tenantId, Guid accountId);
        Task<OpsActionResult> TransactPettyCashAsync(Guid tenantId, Guid accountId, string txnType, decimal amount, string description, string? reference, DateTime date, OpsUserContext user);

        Task<List<RecurringExpenseDto>> GetRecurringExpensesAsync(Guid tenantId);
        Task<OpsActionResult> SaveRecurringExpenseAsync(Guid tenantId, RecurringExpenseDto req, OpsUserContext user);
        Task<OpsActionResult> ProcessDueRecurringDraftsAsync(Guid tenantId, OpsUserContext user);

        Task<List<StaffReimbursementDto>> GetReimbursementsAsync(Guid tenantId, OpsUserContext user);
        Task<OpsActionResult> CreateReimbursementAsync(Guid tenantId, StaffReimbursementDto req, OpsUserContext user);
        Task<OpsActionResult> ApproveRejectReimbursementAsync(Guid tenantId, Guid id, bool approve, string? reason, OpsUserContext user);
        Task<OpsActionResult> SettleReimbursementAsync(Guid tenantId, Guid id, string settlementRef, OpsUserContext user);

        Task<OpsReportBundle> GetReportBundleAsync(Guid tenantId, DateTime fromDate, DateTime toDate, Guid? academicYearId = null);
        Task<(byte[] Bytes, string FileName, string ContentType)> ExportReportExcelAsync(Guid tenantId, DateTime fromDate, DateTime toDate, Guid? academicYearId = null);
        Task<(byte[] Bytes, string FileName, string ContentType)> ExportReportPdfAsync(Guid tenantId, DateTime fromDate, DateTime toDate, Guid? academicYearId = null);
    }

    public interface IInventoryOpsService
    {
        Task<List<InventoryStore>> GetStoresAsync(Guid tenantId, bool activeOnly = false);
        Task<OpsActionResult> SaveStoreAsync(Guid tenantId, InventoryStore store, OpsUserContext user);
        Task<List<InventoryItem>> GetItemsAsync(Guid tenantId, Guid? storeId = null, string? itemType = null, bool lowStockOnly = false, string? search = null);
        Task<OpsActionResult> SaveItemAsync(Guid tenantId, InventoryItem item, OpsUserContext user);
        Task<List<StockLedgerRowDto>> GetStockLedgerAsync(Guid tenantId, Guid? storeId = null, Guid? itemId = null);
        Task<List<(Guid ItemId, string Sku, string Name, decimal CurrentStock, decimal ReorderLevel, decimal SuggestedReorderQty)>> GetReorderSuggestionsAsync(Guid tenantId);

        Task<List<RequisitionDto>> GetRequisitionsAsync(Guid tenantId, OpsUserContext user);
        Task<OpsActionResult> CreateRequisitionAsync(Guid tenantId, RequisitionCreateRequest req, OpsUserContext user);
        Task<OpsActionResult> ApproveRejectRequisitionAsync(Guid tenantId, Guid reqId, bool approve, Dictionary<Guid, decimal>? approvedQtys, string? rejectReason, OpsUserContext user);

        Task<List<PurchaseOrderDto>> GetPurchaseOrdersAsync(Guid tenantId);
        Task<OpsActionResult> CreatePurchaseOrderAsync(Guid tenantId, PurchaseOrderCreateRequest req, OpsUserContext user);
        Task<List<GrnRecordDto>> GetGrnsAsync(Guid tenantId);
        Task<OpsActionResult> ReceiveGrnAsync(Guid tenantId, GrnCreateRequest req, OpsUserContext user);
        Task<OpsActionResult> RecordVendorPaymentAsync(Guid tenantId, Guid vendorId, Guid? grnId, decimal amount, string mode, string? reference, string? notes, OpsUserContext user);

        Task<OpsActionResult> IssueStockAsync(Guid tenantId, StockIssueRequest req, OpsUserContext user);
        Task<OpsActionResult> InitiateTransferAsync(Guid tenantId, StockTransferRequest req, OpsUserContext user);
        Task<OpsActionResult> ReceiveTransferAsync(Guid tenantId, Guid transferId, OpsUserContext user);
        Task<OpsActionResult> ProcessReturnAsync(Guid tenantId, StockReturnRequest req, OpsUserContext user);

        Task<List<StockAuditDto>> GetAuditsAsync(Guid tenantId);
        Task<OpsActionResult> SubmitStockAuditAsync(Guid tenantId, StockAuditRequest req, OpsUserContext user);
        Task<OpsActionResult> ApproveRejectAuditAsync(Guid tenantId, Guid auditId, bool approve, string? reason, OpsUserContext user);
        Task<OpsActionResult> SubmitWriteOffAsync(Guid tenantId, DamageWriteOffRequest req, OpsUserContext user);

        Task<List<FixedAssetDto>> GetFixedAssetsAsync(Guid tenantId);
        Task<OpsActionResult> RegisterAssetAsync(Guid tenantId, FixedAssetDto asset, OpsUserContext user);
        Task<OpsActionResult> TransferOrMaintainAssetAsync(Guid tenantId, Guid assetId, string actionType, string toCustodian, string toLocation, string? condition, string? remarks, OpsUserContext user);
        Task<OpsActionResult> DisposeAssetAsync(Guid tenantId, Guid assetId, decimal disposalAmount, string remarks, OpsUserContext user);

        Task<List<SaleableSaleDto>> GetSaleableSalesAsync(Guid tenantId);
        Task<OpsActionResult> SellSaleableItemsAsync(Guid tenantId, SaleableSaleRequest req, OpsUserContext user);
        Task<OpsActionResult> ReturnSaleableSaleAsync(Guid tenantId, Guid saleId, OpsUserContext user);
    }
}
