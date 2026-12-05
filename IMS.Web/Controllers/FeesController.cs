using System;
using System.Data.SqlClient;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using IMS.Models.Common;
using IMS.Models.ViewModels;
using IMS.Services.Interfaces;
using IMS.Helpers.Constants;
using IMS.Web.Authorization;
using IMS.Web.Extensions;

namespace IMS.Web.Controllers
{
    [Authorize]
    public class FeesController : Controller
    {
        private readonly IFeeService _feeService;
        private readonly ILogger<FeesController> _logger;

        public FeesController(IFeeService feeService, ILogger<FeesController> logger)
        {
            _feeService = feeService;
            _logger = logger;
        }

        private Guid CurrentTenantId
        {
            get
            {
                var raw = User.FindFirst("tenant_id")?.Value;
                if (Guid.TryParse(raw, out var id) && id != Guid.Empty)
                    return id;
                return IMS.Helpers.Constants.HardcodedMasterData.CurrentTenantId;
            }
        }

        private Guid CurrentUserId
        {
            get { var raw = User.FindFirst("sub")?.Value ?? User.FindFirst("user_id")?.Value; return Guid.TryParse(raw, out var id) ? id : Guid.Empty; }
        }

        // =========================================================================
        // Fee Structures
        // =========================================================================

        [Permission(Permissions.ViewFees)]
        public async Task<IActionResult> Index(string? searchTerm, Guid? academicYearId, int page = 1)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _feeService.GetFeeStructureListAsync(CurrentTenantId, searchTerm, academicYearId, page, 10);
            return View(vm);
        }

        [Permission(Permissions.AddFees)]
        public IActionResult Create()
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = new FeeStructureFormViewModel();
            _feeService.PopulateFeeStructureDropdowns(vm, CurrentTenantId);
            return View(vm);
        }

        [Permission(Permissions.UpdateFees)]
        public async Task<IActionResult> Edit(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _feeService.GetFeeStructureForEditAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [HttpPost][ValidateAntiForgeryToken]
        [Permission(Permissions.AddFees)]
        public async Task<IActionResult> AddFeeStructure(FeeStructureFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired.", 401);
            try
            {
                var result = await _feeService.CreateFeeStructureAsync(model, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message, result.Id)
                    : this.JsonAlertWarning(result.Message, result.Message?.Contains("already", StringComparison.OrdinalIgnoreCase) == true ? 409 : 422);
            }
            catch (SqlException ex) { _logger.LogError(ex, "SQL error creating fee structure"); return this.JsonFromSqlException(ex, "Fee Structure"); }
            catch (Exception ex) { _logger.LogError(ex, "Error creating fee structure"); return this.JsonAlertError(AlertMessages.Failed, 500); }
        }

        [HttpPost][ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateFees)]
        public async Task<IActionResult> EditFeeStructure(FeeStructureFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired.", 401);
            try
            {
                var result = await _feeService.UpdateFeeStructureAsync(model, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message, model.FS_Id)
                    : this.JsonAlertWarning(result.Message, result.Message?.Contains("already", StringComparison.OrdinalIgnoreCase) == true ? 409 : 422);
            }
            catch (SqlException ex) { _logger.LogError(ex, "SQL error updating fee structure"); return this.JsonFromSqlException(ex, "Fee Structure"); }
            catch (Exception ex) { _logger.LogError(ex, "Error updating fee structure"); return this.JsonAlertError(AlertMessages.Failed, 500); }
        }

        [HttpPost][ValidateAntiForgeryToken]
        [Permission(Permissions.DeleteFees)]
        public async Task<IActionResult> DeleteFeeStructure(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired.", 401);
            try
            {
                var result = await _feeService.DeleteFeeStructureAsync(id, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message, id)
                    : this.JsonAlertWarning(result.Message, 409);
            }
            catch (SqlException ex) { _logger.LogError(ex, "SQL error deleting fee structure"); return this.JsonFromSqlException(ex, "Fee Structure"); }
            catch (Exception ex) { _logger.LogError(ex, "Error deleting fee structure"); return this.JsonAlertError(AlertMessages.Failed, 500); }
        }

        // =========================================================================
        // Fee Invoices
        // =========================================================================

        [Permission(Permissions.ViewFees)]
        public async Task<IActionResult> Invoices(string? searchTerm, string? status, int page = 1)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _feeService.GetFeeInvoiceListAsync(CurrentTenantId, searchTerm, status, page, 10);
            return View(vm);
        }

        [Permission(Permissions.AddFees)]
        public IActionResult CreateInvoice()
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = new FeeInvoiceFormViewModel();
            _feeService.PopulateFeeInvoiceDropdowns(vm, CurrentTenantId);
            return View(vm);
        }

        [HttpPost][ValidateAntiForgeryToken]
        [Permission(Permissions.AddFees)]
        public async Task<IActionResult> AddInvoice(FeeInvoiceFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty) return Json(new { success = false, message = "Session expired." });
            try
            {
                var result = await _feeService.CreateFeeInvoiceAsync(model, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? AlertMessages.Created("Invoice"), result.Id)
                    : this.JsonAlertWarning(result.Message ?? "Unable to create invoice.", 422);
            }
            catch (SqlException ex) { _logger.LogError(ex, "SQL error creating invoice"); return this.JsonFromSqlException(ex, "Fee Invoice"); }
            catch (Exception ex) { _logger.LogError(ex, "Error creating invoice"); return this.JsonAlertError(AlertMessages.Failed, 500); }
        }

        [HttpPost][ValidateAntiForgeryToken]
        [Permission(Permissions.DeleteFees)]
        public async Task<IActionResult> DeleteInvoice(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired.", 401);
            try
            {
                var result = await _feeService.DeleteFeeInvoiceAsync(id, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? AlertMessages.Deleted("Invoice"), id)
                    : this.JsonAlertWarning(result.Message ?? "Invoice cannot be deleted.", 409);
            }
            catch (SqlException ex) { _logger.LogError(ex, "SQL error deleting invoice"); return this.JsonFromSqlException(ex, "Fee Invoice"); }
            catch (Exception ex) { _logger.LogError(ex, "Error deleting invoice"); return this.JsonAlertError(AlertMessages.Failed, 500); }
        }

        [HttpGet]
        [Permission(Permissions.ViewFees)]
        public async Task<IActionResult> GetStudentDueAmount(Guid studentId)
        {
            if (CurrentTenantId == Guid.Empty) return Json(new { success = false, dueAmount = 0 });
            var dueAmount = await _feeService.GetTotalDueByStudentAsync(studentId, CurrentTenantId);
            return Json(new { success = true, dueAmount });
        }

        // =========================================================================
        // Standard Payment Views
        // =========================================================================

        [Permission(Permissions.ViewFees)]
        public async Task<IActionResult> Payments(string? searchTerm, string? status, int page = 1)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _feeService.GetPaymentListAsync(CurrentTenantId, searchTerm, status, page, 10);
            return View(vm);
        }

        [Permission(Permissions.AddFees)]
        public IActionResult CreatePayment()
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = new PaymentFormViewModel();
            _feeService.PopulatePaymentDropdowns(vm, CurrentTenantId);
            return View(vm);
        }

        [HttpPost][ValidateAntiForgeryToken]
        [Permission(Permissions.AddFees)]
        public async Task<IActionResult> AddPayment(PaymentFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired.", 401);
            try
            {
                var result = await _feeService.CreatePaymentAsync(model, CurrentTenantId, CurrentUserId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? AlertMessages.Created("Payment"), result.Id)
                    : this.JsonAlertWarning(result.Message ?? "Unable to record payment.", 422);
            }
            catch (SqlException ex) { _logger.LogError(ex, "SQL error creating payment"); return this.JsonFromSqlException(ex, "Payment"); }
            catch (Exception ex) { _logger.LogError(ex, "Error creating payment"); return this.JsonAlertError(AlertMessages.Failed, 500); }
        }

        [HttpPost][ValidateAntiForgeryToken]
        [Permission(Permissions.DeleteFees)]
        public async Task<IActionResult> DeletePayment(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired.", 401);
            var result = await _feeService.DeletePaymentAsync(id, CurrentTenantId);
            return result.Success
                ? this.JsonAlertSuccess(result.Message ?? "Payment cancelled.", id)
                : this.JsonAlertWarning(result.Message ?? "Unable to cancel payment.", 409);
        }

        // =========================================================================
        // Point-of-Sale (POS) Fee Collection Counter
        // =========================================================================

        [HttpGet]
        [Permission(Permissions.AddFees)]
        public async Task<IActionResult> CollectFee(Guid? studentId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _feeService.GetFeeCollectDeskAsync(studentId, CurrentTenantId);
            return View(vm);
        }

        [HttpPost][ValidateAntiForgeryToken]
        [Permission(Permissions.AddFees)]
        public async Task<IActionResult> ProcessCollection(FeeCollectSubmissionModel model)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired.", 401);
            try
            {
                var result = await _feeService.ProcessFeeCollectionAsync(model, CurrentTenantId, CurrentUserId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? "Fee payment collected.", result.Id, new { paymentId = result.Id })
                    : this.JsonAlertWarning(result.Message ?? "Collection validation failed.", 422);
            }
            catch (SqlException ex) { _logger.LogError(ex, "SQL error processing fee collection"); return this.JsonFromSqlException(ex, "Payment"); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing fee collection");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        // =========================================================================
        // Official Printable Money Receipt (মানি রসিদ)
        // =========================================================================

        [HttpGet]
        [Permission(Permissions.ViewFees)]
        public async Task<IActionResult> Receipt(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            if (id == Guid.Empty) return BadRequest("Payment ID is required.");

            var vm = await _feeService.GetReceiptForPrintAsync(id, CurrentTenantId);
            if (vm == null) return NotFound("Receipt record not found.");

            return View(vm);
        }

        // =========================================================================
        // Student Fee Passbook / Ledger (খতিয়ান)
        // =========================================================================

        [HttpGet]
        [Permission(Permissions.ViewFees)]
        public async Task<IActionResult> StudentLedger(Guid studentId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            if (studentId == Guid.Empty) return BadRequest("Student ID is required.");

            var vm = await _feeService.GetStudentFeeLedgerAsync(studentId, CurrentTenantId);
            if (vm == null) return NotFound("Student financial records not found.");

            return View(vm);
        }

        // =========================================================================
        // Cashier Day-End Collection Scroll
        // =========================================================================

        [HttpGet]
        [Permission(Permissions.ViewFees)]
        public async Task<IActionResult> DailyScroll(DateTime? fromDate, DateTime? toDate, Guid? paymentMethodId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var start = fromDate ?? DateTime.Today;
            var end = toDate ?? DateTime.Today;

            var vm = await _feeService.GetDailyCollectionReportAsync(CurrentTenantId, start, end, paymentMethodId, null);
            return View(vm);
        }

        // =========================================================================
        // On-Demand Quick Charge & Scheduled Bulk Invoicing
        // =========================================================================

        [HttpPost][ValidateAntiForgeryToken]
        [Permission(Permissions.AddFees)]
        public async Task<IActionResult> AddQuickCharge(AdHocChargeFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired.", 401);
            try
            {
                var result = await _feeService.CreateAdHocChargeAsync(model, CurrentTenantId, CurrentUserId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? "Quick charge added.", result.Id, new { invoiceId = result.Id })
                    : this.JsonAlertWarning(result.Message ?? "Unable to add charge.", 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating quick charge");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpGet]
        [Permission(Permissions.AddFees)]
        public IActionResult GenerateBatchInvoices()
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = new BatchInvoiceGenerateViewModel();
            _feeService.PopulateBatchInvoiceDropdowns(vm, CurrentTenantId);
            return View(vm);
        }

        [HttpPost][ValidateAntiForgeryToken]
        [Permission(Permissions.AddFees)]
        public async Task<IActionResult> ProcessBatchInvoices(BatchInvoiceGenerateViewModel model)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired.", 401);
            try
            {
                var result = await _feeService.GenerateBatchInvoicesAsync(model, CurrentTenantId, CurrentUserId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? "Batch invoices generated.", null)
                    : this.JsonAlertWarning(result.Message ?? "Batch generation failed.", 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating batch invoices");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        // =========================================================================
        // Safe Reversal / Cancellation
        // =========================================================================

        [HttpPost][ValidateAntiForgeryToken]
        [Permission(Permissions.DeleteFees)]
        public async Task<IActionResult> CancelPayment(CancelPaymentViewModel model)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired.", 401);
            try
            {
                var result = await _feeService.CancelPaymentAsync(model.PaymentId, model.Reason, CurrentTenantId, CurrentUserId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? "Payment reversed.", model.PaymentId)
                    : this.JsonAlertWarning(result.Message ?? "Unable to reverse payment.", 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cancelling payment");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }
    }
}
