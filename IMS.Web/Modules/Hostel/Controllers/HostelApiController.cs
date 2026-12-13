using System;
using System.IO;
using System.Threading.Tasks;
using IMS.Helpers.Constants;
using IMS.Models.Modules.Hostel;
using IMS.Services.Modules.Hostel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Modules.Hostel.Controllers
{
    [Authorize(AuthenticationSchemes = "Cookies,StudentPortalAuth")]
    [ApiController]
    [Route("api/hostel")]
    public class HostelApiController : ControllerBase
    {
        private readonly IHostelService _service;
        public HostelApiController(IHostelService service) => _service = service;

        private Guid CurrentTenantId
        {
            get
            {
                var raw = User?.FindFirst("tenant_id")?.Value ?? User?.FindFirst("TenantId")?.Value;
                return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : HardcodedMasterData.CurrentTenantId;
            }
        }

        private Task<HostelUserContext> CurrentCtxAsync() => HostelPageController.BuildContextAsync(User, HttpContext, _service, CurrentTenantId);

        private IActionResult ToHttp(HostelActionResult res)
            => StatusCode(res.StatusCode, new
            {
                success = res.Success,
                status = res.Success ? "success" : (res.IsWarning ? "warning" : "error"),
                message = res.Message,
                id = res.Id,
                code = res.Code,
                data = res.Data
            });

        // ─── Dashboard & Settings ────────────────────────────────────────────
        [HttpGet("dashboard")]
        public async Task<IActionResult> Dashboard()
            => ToHttp(await _service.GetDashboardAsync(CurrentTenantId, await CurrentCtxAsync()));

        [HttpGet("settings")]
        public async Task<IActionResult> GetSettings()
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanReadDirectory) return StatusCode(403, new { success = false, status = "error", message = "Forbidden." });
            return Ok(new { success = true, data = await _service.GetSettingsAsync(CurrentTenantId) });
        }

        [HttpPost("settings")]
        public async Task<IActionResult> SaveSettings([FromBody] HostelSettings settings)
            => ToHttp(await _service.SaveSettingsAsync(CurrentTenantId, settings, await CurrentCtxAsync()));

        // ─── Blocks, Rooms & Beds ────────────────────────────────────────────
        [HttpGet("blocks")]
        public async Task<IActionResult> GetBlocks()
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanReadDirectory) return StatusCode(403, new { success = false, status = "error", message = "Forbidden." });
            return Ok(new { success = true, items = await _service.GetBlocksAsync(CurrentTenantId) });
        }

        [HttpPost("blocks")]
        public async Task<IActionResult> SaveBlock([FromBody] HostelBlock block)
            => ToHttp(await _service.SaveBlockAsync(CurrentTenantId, block, await CurrentCtxAsync()));

        [HttpDelete("blocks/{id:guid}")]
        public async Task<IActionResult> DeleteBlock(Guid id)
            => ToHttp(await _service.DeleteBlockAsync(CurrentTenantId, id, await CurrentCtxAsync()));

        [HttpGet("rooms")]
        public async Task<IActionResult> GetRooms(Guid? blockId = null, string? type = null, string? status = null, [FromQuery] HostelPagedQuery query = null!)
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanReadDirectory) return StatusCode(403, new { success = false, status = "error", message = "Forbidden." });
            return Ok(new { success = true, data = await _service.GetRoomsAsync(CurrentTenantId, blockId, type, status, query ?? new()) });
        }

        [HttpPost("rooms")]
        public async Task<IActionResult> SaveRoom([FromBody] HostelRoom room)
            => ToHttp(await _service.SaveRoomAsync(CurrentTenantId, room, await CurrentCtxAsync()));

        [HttpGet("beds/available")]
        public async Task<IActionResult> GetAvailableBeds(Guid? blockId = null, string? roomType = null)
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanManageOperations) return StatusCode(403, new { success = false, status = "error", message = "Forbidden." });
            return Ok(new { success = true, items = await _service.GetAvailableBedsAsync(CurrentTenantId, blockId, roomType) });
        }

        [HttpPatch("beds/{id:guid}/status")]
        public async Task<IActionResult> UpdateBedStatus(Guid id, [FromQuery] string status)
            => ToHttp(await _service.UpdateBedStatusAsync(CurrentTenantId, id, status, await CurrentCtxAsync()));

        // ─── Fee Plans ───────────────────────────────────────────────────────
        [HttpGet("fee-plans")]
        public async Task<IActionResult> GetFeePlans(bool activeOnly = false)
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanReadDirectory) return StatusCode(403, new { success = false, status = "error", message = "Forbidden." });
            return Ok(new { success = true, items = await _service.GetFeePlansAsync(CurrentTenantId, activeOnly) });
        }

        [HttpPost("fee-plans")]
        public async Task<IActionResult> SaveFeePlan([FromBody] HostelFeePlan plan)
            => ToHttp(await _service.SaveFeePlanAsync(CurrentTenantId, plan, await CurrentCtxAsync()));

        // ─── Public Apply & Admin Applications ───────────────────────────────
        [AllowAnonymous]
        [HttpPost("applications")]
        public async Task<IActionResult> SubmitApplication([FromForm] HostelApplicationInput input, IFormFile? idProofFile = null)
        {
            Stream? stream = null;
            try
            {
                if (idProofFile != null && idProofFile.Length > 0) stream = idProofFile.OpenReadStream();
                return ToHttp(await _service.SubmitPublicApplicationAsync(
                    HardcodedMasterData.CurrentTenantId, input, stream, idProofFile?.FileName, idProofFile?.Length ?? 0));
            }
            finally
            {
                if (stream != null) await stream.DisposeAsync();
            }
        }

        [AllowAnonymous]
        [HttpPost("applications/json")]
        public async Task<IActionResult> SubmitApplicationJson([FromBody] HostelApplicationInput input)
            => ToHttp(await _service.SubmitPublicApplicationAsync(HardcodedMasterData.CurrentTenantId, input));

        [HttpGet("applications")]
        public async Task<IActionResult> GetApplications(string? status = null, string? roomType = null, DateTime? fromDate = null, DateTime? toDate = null, [FromQuery] HostelPagedQuery query = null!)
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanManageOperations) return StatusCode(403, new { success = false, status = "error", message = "Forbidden." });
            return Ok(new { success = true, data = await _service.GetApplicationsAsync(CurrentTenantId, status, roomType, fromDate, toDate, query ?? new(), ctx) });
        }

        [HttpPost("applications/{id:guid}/admit")]
        public async Task<IActionResult> AdmitApplication(Guid id, [FromBody] AdmitApplicationRequest req)
            => ToHttp(await _service.AdmitApplicationAsync(CurrentTenantId, id, req, await CurrentCtxAsync()));

        [HttpPost("applications/{id:guid}/reject")]
        public async Task<IActionResult> RejectApplication(Guid id, [FromBody] RejectApplicationRequest req)
            => ToHttp(await _service.RejectApplicationAsync(CurrentTenantId, id, req?.Remarks ?? string.Empty, await CurrentCtxAsync()));

        // ─── Students & Checkout ─────────────────────────────────────────────
        [HttpGet("students")]
        public async Task<IActionResult> GetStudents(string? status = null, [FromQuery] HostelPagedQuery query = null!)
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanReadDirectory && !ctx.IsStudent) return StatusCode(403, new { success = false, status = "error", message = "Forbidden." });
            return Ok(new { success = true, data = await _service.GetStudentsAsync(CurrentTenantId, status, query ?? new(), ctx) });
        }

        [HttpGet("students/{id:guid}")]
        public async Task<IActionResult> GetStudentProfile(Guid id)
            => ToHttp(await _service.GetStudentProfileAsync(CurrentTenantId, id, await CurrentCtxAsync()));

        [HttpPost("students/{id:guid}/checkout")]
        public async Task<IActionResult> CheckoutStudent(Guid id, [FromBody] HostelCheckoutRequest req)
            => ToHttp(await _service.CheckoutStudentAsync(CurrentTenantId, id, req ?? new(), await CurrentCtxAsync()));

        // ─── Invoices, Payments, Adjustments, Monthly Billing & PDF ──────────
        [HttpGet("invoices")]
        public async Task<IActionResult> GetInvoices(Guid? studentId = null, string? status = null, [FromQuery] HostelPagedQuery query = null!)
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanManageFinance && !ctx.IsStudent) return StatusCode(403, new { success = false, status = "error", message = "Forbidden." });
            return Ok(new { success = true, data = await _service.GetInvoicesAsync(CurrentTenantId, studentId, status, query ?? new(), ctx) });
        }

        [HttpGet("invoices/{id:guid}")]
        public async Task<IActionResult> GetInvoiceDetails(Guid id)
            => ToHttp(await _service.GetInvoiceDetailsAsync(CurrentTenantId, id, await CurrentCtxAsync()));

        [HttpPost("invoices/{id:guid}/payments")]
        public async Task<IActionResult> RecordPayment(Guid id, [FromBody] RecordHostelPaymentRequest req)
            => ToHttp(await _service.RecordPaymentAsync(CurrentTenantId, id, req, await CurrentCtxAsync()));

        [HttpPost("invoices/{id:guid}/adjust")]
        public async Task<IActionResult> AdjustInvoice(Guid id, [FromBody] InvoiceAdjustmentRequest req)
            => ToHttp(await _service.ApplyInvoiceAdjustmentAsync(CurrentTenantId, id, req, await CurrentCtxAsync()));

        [HttpPost("invoices/run-monthly")]
        public async Task<IActionResult> RunMonthlyBilling([FromQuery] string? billingMonth = null)
            => ToHttp(await _service.RunMonthlyBillingAsync(CurrentTenantId, billingMonth ?? DateTime.UtcNow.ToString("yyyy-MM"), await CurrentCtxAsync()));

        [HttpGet("invoices/{id:guid}/pdf")]
        public async Task<IActionResult> DownloadInvoicePdf(Guid id)
        {
            var (ok, err, bytes, name) = await _service.ExportInvoicePdfAsync(CurrentTenantId, id, await CurrentCtxAsync());
            if (!ok) return StatusCode(err.Contains("Forbidden", StringComparison.OrdinalIgnoreCase) ? 403 : 404, new { success = false, message = err });
            return File(bytes, "application/pdf", name);
        }

        // ─── Expenses ────────────────────────────────────────────────────────
        [HttpGet("expenses")]
        public async Task<IActionResult> GetExpenses(Guid? studentId = null, bool? billed = null, [FromQuery] HostelPagedQuery query = null!)
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanManageFinance && !ctx.IsStudent) return StatusCode(403, new { success = false, status = "error", message = "Forbidden." });
            return Ok(new { success = true, data = await _service.GetExpensesAsync(CurrentTenantId, studentId, billed, query ?? new(), ctx) });
        }

        [HttpPost("expenses")]
        public async Task<IActionResult> AddExpense([FromBody] HostelExpense expense)
            => ToHttp(await _service.AddExpenseAsync(CurrentTenantId, expense, await CurrentCtxAsync()));

        // ─── Reports & CSV Exports ───────────────────────────────────────────
        [HttpGet("reports/dues")]
        public async Task<IActionResult> GetDuesReport()
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanManageFinance) return StatusCode(403, new { success = false, message = "Forbidden." });
            return Ok(new { success = true, items = await _service.GetDuesReportAsync(CurrentTenantId, ctx) });
        }

        [HttpGet("reports/collections")]
        public async Task<IActionResult> GetCollectionReport(DateTime? fromDate = null, DateTime? toDate = null)
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanManageFinance) return StatusCode(403, new { success = false, message = "Forbidden." });
            var from = fromDate ?? new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
            var to = toDate ?? DateTime.UtcNow.Date;
            return Ok(new { success = true, items = await _service.GetCollectionReportAsync(CurrentTenantId, from, to, ctx) });
        }

        [HttpGet("reports/export")]
        public async Task<IActionResult> ExportCsv(string type = "dues", DateTime? fromDate = null, DateTime? toDate = null)
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanManageFinance) return StatusCode(403, new { success = false, message = "Forbidden." });
            var (bytes, fileName) = await _service.ExportReportCsvAsync(CurrentTenantId, type, fromDate, toDate, ctx);
            return File(bytes, "text/csv", fileName);
        }
    }
}
