using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Models.Operations;
using IMS.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace IMS.Services
{
    public class InventoryOpsService : IInventoryOpsService
    {
        private readonly IInventoryOpsDAL _dal;
        private readonly ILogger<InventoryOpsService> _logger;

        public InventoryOpsService(IInventoryOpsDAL dal, ILogger<InventoryOpsService> logger)
        {
            _dal = dal;
            _logger = logger;
        }

        public Task<List<InventoryStore>> GetStoresAsync(Guid tenantId, bool activeOnly = false)
            => _dal.GetStoresAsync(tenantId, activeOnly);

        public async Task<OpsActionResult> SaveStoreAsync(Guid tenantId, InventoryStore store, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanInventoryMaster)
                return OpsActionResult.Fail("You do not have permission to manage stores.", 403);
            if (string.IsNullOrWhiteSpace(store.IS_Name) || string.IsNullOrWhiteSpace(store.IS_Code))
                return OpsActionResult.Warn("Store name and code are required.");

            try
            {
                var id = await _dal.SaveStoreAsync(tenantId, store, user.UserId);
                return OpsActionResult.Ok("Store saved successfully.", id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving inventory store");
                return OpsActionResult.Fail("Could not save store. Ensure store code is unique.");
            }
        }

        public Task<List<InventoryItem>> GetItemsAsync(Guid tenantId, Guid? storeId = null, string? itemType = null, bool lowStockOnly = false, string? search = null)
            => _dal.GetItemsWithStockAsync(tenantId, storeId, itemType, lowStockOnly, search);

        public async Task<OpsActionResult> SaveItemAsync(Guid tenantId, InventoryItem item, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanInventoryMaster)
                return OpsActionResult.Fail("You do not have permission to manage inventory items.", 403);
            if (string.IsNullOrWhiteSpace(item.II_Name) || item.II_CategoryId == Guid.Empty || item.II_UnitId == Guid.Empty)
                return OpsActionResult.Warn("Item name, category, and unit are required.");
            if (item.II_PurchasePrice < 0 || item.II_SellingPrice < 0)
                return OpsActionResult.Warn("Item prices cannot be negative.");

            try
            {
                var id = await _dal.SaveInventoryItemAsync(tenantId, item, user.UserId);
                return OpsActionResult.Ok("Inventory item saved successfully.", id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving inventory item");
                return OpsActionResult.Fail("Could not save inventory item. Check for duplicate SKU.");
            }
        }

        public Task<List<StockLedgerRowDto>> GetStockLedgerAsync(Guid tenantId, Guid? storeId = null, Guid? itemId = null)
            => _dal.GetStockLedgerAsync(tenantId, storeId, itemId);

        public async Task<List<(Guid ItemId, string Sku, string Name, decimal CurrentStock, decimal ReorderLevel, decimal SuggestedReorderQty)>> GetReorderSuggestionsAsync(Guid tenantId)
        {
            var items = await _dal.GetItemsWithStockAsync(tenantId, lowStockOnly: true);
            var ledger = await _dal.GetStockLedgerAsync(tenantId);
            var cutoff = DateTime.UtcNow.AddDays(-30);

            var outByItem = ledger
                .Where(l => l.ISL_QtyDelta < 0 && l.ISL_CreatedAt >= cutoff)
                .GroupBy(l => l.ItemSku)
                .ToDictionary(g => g.Key, g => g.Sum(x => -x.ISL_QtyDelta));

            var list = new List<(Guid, string, string, decimal, decimal, decimal)>();
            foreach (var it in items)
            {
                outByItem.TryGetValue(it.II_Sku, out var consumed30d);
                decimal target = Math.Max(it.II_MaxLevel ?? (it.II_ReorderLevel * 2m), consumed30d + it.II_ReorderLevel);
                decimal suggested = Math.Max(1m, Math.Ceiling(target - it.CurrentStock));
                list.Add((it.II_Id, it.II_Sku, it.II_Name, it.CurrentStock, it.II_ReorderLevel, suggested));
            }
            return list;
        }

        // ─── Requisitions ─────────────────────────────────────────────────────
        public Task<List<RequisitionDto>> GetRequisitionsAsync(Guid tenantId, OpsUserContext user)
        {
            Guid? filterByUser = (user.IsTeacherOnly && !user.IsAdmin && !user.CanIssue && !user.CanExpenseApprove)
                ? user.UserId
                : null;
            return _dal.GetRequisitionsAsync(tenantId, filterByUser);
        }

        public async Task<OpsActionResult> CreateRequisitionAsync(Guid tenantId, RequisitionCreateRequest req, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanRequisition && !user.CanIssue)
                return OpsActionResult.Fail("You do not have permission to raise requisitions.", 403);
            if (req.StoreId == Guid.Empty || req.Lines == null || req.Lines.Count == 0 || req.Lines.Any(l => l.Quantity <= 0))
                return OpsActionResult.Warn("Select a store and at least one item with positive quantity.");

            var (id, number) = await _dal.CreateRequisitionAsync(tenantId, req, user.UserId, user.UserName ?? "Staff");
            return OpsActionResult.Ok($"Requisition {number} submitted.", id, number);
        }

        public async Task<OpsActionResult> ApproveRejectRequisitionAsync(
            Guid tenantId, Guid reqId, bool approve, Dictionary<Guid, decimal>? approvedQtys, string? rejectReason, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanIssue && !user.CanExpenseApprove && !user.IsApprover)
                return OpsActionResult.Fail("You do not have permission to approve/reject requisitions.", 403);
            if (!approve && string.IsNullOrWhiteSpace(rejectReason))
                return OpsActionResult.Warn("Rejection reason is mandatory.");

            var ok = await _dal.ApproveRejectRequisitionAsync(tenantId, reqId, approve, approvedQtys, rejectReason, user.UserId);
            return ok
                ? OpsActionResult.Ok(approve ? "Requisition approved." : "Requisition rejected.", reqId)
                : OpsActionResult.Warn("Requisition is not pending or cannot be updated.", 422);
        }

        // ─── Procurement: PO -> GRN -> Vendor Payment ─────────────────────────
        public Task<List<PurchaseOrderDto>> GetPurchaseOrdersAsync(Guid tenantId)
            => _dal.GetPurchaseOrdersAsync(tenantId);

        public async Task<OpsActionResult> CreatePurchaseOrderAsync(Guid tenantId, PurchaseOrderCreateRequest req, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanPurchase)
                return OpsActionResult.Fail("You do not have permission to create purchase orders.", 403);
            if (req.VendorId == Guid.Empty || req.StoreId == Guid.Empty || req.Lines == null || req.Lines.Count == 0)
                return OpsActionResult.Warn("Vendor, store, and at least one order line are required.");

            var (id, num) = await _dal.CreatePurchaseOrderAsync(tenantId, req, user.UserId);
            return OpsActionResult.Ok($"Purchase Order {num} created.", id, num);
        }

        public Task<List<GrnRecordDto>> GetGrnsAsync(Guid tenantId)
            => _dal.GetGrnsAsync(tenantId);

        public async Task<OpsActionResult> ReceiveGrnAsync(Guid tenantId, GrnCreateRequest req, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanPurchase && !user.CanIssue)
                return OpsActionResult.Fail("You do not have permission to record goods receipts (GRN).", 403);
            if (req.VendorId == Guid.Empty || req.StoreId == Guid.Empty || req.Lines == null || req.Lines.Count == 0 || req.Lines.All(l => l.ReceivedQty <= 0))
                return OpsActionResult.Warn("Vendor, store, and at least one received quantity > 0 are required.");

            var (grnId, grnNo, expId) = await _dal.ReceiveGrnAsync(tenantId, req, user.UserId, user.UserName);
            var msg = expId.HasValue
                ? $"GRN {grnNo} saved. Stock updated and linked expense created."
                : $"GRN {grnNo} saved. Stock updated.";
            return OpsActionResult.Ok(msg, grnId, grnNo, new { linkedExpenseId = expId });
        }

        public async Task<OpsActionResult> RecordVendorPaymentAsync(
            Guid tenantId, Guid vendorId, Guid? grnId, decimal amount, string mode, string? reference, string? notes, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanExpensePay && !user.CanPurchase)
                return OpsActionResult.Fail("You do not have permission to record vendor payments.", 403);
            if (amount <= 0)
                return OpsActionResult.Warn("Payment amount must be positive.");

            var (id, num) = await _dal.RecordVendorPaymentAsync(tenantId, vendorId, grnId, amount, mode, reference, notes, user.UserId);
            return OpsActionResult.Ok($"Vendor payment {num} recorded.", id, num);
        }

        // ─── Stock Issue, Transfer, Return, Audit, Write-Off ──────────────────
        public async Task<OpsActionResult> IssueStockAsync(Guid tenantId, StockIssueRequest req, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanIssue)
                return OpsActionResult.Fail("You do not have permission to issue stock.", 403);
            if (req.StoreId == Guid.Empty || req.Lines == null || req.Lines.Count == 0 || req.Lines.Any(l => l.Quantity <= 0))
                return OpsActionResult.Warn("Store and valid positive line quantities are required.");
            if (string.IsNullOrWhiteSpace(req.IssuedToName))
                return OpsActionResult.Warn("Recipient name (Issued To) is required.");

            var res = await _dal.IssueStockAsync(tenantId, req, user.UserId);
            return res.Ok
                ? OpsActionResult.Ok(res.Message, res.IssueId, res.IssueNo)
                : OpsActionResult.Warn(res.Message, 422);
        }

        public async Task<OpsActionResult> InitiateTransferAsync(Guid tenantId, StockTransferRequest req, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanIssue)
                return OpsActionResult.Fail("You do not have permission to transfer stock.", 403);
            if (req.FromStoreId == Guid.Empty || req.ToStoreId == Guid.Empty || req.FromStoreId == req.ToStoreId)
                return OpsActionResult.Warn("Select distinct source and destination stores.");
            if (req.Lines == null || req.Lines.Count == 0 || req.Lines.Any(l => l.Quantity <= 0))
                return OpsActionResult.Warn("Provide at least one item with positive quantity.");

            var res = await _dal.InitiateTransferAsync(tenantId, req, user.UserId);
            return res.Ok
                ? OpsActionResult.Ok(res.Message, res.TransferId, res.TransferNo)
                : OpsActionResult.Warn(res.Message, 422);
        }

        public async Task<OpsActionResult> ReceiveTransferAsync(Guid tenantId, Guid transferId, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanIssue)
                return OpsActionResult.Fail("You do not have permission to confirm store transfers.", 403);

            var res = await _dal.ReceiveTransferAsync(tenantId, transferId, user.UserId);
            return res.Ok ? OpsActionResult.Ok(res.Message, transferId) : OpsActionResult.Warn(res.Message, 422);
        }

        public async Task<OpsActionResult> ProcessReturnAsync(Guid tenantId, StockReturnRequest req, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanIssue && !user.CanAdjust)
                return OpsActionResult.Fail("You do not have permission to process stock returns.", 403);
            if (req.Quantity <= 0 || string.IsNullOrWhiteSpace(req.Reason))
                return OpsActionResult.Warn("Positive return quantity and reason are required.");

            var res = await _dal.ProcessReturnAsync(tenantId, req, user.UserId);
            return res.Ok
                ? OpsActionResult.Ok(res.Message, res.ReturnId, res.DebitNoteNo ?? res.ReturnNo)
                : OpsActionResult.Warn(res.Message, 422);
        }

        public Task<List<StockAuditDto>> GetAuditsAsync(Guid tenantId)
            => _dal.GetAuditsAsync(tenantId);

        public async Task<OpsActionResult> SubmitStockAuditAsync(Guid tenantId, StockAuditRequest req, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanAdjust && !user.CanIssue)
                return OpsActionResult.Fail("You do not have permission to submit physical stock audits.", 403);
            if (req.StoreId == Guid.Empty || string.IsNullOrWhiteSpace(req.Reason) || req.Lines == null || req.Lines.Count == 0)
                return OpsActionResult.Warn("Store, reason, and physical counts are required.");

            var (id, num) = await _dal.SubmitStockAuditAsync(tenantId, req, user.UserId);
            return OpsActionResult.Ok($"Physical stock audit {num} submitted for approval.", id, num);
        }

        public async Task<OpsActionResult> ApproveRejectAuditAsync(Guid tenantId, Guid auditId, bool approve, string? reason, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanAdjust && !user.CanExpenseApprove && !user.IsApprover)
                return OpsActionResult.Fail("You do not have permission to approve/reject stock audits.", 403);
            if (string.IsNullOrWhiteSpace(reason))
                return OpsActionResult.Warn("A mandatory reason is required to approve or reject a stock audit variance.");

            var audits = await _dal.GetAuditsAsync(tenantId);
            var target = audits.FirstOrDefault(a => a.SA_Id == auditId);
            if (target == null) return OpsActionResult.Fail("Audit record not found.", 404);
            if (target.SA_CreatedBy.HasValue && target.SA_CreatedBy.Value != Guid.Empty && target.SA_CreatedBy.Value == user.UserId)
                return OpsActionResult.Fail("Maker-checker policy: creator cannot approve or reject their own stock audit.", 403);

            var res = await _dal.ApproveRejectAuditAsync(tenantId, auditId, approve, reason, user.UserId);
            return res.Ok ? OpsActionResult.Ok(res.Message, auditId) : OpsActionResult.Warn(res.Message, 422);
        }

        public async Task<OpsActionResult> SubmitWriteOffAsync(Guid tenantId, DamageWriteOffRequest req, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanAdjust)
                return OpsActionResult.Fail("You do not have permission to write off damaged or expired stock.", 403);
            if (req.Quantity <= 0 || string.IsNullOrWhiteSpace(req.Reason))
                return OpsActionResult.Warn("Positive write-off quantity and mandatory reason are required.");

            var res = await _dal.SubmitAndApproveWriteOffAsync(tenantId, req, autoApprove: true, user.UserId);
            return res.Ok ? OpsActionResult.Ok(res.Message, res.WriteOffId) : OpsActionResult.Warn(res.Message, 422);
        }

        // ─── Fixed Assets ─────────────────────────────────────────────────────
        public Task<List<FixedAssetDto>> GetFixedAssetsAsync(Guid tenantId)
            => _dal.GetFixedAssetsAsync(tenantId);

        public async Task<OpsActionResult> RegisterAssetAsync(Guid tenantId, FixedAssetDto asset, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanAsset)
                return OpsActionResult.Fail("You do not have permission to manage fixed assets.", 403);
            if (asset.FA_ItemId == Guid.Empty || asset.FA_StoreId == Guid.Empty || asset.FA_PurchaseCost <= 0)
                return OpsActionResult.Warn("Asset item, store, and positive purchase cost are required.");

            var (id, tag) = await _dal.RegisterAssetAsync(tenantId, asset, user.UserId);
            return OpsActionResult.Ok($"Fixed asset {tag} registered.", id, tag);
        }

        public async Task<OpsActionResult> TransferOrMaintainAssetAsync(
            Guid tenantId, Guid assetId, string actionType, string toCustodian, string toLocation, string? condition, string? remarks, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanAsset)
                return OpsActionResult.Fail("You do not have permission to update fixed assets.", 403);

            var ok = await _dal.TransferOrMaintainAssetAsync(tenantId, assetId, actionType, toCustodian, toLocation, condition, remarks, user.UserId);
            return ok ? OpsActionResult.Ok($"Asset {actionType.ToLowerInvariant()} recorded.", assetId) : OpsActionResult.Fail("Asset not found.", 404);
        }

        public async Task<OpsActionResult> DisposeAssetAsync(Guid tenantId, Guid assetId, decimal disposalAmount, string remarks, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanAsset)
                return OpsActionResult.Fail("You do not have permission to dispose fixed assets.", 403);

            var ok = await _dal.DisposeAssetAsync(tenantId, assetId, disposalAmount, remarks, user.UserId);
            return ok ? OpsActionResult.Ok("Asset marked as Disposed.", assetId) : OpsActionResult.Fail("Asset not found.", 404);
        }

        // ─── Saleable Items -> Fee Master Integration ─────────────────────────
        public Task<List<SaleableSaleDto>> GetSaleableSalesAsync(Guid tenantId)
            => _dal.GetSaleableSalesAsync(tenantId);

        public async Task<OpsActionResult> SellSaleableItemsAsync(Guid tenantId, SaleableSaleRequest req, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanSale && !user.CanExpensePay && !user.CanIssue)
                return OpsActionResult.Fail("You do not have permission to sell store items to students.", 403);
            if (req.StudentId == Guid.Empty || req.StoreId == Guid.Empty || req.Lines == null || req.Lines.Count == 0 || req.Lines.Any(l => l.Quantity <= 0))
                return OpsActionResult.Warn("Student, store, and positive item quantities are required.");

            var res = await _dal.SellSaleableItemsAsync(tenantId, req, user.UserId);
            return res.Ok
                ? OpsActionResult.Ok(res.Message, res.SaleId, res.SaleNo, new { invoiceId = res.InvoiceId, paymentId = res.PaymentId })
                : OpsActionResult.Warn(res.Message, 422);
        }

        public async Task<OpsActionResult> ReturnSaleableSaleAsync(Guid tenantId, Guid saleId, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanSale && !user.CanIssue)
                return OpsActionResult.Fail("You do not have permission to process sale returns.", 403);

            var res = await _dal.ReturnSaleableSaleAsync(tenantId, saleId, user.UserId);
            return res.Ok ? OpsActionResult.Ok(res.Message, saleId) : OpsActionResult.Warn(res.Message, 422);
        }
    }
}
