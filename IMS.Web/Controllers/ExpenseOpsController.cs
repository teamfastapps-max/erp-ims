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
    public class ExpenseOpsController : Controller
    {
        private readonly IExpenseOpsService _service;
        private readonly ILogger<ExpenseOpsController> _logger;

        public ExpenseOpsController(IExpenseOpsService service, ILogger<ExpenseOpsController> logger)
        {
            _service = service;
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

        internal static OpsUserContext BuildUserContext(System.Security.Claims.ClaimsPrincipal user, HttpContext httpContext)
        {
            var isAdmin = user.IsAcademicAdmin();
            var roleName = user?.FindFirst("custom_role_name")?.Value ?? string.Empty;
            var rolesClaim = user?.FindFirst("roles")?.Value ?? string.Empty;

            bool isStudentOrGuardian = !isAdmin && (
                user!.IsInRole("STUDENT") || user.IsInRole("GUARDIAN") ||
                roleName.Contains("Student", StringComparison.OrdinalIgnoreCase) ||
                roleName.Contains("Parent", StringComparison.OrdinalIgnoreCase) ||
                roleName.Contains("Guardian", StringComparison.OrdinalIgnoreCase));

            bool isTeacher = !isAdmin && !isStudentOrGuardian && (
                user!.IsInRole("TEACHER") ||
                roleName.Contains("Teacher", StringComparison.OrdinalIgnoreCase) ||
                rolesClaim.Contains("Teacher", StringComparison.OrdinalIgnoreCase));

            bool canApprove = isAdmin || (!isStudentOrGuardian && user!.HasEffectivePermission(Permissions.ExpenseOpsApprove, httpContext));
            bool isApprover = canApprove || roleName.Contains("Principal", StringComparison.OrdinalIgnoreCase) || roleName.Contains("Approver", StringComparison.OrdinalIgnoreCase);

            return new OpsUserContext
            {
                UserId = user.ResolveUserId(),
                UserName = user?.Identity?.Name ?? user?.FindFirst("preferred_username")?.Value ?? "User",
                IsAdmin = isAdmin,
                IsApprover = isApprover,
                CanExpenseCreate = isAdmin || (!isStudentOrGuardian && user!.HasEffectivePermission(Permissions.ExpenseOpsCreate, httpContext)),
                CanExpenseApprove = canApprove,
                CanExpensePay = isAdmin || (!isStudentOrGuardian && user!.HasEffectivePermission(Permissions.ExpenseOpsPay, httpContext)),
                CanPettyCash = isAdmin || (!isStudentOrGuardian && user!.HasEffectivePermission(Permissions.PettyCashManage, httpContext)),
                CanBudget = isAdmin || (!isStudentOrGuardian && user!.HasEffectivePermission(Permissions.BudgetManage, httpContext)),
                CanInventoryMaster = isAdmin || (!isStudentOrGuardian && user!.HasEffectivePermission(Permissions.InventoryMasterManage, httpContext)),
                CanRequisition = isAdmin || (!isStudentOrGuardian && user!.HasEffectivePermission(Permissions.InventoryRequisition, httpContext)),
                CanPurchase = isAdmin || (!isStudentOrGuardian && user!.HasEffectivePermission(Permissions.InventoryPurchase, httpContext)),
                CanIssue = isAdmin || (!isStudentOrGuardian && user!.HasEffectivePermission(Permissions.InventoryIssue, httpContext)),
                CanAdjust = isAdmin || (!isStudentOrGuardian && user!.HasEffectivePermission(Permissions.InventoryAdjust, httpContext)),
                CanAsset = isAdmin || (!isStudentOrGuardian && user!.HasEffectivePermission(Permissions.AssetManage, httpContext)),
                CanSale = isAdmin || (!isStudentOrGuardian && user!.HasEffectivePermission(Permissions.InventorySale, httpContext)),
                CanReports = isAdmin || (!isStudentOrGuardian && user!.HasEffectivePermission(Permissions.ExpenseInventoryReports, httpContext)),
                IsTeacherOnly = isTeacher && !canApprove,
                IsStudentOrGuardian = isStudentOrGuardian
            };
        }

        private OpsUserContext CurrentUserContext() => BuildUserContext(User, HttpContext);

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
            if (ctx.IsStudentOrGuardian || (!ctx.IsAdmin && !ctx.CanExpenseCreate && !ctx.CanExpenseApprove && !ctx.CanExpensePay && !ctx.CanReports))
                return ForbiddenResponse("You do not have permission to access Expense Management.");

            var vm = await _service.GetWorkspaceAsync(CurrentTenantId, ctx, sessionId);
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> BudgetsAndPettyCash(Guid? sessionId = null)
        {
            var ctx = CurrentUserContext();
            if (ctx.IsStudentOrGuardian || (!ctx.IsAdmin && !ctx.CanBudget && !ctx.CanPettyCash && !ctx.CanExpensePay && !ctx.CanExpenseCreate))
                return ForbiddenResponse("You do not have permission to access Budgets & Petty Cash.");

            var vm = await _service.GetWorkspaceAsync(CurrentTenantId, ctx, sessionId);
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Reports(Guid? sessionId = null)
        {
            var ctx = CurrentUserContext();
            if (ctx.IsStudentOrGuardian || (!ctx.IsAdmin && !ctx.CanReports && !ctx.CanExpensePay && !ctx.CanExpenseApprove))
                return ForbiddenResponse("You do not have permission to view Financial & Inventory Reports.");

            var vm = await _service.GetWorkspaceAsync(CurrentTenantId, ctx, sessionId);
            return View(vm);
        }

        // ─── Expense Entries & Approvals API ─────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> ListExpenses(string? status = null, Guid? categoryId = null, Guid? departmentId = null, Guid? vendorId = null, DateTime? fromDate = null, DateTime? toDate = null, string? search = null)
        {
            var ctx = CurrentUserContext();
            if (ctx.IsStudentOrGuardian) return this.JsonAlertError("Forbidden.", StatusCodes.Status403Forbidden);
            var rows = await _service.GetExpensesAsync(CurrentTenantId, status, categoryId, departmentId, vendorId, fromDate, toDate, search);
            return Json(new { success = true, rows });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveExpense([FromBody] ExpenseEntryRequest req)
        {
            if (req == null) return this.JsonAlertWarning("Invalid expense payload.", StatusCodes.Status400BadRequest);
            var res = await _service.SaveOrSubmitExpenseAsync(CurrentTenantId, req, CurrentUserContext());
            return FromServiceResult(res);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveExpense(Guid id)
            => FromServiceResult(await _service.ApproveExpenseAsync(CurrentTenantId, id, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectExpense(Guid id, string reason)
            => FromServiceResult(await _service.RejectExpenseAsync(CurrentTenantId, id, reason, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkPaid(Guid id, string? paymentRef)
            => FromServiceResult(await _service.MarkExpensePaidAsync(CurrentTenantId, id, paymentRef, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReverseOrCancel(Guid id, string reason)
            => FromServiceResult(await _service.CancelOrReverseExpenseAsync(CurrentTenantId, id, reason, CurrentUserContext()));

        // ─── Attachments ─────────────────────────────────────────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadAttachment(Guid expenseId, IFormFile file)
        {
            if (file == null) return this.JsonAlertWarning("Please choose a file.", StatusCodes.Status400BadRequest);
            await using var stream = file.OpenReadStream();
            var res = await _service.UploadAttachmentAsync(CurrentTenantId, expenseId, file.FileName, file.ContentType, stream, file.Length, CurrentUserContext());
            return FromServiceResult(res);
        }

        [HttpGet]
        public async Task<IActionResult> ListAttachments(Guid expenseId)
        {
            var ctx = CurrentUserContext();
            if (ctx.IsStudentOrGuardian) return this.JsonAlertError("Forbidden.", StatusCodes.Status403Forbidden);
            var list = await _service.GetAttachmentsAsync(CurrentTenantId, expenseId);
            var rows = new List<object>();
            foreach (var a in list)
            {
                rows.Add(new
                {
                    id = a.EXPA_Id,
                    fileName = a.EXPA_FileName,
                    size = a.EXPA_FileSize,
                    uploadedAt = a.EXPA_UploadedAt,
                    downloadUrl = _service.GenerateSignedAttachmentUrl(CurrentTenantId, a.EXPA_Id)
                });
            }
            return Json(new { success = true, rows });
        }

        [HttpGet]
        public async Task<IActionResult> DownloadAttachment(string token)
        {
            var ctx = CurrentUserContext();
            if (ctx.IsStudentOrGuardian) return Forbid();
            if (string.IsNullOrWhiteSpace(token)) return BadRequest("Token missing.");

            var (ok, error, bytes, contentType, fileName) = await _service.DownloadAttachmentByTokenAsync(token);
            if (!ok) return NotFound(error);
            return File(bytes, contentType, fileName);
        }

        // ─── Masters: Categories & Vendors ───────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> ListCategories(bool activeOnly = false)
            => Json(new { success = true, rows = await _service.GetExpenseCategoriesAsync(CurrentTenantId, activeOnly) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveCategory([FromBody] ExpenseCategoryExtended cat)
            => FromServiceResult(await _service.SaveExpenseCategoryAsync(CurrentTenantId, cat, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteCategory(Guid id)
            => FromServiceResult(await _service.DeleteExpenseCategoryAsync(CurrentTenantId, id, CurrentUserContext()));

        [HttpGet]
        public async Task<IActionResult> ListVendors(bool activeOnly = false)
            => Json(new { success = true, rows = await _service.GetVendorsAsync(CurrentTenantId, activeOnly) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveVendor([FromBody] VendorExtended vendor)
            => FromServiceResult(await _service.SaveVendorAsync(CurrentTenantId, vendor, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteVendor(Guid id)
            => FromServiceResult(await _service.DeleteVendorAsync(CurrentTenantId, id, CurrentUserContext()));

        // ─── Budgets, Petty Cash, Recurring & Reimbursements ─────────────────
        [HttpGet]
        public async Task<IActionResult> ListBudgets(Guid? academicYearId = null)
            => Json(new { success = true, rows = await _service.GetBudgetsAsync(CurrentTenantId, academicYearId) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveBudget([FromBody] BudgetHeadDto budget)
            => FromServiceResult(await _service.SaveBudgetAsync(CurrentTenantId, budget, CurrentUserContext()));

        [HttpGet]
        public async Task<IActionResult> ListPettyCash()
            => Json(new { success = true, rows = await _service.GetPettyCashAccountsAsync(CurrentTenantId) });

        [HttpGet]
        public async Task<IActionResult> ListPettyCashTxns(Guid accountId)
            => Json(new { success = true, rows = await _service.GetPettyCashTransactionsAsync(CurrentTenantId, accountId) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TransactPettyCash(Guid accountId, string txnType, decimal amount, string description, string? reference, DateTime? date)
            => FromServiceResult(await _service.TransactPettyCashAsync(CurrentTenantId, accountId, txnType, amount, description, reference, date ?? DateTime.UtcNow.Date, CurrentUserContext()));

        [HttpGet]
        public async Task<IActionResult> ListRecurring()
            => Json(new { success = true, rows = await _service.GetRecurringExpensesAsync(CurrentTenantId) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveRecurring([FromBody] RecurringExpenseDto req)
            => FromServiceResult(await _service.SaveRecurringExpenseAsync(CurrentTenantId, req, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GenerateDueDrafts()
            => FromServiceResult(await _service.ProcessDueRecurringDraftsAsync(CurrentTenantId, CurrentUserContext()));

        [HttpGet]
        public async Task<IActionResult> ListReimbursements()
            => Json(new { success = true, rows = await _service.GetReimbursementsAsync(CurrentTenantId, CurrentUserContext()) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateReimbursement([FromBody] StaffReimbursementDto req)
            => FromServiceResult(await _service.CreateReimbursementAsync(CurrentTenantId, req, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveRejectReimbursement(Guid id, bool approve, string? reason)
            => FromServiceResult(await _service.ApproveRejectReimbursementAsync(CurrentTenantId, id, approve, reason, CurrentUserContext()));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SettleReimbursement(Guid id, string settlementRef)
            => FromServiceResult(await _service.SettleReimbursementAsync(CurrentTenantId, id, settlementRef, CurrentUserContext()));

        // ─── Reports & Exports ───────────────────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> ReportData(DateTime? fromDate = null, DateTime? toDate = null, Guid? academicYearId = null)
        {
            var ctx = CurrentUserContext();
            if (ctx.IsStudentOrGuardian || (!ctx.IsAdmin && !ctx.CanReports && !ctx.CanExpensePay && !ctx.CanExpenseApprove))
                return this.JsonAlertError("Forbidden.", StatusCodes.Status403Forbidden);

            var from = fromDate ?? new DateTime(DateTime.UtcNow.Year, 1, 1);
            var to = toDate ?? DateTime.UtcNow.Date;
            var bundle = await _service.GetReportBundleAsync(CurrentTenantId, from, to, academicYearId);
            return Json(new { success = true, bundle });
        }

        [HttpGet]
        public async Task<IActionResult> ExportExcel(DateTime? fromDate = null, DateTime? toDate = null, Guid? academicYearId = null)
        {
            var ctx = CurrentUserContext();
            if (ctx.IsStudentOrGuardian || (!ctx.IsAdmin && !ctx.CanReports && !ctx.CanExpensePay && !ctx.CanExpenseApprove))
                return ForbiddenResponse("Permission denied.");

            var from = fromDate ?? new DateTime(DateTime.UtcNow.Year, 1, 1);
            var to = toDate ?? DateTime.UtcNow.Date;
            var (bytes, name, mime) = await _service.ExportReportExcelAsync(CurrentTenantId, from, to, academicYearId);
            return File(bytes, mime, name);
        }

        [HttpGet]
        public async Task<IActionResult> ExportPdf(DateTime? fromDate = null, DateTime? toDate = null, Guid? academicYearId = null)
        {
            var ctx = CurrentUserContext();
            if (ctx.IsStudentOrGuardian || (!ctx.IsAdmin && !ctx.CanReports && !ctx.CanExpensePay && !ctx.CanExpenseApprove))
                return ForbiddenResponse("Permission denied.");

            var from = fromDate ?? new DateTime(DateTime.UtcNow.Year, 1, 1);
            var to = toDate ?? DateTime.UtcNow.Date;
            var (bytes, name, mime) = await _service.ExportReportPdfAsync(CurrentTenantId, from, to, academicYearId);
            return File(bytes, mime, name);
        }
    }
}
