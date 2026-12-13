using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Helpers.Constants;
using IMS.Models.Operations;
using IMS.Services.Interfaces;
using IMS.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace IMS.Web.Controllers
{
    [Authorize]
    public class InventoryController : Controller
    {
        private readonly IInventoryOpsService _invService;
        private readonly IExpenseOpsService _expService;
        private readonly ILogger<InventoryController> _logger;

        public InventoryController(
            IInventoryOpsService invService,
            IExpenseOpsService expService,
            ILogger<InventoryController> logger)
        {
            _invService = invService;
            _expService = expService;
            _logger = logger;
        }

        private Guid CurrentTenantId
        {
            get
            {
                var raw = User?.FindFirst("tenant_id")?.Value;
                if (Guid.TryParse(raw, out var id) && id != Guid.Empty) return id;
                return HardcodedMasterData.CurrentTenantId;
            }
        }

        private OpsUserContext CurrentUserContext() => ExpenseOpsController.BuildUserContext(User, HttpContext);

        private IActionResult ForbiddenResponse(string message)
        {
            if (ControllerAlertExtensions.IsAjaxOrJsonRequest(Request))
                return this.JsonAlertError(message, StatusCodes.Status403Forbidden);

            Response.StatusCode = StatusCodes.Status403Forbidden;
            this.SetFlashAlert("error", message, "Access Denied");
            return View("~/Views/Home/AccessDenied.cshtml");
        }

        private IActionResult FromServiceResult(OpsActionResult res)
        {
            Response.StatusCode = res.StatusCode;
            return Json(new
            {
                success = res.Success,
                status = res.Success ? (res.IsWarning ? "warning" : "success") : (res.IsWarning ? "warning" : "error"),
                isWarning = res.IsWarning,
                requiresOverride = res.RequiresOverride,
                code = res.Code,
                message = res.Message,
                id = res.Id,
                data = res.Data
            });
        }

        // ─── Views ───────────────────────────────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> Index(Guid? sessionId = null)
        {
            var ctx = CurrentUserContext();
            if (ctx.IsStudentOrGuardian || (!ctx.IsAdmin && !ctx.CanInventoryMaster && !ctx.CanRequisition && !ctx.CanPurchase && !ctx.CanIssue && !ctx.CanAdjust))
                return ForbiddenResponse("You do not have permission to access Inventory Management.");

            var vm = await _expService.GetWorkspaceAsync(CurrentTenantId, ctx, sessionId);
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> AssetsAndSales(Guid? sessionId = null)
        {
            var ctx = CurrentUserContext();
            if (ctx.IsStudentOrGuardian || (!ctx.IsAdmin && !ctx.CanAsset && !ctx.CanSale && !ctx.CanIssue))
                return ForbiddenResponse("You do not have permission to access Fixed Assets & Student Store Sales.");

            var vm = await _expService.GetWorkspaceAsync(CurrentTenantId, ctx, sessionId);
            return View(vm);
        }

        // ─── Catalog, Stores & Stock Ledger ──────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> ListStores()
            => Json(new { success = true, rows = await _invService.GetStoresAsync(CurrentTenantId) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveStore([FromBody] InventoryStore store)
            => FromServiceResult(await _invService.SaveStoreAsync(CurrentTenantId, store, CurrentUserContext()));

        [HttpGet]
        public async Task<IActionResult> ListItems(Guid? storeId = null, string? itemType = null, bool lowStockOnly = false, string? search = null)
            => Json(new { success = true, rows = await _invService.GetItemsAsync(CurrentTenantId, storeId, itemType, lowStockOnly, search) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveItem([FromBody] InventoryItem item)
            => FromServiceResult(await _invService.SaveItemAsync(CurrentTenantId, item, CurrentUserContext()));

        [HttpGet]
        public async Task<IActionResult> StockLedger(Guid? storeId = null, Guid? itemId = null)
            => Json(new { success = true, rows = await _invService.GetStockLedgerAsync(CurrentTenantId, storeId, itemId) });

        [HttpGet]
        public async Task<IActionResult> ReorderSuggestions()
        {
            var list = await _invService.GetReorderSuggestionsAsync(CurrentTenantId);
            var rows = new List<object>();
            foreach (var r in list)
            {
                rows.Add(new
                {
                    itemId = r.ItemId,
                    sku = r.Sku,
                    name = r.Name,
                    currentStock = r.CurrentStock,
                    reorderLevel = r.ReorderLevel,
                    suggestedReorderQty = r.SuggestedReorderQty
                });
            }
            return Json(new { success = true, rows });
        }

        // ─── Requisitions ────────────────────────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> ListRequisitions()
            => Json(new { success = true, rows = await _invService.GetRequisitionsAsync(CurrentTenantId, CurrentUserContext()) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateRequisition([FromBody] RequisitionCreateRequest req)
            => FromServiceResult(await _invService.CreateRequisitionAsync(CurrentTenantId, req, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveRejectRequisition(Guid id, bool approve, string? reason)
            => FromServiceResult(await _invService.ApproveRejectRequisitionAsync(CurrentTenantId, id, approve, null, reason, CurrentUserContext()));

        // ─── Procurement: PO, GRN & Vendor Payments ──────────────────────────
        [HttpGet]
        public async Task<IActionResult> ListPurchaseOrders()
            => Json(new { success = true, rows = await _invService.GetPurchaseOrdersAsync(CurrentTenantId) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreatePurchaseOrder([FromBody] PurchaseOrderCreateRequest req)
            => FromServiceResult(await _invService.CreatePurchaseOrderAsync(CurrentTenantId, req, CurrentUserContext()));

        [HttpGet]
        public async Task<IActionResult> ListGrns()
            => Json(new { success = true, rows = await _invService.GetGrnsAsync(CurrentTenantId) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReceiveGrn([FromBody] GrnCreateRequest req)
            => FromServiceResult(await _invService.ReceiveGrnAsync(CurrentTenantId, req, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RecordVendorPayment(Guid vendorId, Guid? grnId, decimal amount, string mode, string? reference, string? notes)
            => FromServiceResult(await _invService.RecordVendorPaymentAsync(CurrentTenantId, vendorId, grnId, amount, mode, reference, notes, CurrentUserContext()));

        // ─── Stock Issue, Transfer, Return, Audit & Write-Off ────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> IssueStock([FromBody] StockIssueRequest req)
            => FromServiceResult(await _invService.IssueStockAsync(CurrentTenantId, req, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> InitiateTransfer([FromBody] StockTransferRequest req)
            => FromServiceResult(await _invService.InitiateTransferAsync(CurrentTenantId, req, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReceiveTransfer(Guid id)
            => FromServiceResult(await _invService.ReceiveTransferAsync(CurrentTenantId, id, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ProcessReturn([FromBody] StockReturnRequest req)
            => FromServiceResult(await _invService.ProcessReturnAsync(CurrentTenantId, req, CurrentUserContext()));

        [HttpGet]
        public async Task<IActionResult> ListAudits()
            => Json(new { success = true, rows = await _invService.GetAuditsAsync(CurrentTenantId) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitAudit([FromBody] StockAuditRequest req)
            => FromServiceResult(await _invService.SubmitStockAuditAsync(CurrentTenantId, req, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveRejectAudit(Guid id, bool approve, string? reason)
            => FromServiceResult(await _invService.ApproveRejectAuditAsync(CurrentTenantId, id, approve, reason, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitWriteOff([FromBody] DamageWriteOffRequest req)
            => FromServiceResult(await _invService.SubmitWriteOffAsync(CurrentTenantId, req, CurrentUserContext()));

        // ─── Fixed Assets ────────────────────────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> ListAssets()
            => Json(new { success = true, rows = await _invService.GetFixedAssetsAsync(CurrentTenantId) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RegisterAsset([FromBody] FixedAssetDto asset)
            => FromServiceResult(await _invService.RegisterAssetAsync(CurrentTenantId, asset, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TransferMaintainAsset(Guid id, string actionType, string toCustodian, string toLocation, string? condition, string? remarks)
            => FromServiceResult(await _invService.TransferOrMaintainAssetAsync(CurrentTenantId, id, actionType, toCustodian, toLocation, condition, remarks, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DisposeAsset(Guid id, decimal disposalAmount, string remarks)
            => FromServiceResult(await _invService.DisposeAssetAsync(CurrentTenantId, id, disposalAmount, remarks, CurrentUserContext()));

        // ─── Saleable Items -> Fee Master Integration ────────────────────────
        [HttpGet]
        public async Task<IActionResult> ListSaleableSales()
            => Json(new { success = true, rows = await _invService.GetSaleableSalesAsync(CurrentTenantId) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SellSaleableItems([FromBody] SaleableSaleRequest req)
            => FromServiceResult(await _invService.SellSaleableItemsAsync(CurrentTenantId, req, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReturnSaleableSale(Guid id)
            => FromServiceResult(await _invService.ReturnSaleableSaleAsync(CurrentTenantId, id, CurrentUserContext()));
    }
}
