using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.Operations;

namespace IMS.DAL.Interfaces
{
    public interface IInventoryOpsDAL
    {
        // Stores, Units, Categories, Brands & Items
        Task<List<InventoryStore>> GetStoresAsync(Guid tenantId, bool activeOnly = false);
        Task<Guid> SaveStoreAsync(Guid tenantId, InventoryStore store, Guid userId);
        Task<List<(Guid Id, string Name, string Code)>> GetProductCategoriesAsync(Guid tenantId);
        Task<List<(Guid Id, string Name, string Code, string? BaseUnit, decimal Factor)>> GetProductUnitsAsync(Guid tenantId);
        Task<List<(Guid Id, string Name, string Code)>> GetProductBrandsAsync(Guid tenantId);
        Task<Guid> SaveInventoryItemAsync(Guid tenantId, InventoryItem item, Guid userId);
        Task<List<InventoryItem>> GetItemsWithStockAsync(Guid tenantId, Guid? storeId = null, string? itemType = null, bool lowStockOnly = false, string? search = null);
        Task<InventoryItem?> GetItemByIdAsync(Guid tenantId, Guid itemId, Guid? storeId = null);
        Task<decimal> GetAvailableStockAsync(Guid tenantId, Guid storeId, Guid itemId);
        Task<List<StockLedgerRowDto>> GetStockLedgerAsync(Guid tenantId, Guid? storeId = null, Guid? itemId = null);

        // Requisitions
        Task<(Guid Id, string Number)> CreateRequisitionAsync(Guid tenantId, RequisitionCreateRequest req, Guid userId, string userName);
        Task<List<RequisitionDto>> GetRequisitionsAsync(Guid tenantId, Guid? requestedByFilter = null);
        Task<bool> ApproveRejectRequisitionAsync(Guid tenantId, Guid reqId, bool approve, Dictionary<Guid, decimal>? approvedQtys, string? rejectReason, Guid actorId);

        // Procurement (PO -> GRN -> Linked Expense -> Vendor Payment)
        Task<List<PurchaseOrderDto>> GetPurchaseOrdersAsync(Guid tenantId);
        Task<(Guid Id, string Number)> CreatePurchaseOrderAsync(Guid tenantId, PurchaseOrderCreateRequest req, Guid userId);
        Task<List<GrnRecordDto>> GetGrnsAsync(Guid tenantId);
        Task<(Guid GrnId, string GrnNumber, Guid? LinkedExpenseId)> ReceiveGrnAsync(Guid tenantId, GrnCreateRequest req, Guid userId, string? userName);
        Task<(Guid PaymentId, string PaymentNo)> RecordVendorPaymentAsync(Guid tenantId, Guid vendorId, Guid? grnId, decimal amount, string mode, string? reference, string? notes, Guid userId);

        // Issues, Transfers, Returns, Audits, Damage Write-Offs
        Task<(bool Ok, string Message, Guid? IssueId, string? IssueNo)> IssueStockAsync(Guid tenantId, StockIssueRequest req, Guid userId);
        Task<(bool Ok, string Message, Guid? TransferId, string? TransferNo)> InitiateTransferAsync(Guid tenantId, StockTransferRequest req, Guid userId);
        Task<(bool Ok, string Message)> ReceiveTransferAsync(Guid tenantId, Guid transferId, Guid userId);
        Task<(bool Ok, string Message, Guid? ReturnId, string? ReturnNo, string? DebitNoteNo)> ProcessReturnAsync(Guid tenantId, StockReturnRequest req, Guid userId);

        Task<List<StockAuditDto>> GetAuditsAsync(Guid tenantId);
        Task<(Guid AuditId, string AuditNo)> SubmitStockAuditAsync(Guid tenantId, StockAuditRequest req, Guid userId);
        Task<(bool Ok, string Message)> ApproveRejectAuditAsync(Guid tenantId, Guid auditId, bool approve, string? reason, Guid actorId);
        Task<(bool Ok, string Message, Guid? WriteOffId)> SubmitAndApproveWriteOffAsync(Guid tenantId, DamageWriteOffRequest req, bool autoApprove, Guid userId);

        // Fixed Assets & Depreciation
        Task<List<FixedAssetDto>> GetFixedAssetsAsync(Guid tenantId);
        Task<(Guid Id, string Tag)> RegisterAssetAsync(Guid tenantId, FixedAssetDto asset, Guid userId);
        Task<bool> TransferOrMaintainAssetAsync(Guid tenantId, Guid assetId, string actionType, string toCustodian, string toLocation, string? condition, string? remarks, Guid userId);
        Task<bool> DisposeAssetAsync(Guid tenantId, Guid assetId, decimal disposalAmount, string remarks, Guid userId);

        // Saleable Items -> Fee Master Integration
        Task<List<SaleableSaleDto>> GetSaleableSalesAsync(Guid tenantId);
        Task<(bool Ok, string Message, Guid? SaleId, string? SaleNo, Guid? InvoiceId, Guid? PaymentId)> SellSaleableItemsAsync(Guid tenantId, SaleableSaleRequest req, Guid userId);
        Task<(bool Ok, string Message)> ReturnSaleableSaleAsync(Guid tenantId, Guid saleId, Guid userId);

        // Integrity Check Helper (for Tests & Diagnostics)
        Task<(decimal BatchTotal, decimal LedgerSum)> GetStockReconciliationAsync(Guid tenantId, Guid storeId, Guid itemId);
    }
}
