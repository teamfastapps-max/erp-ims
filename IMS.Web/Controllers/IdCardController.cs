using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IMS.Helpers.Constants;
using IMS.Models.IdCard;
using IMS.Services.Interfaces;
using IMS.Web.Authorization;
using IMS.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace IMS.Web.Controllers
{
    [Authorize]
    public class IdCardController : Controller
    {
        private readonly IIdCardService _service;
        private readonly IMemoryCache _cache;
        private readonly ILogger<IdCardController> _logger;

        public IdCardController(
            IIdCardService service,
            IMemoryCache cache,
            ILogger<IdCardController> logger)
        {
            _service = service;
            _cache = cache;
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

        private string VerifyBaseUrl => $"{Request.Scheme}://{Request.Host}/IdCard/Verify";

        private async Task<IdCardUserContext> GetUserContextAsync()
        {
            var isAdmin = User.IsAcademicAdmin();
            var roleName = User?.FindFirst("custom_role_name")?.Value ?? string.Empty;
            var rolesClaim = User?.FindFirst("roles")?.Value ?? string.Empty;

            bool isStudentOrGuardian = !isAdmin && (
                User.IsInRole("STUDENT")
                || User.IsInRole("GUARDIAN")
                || roleName.Contains("Student", StringComparison.OrdinalIgnoreCase)
                || roleName.Contains("Parent", StringComparison.OrdinalIgnoreCase)
                || roleName.Contains("Guardian", StringComparison.OrdinalIgnoreCase));

            bool isTeacher = !isAdmin && !isStudentOrGuardian && (
                User.IsInRole("TEACHER")
                || roleName.Contains("Teacher", StringComparison.OrdinalIgnoreCase)
                || rolesClaim.Contains("Teacher", StringComparison.OrdinalIgnoreCase));

            return await _service.BuildUserContextAsync(
                CurrentTenantId,
                User.ResolveUserId(),
                User?.Identity?.Name,
                isAdmin,
                User.HasEffectivePermission(Permissions.ManageIdCardTemplates, HttpContext),
                User.HasEffectivePermission(Permissions.PrintIdCards, HttpContext),
                User.HasEffectivePermission(Permissions.ReprintIdCards, HttpContext),
                User.HasEffectivePermission(Permissions.ViewIdCardHistory, HttpContext),
                isTeacher,
                isStudentOrGuardian);
        }

        private IActionResult ForbiddenResponse(string message)
        {
            if (ControllerAlertExtensions.IsAjaxOrJsonRequest(Request))
                return this.JsonAlertError(message, StatusCodes.Status403Forbidden);

            Response.StatusCode = StatusCodes.Status403Forbidden;
            this.SetFlashAlert("error", message, "Access Denied");
            return View("~/Views/Home/AccessDenied.cshtml");
        }

        // ─── 1. Bulk Selection & Print Screen ─────────────────────────────
        [HttpGet]
        public async Task<IActionResult> Index(string cardType = "STUDENT", Guid? sessionId = null)
        {
            var userCtx = await GetUserContextAsync();
            if (userCtx.IsStudentOrGuardian ||
                (!userCtx.IsAdmin && !userCtx.CanPrint && (!userCtx.IsTeacher || userCtx.AssignedClassTeacherBatchIds.Count == 0)))
            {
                return ForbiddenResponse("You do not have permission to access Bulk ID Card Print.");
            }

            var vm = await _service.GetIndexPageModelAsync(CurrentTenantId, cardType, userCtx, sessionId);
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> SearchPeople([FromQuery] IdCardSelectionFilter filter)
        {
            var userCtx = await GetUserContextAsync();
            var (allowed, msg, rows) = await _service.SearchPeopleAsync(CurrentTenantId, filter ?? new(), userCtx);
            if (!allowed)
                return this.JsonAlertError(msg, StatusCodes.Status403Forbidden);

            return Json(new { success = true, rows, count = rows.Count });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GenerateBatch([FromBody] IdCardBatchGenerateRequest request)
        {
            if (request == null)
                return this.JsonAlertWarning("Invalid request payload.", StatusCodes.Status400BadRequest);

            var userCtx = await GetUserContextAsync();
            var result = await _service.GenerateBatchAsync(CurrentTenantId, request, userCtx, VerifyBaseUrl);

            if (result.RequiresConfirmation)
            {
                return Json(new
                {
                    success = false,
                    requiresConfirmation = true,
                    alertType = result.AlertType,
                    message = result.Message,
                    missingPhotoCount = result.MissingPhotoCount,
                    reprintCount = result.ReprintCount
                });
            }

            if (!result.Success)
            {
                Response.StatusCode = result.StatusCode;
                return result.StatusCode == StatusCodes.Status403Forbidden || result.StatusCode >= 500
                    ? this.JsonAlertError(result.Message, result.StatusCode)
                    : this.JsonAlertWarning(result.Message, result.StatusCode);
            }

            Response.StatusCode = result.StatusCode;
            return Json(new
            {
                success = true,
                alertType = result.AlertType,
                message = result.Message,
                batchId = result.BatchId,
                batchCode = result.BatchCode,
                isQueued = result.IsQueued,
                generatedCount = result.GeneratedCount,
                skippedCount = result.SkippedCount,
                reprintFeeInvoicesCreated = result.ReprintFeeInvoicesCreated,
                downloadUrl = result.DownloadTokenUrl
            });
        }

        [HttpGet]
        public async Task<IActionResult> PreviewSelected([FromQuery] string cardType, [FromQuery] Guid templateId, [FromQuery] Guid? academicYearId, [FromQuery] string ids, [FromQuery] string sideMode = "both", [FromQuery] string paperLayout = "SINGLE_CR80", [FromQuery] bool cropMarks = true)
        {
            var userCtx = await GetUserContextAsync();
            if (userCtx.IsStudentOrGuardian ||
                (!userCtx.IsAdmin && !userCtx.CanPrint && (!userCtx.IsTeacher || userCtx.AssignedClassTeacherBatchIds.Count == 0)))
            {
                return ForbiddenResponse("You do not have permission to preview ID cards.");
            }

            var parsedIds = (ids ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty)
                .Where(g => g != Guid.Empty)
                .Distinct()
                .Take(10)
                .ToList();

            if (parsedIds.Count == 0) return BadRequest("Select at least one person to preview.");

            var (allowed, msg, bytes) = await _service.PreviewSelectedAsync(
                CurrentTenantId, cardType, templateId, academicYearId, parsedIds, sideMode, paperLayout, cropMarks, userCtx, VerifyBaseUrl);
            if (!allowed) return ForbiddenResponse(msg);
            if (bytes == null) return NotFound(string.IsNullOrWhiteSpace(msg) ? "No records available for preview." : msg);

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(bytes, "application/pdf");
        }

        [HttpGet]
        public async Task<IActionResult> BatchStatus(Guid batchId)
        {
            var userCtx = await GetUserContextAsync();
            if (userCtx.IsStudentOrGuardian ||
                (!userCtx.IsAdmin && !userCtx.CanPrint && !userCtx.CanViewHistory &&
                 (!userCtx.IsTeacher || userCtx.AssignedClassTeacherBatchIds.Count == 0)))
            {
                return this.JsonAlertError("Forbidden", StatusCodes.Status403Forbidden);
            }

            var log = await _service.GetBatchStatusAsync(CurrentTenantId, batchId);
            if (log == null)
                return this.JsonAlertError("Batch not found.", StatusCodes.Status404NotFound);

            string? dlUrl = (log.ICPL_Status == "Completed" || log.ICPL_Status == "Printed")
                ? await _service.CreateDownloadTokenUrlAsync(CurrentTenantId, batchId)
                : null;

            return Json(new
            {
                success = true,
                batchId = log.ICPL_Id,
                batchCode = log.ICPL_BatchCode,
                status = log.ICPL_Status,
                requestedCount = log.ICPL_RequestedCount,
                processedCount = log.ICPL_ProcessedCount,
                skippedCount = log.ICPL_SkippedCount,
                errorMessage = log.ICPL_ErrorMessage,
                downloadUrl = dlUrl
            });
        }

        [HttpGet]
        public async Task<IActionResult> DownloadBatch(Guid batchId, string token)
        {
            var userCtx = await GetUserContextAsync();
            if (userCtx.IsStudentOrGuardian ||
                (!userCtx.IsAdmin && !userCtx.CanPrint && !userCtx.CanViewHistory &&
                 (!userCtx.IsTeacher || userCtx.AssignedClassTeacherBatchIds.Count == 0)))
            {
                return ForbiddenResponse("You do not have permission to download ID card batches.");
            }

            var resolved = await _service.ResolveAuthorizedDownloadAsync(CurrentTenantId, batchId, token);
            if (!resolved.Allowed || string.IsNullOrEmpty(resolved.FullPath))
            {
                this.SetFlashAlert("error", resolved.Message);
                return RedirectToAction(nameof(History));
            }

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return PhysicalFile(resolved.FullPath, resolved.MimeType!, resolved.FileName);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkPrinted(Guid batchId)
        {
            var userCtx = await GetUserContextAsync();
            var (ok, msg) = await _service.MarkBatchPrintedAsync(CurrentTenantId, batchId, userCtx);
            if (!ok) return this.JsonAlertError(msg, msg.Contains("permission", StringComparison.OrdinalIgnoreCase) ? 403 : 400);
            return this.JsonAlertSuccess(msg);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelCard(Guid printId, string reason)
        {
            var userCtx = await GetUserContextAsync();
            var (ok, msg) = await _service.CancelCardAsync(CurrentTenantId, printId, reason, userCtx);
            if (!ok) return this.JsonAlertError(msg, msg.Contains("permission", StringComparison.OrdinalIgnoreCase) ? 403 : 400);
            return this.JsonAlertSuccess(msg);
        }

        // ─── 2. Template Manager ──────────────────────────────────────────
        [HttpGet]
        [Permission(Permissions.ManageIdCardTemplates)]
        public async Task<IActionResult> Templates(string cardType = "STUDENT")
        {
            var templates = await _service.GetTemplatesAsync(CurrentTenantId, null, false);
            var portalEnabled = await _service.IsStudentPortalDownloadEnabledAsync(CurrentTenantId);
            var school = await _service.GetSchoolProfileAsync(CurrentTenantId);
            ViewBag.CardTypeFilter = cardType;
            ViewBag.StudentPortalEnabled = portalEnabled;
            ViewBag.SchoolName = string.IsNullOrWhiteSpace(school?.SchoolName) ? "INSTITUTE OF EDUCATION" : school.SchoolName.ToUpperInvariant();
            return View(templates);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageIdCardTemplates)]
        public async Task<IActionResult> SaveTemplate([FromBody] IdCardTemplateSaveRequest request)
        {
            if (request == null) return this.JsonAlertWarning("Invalid template payload.");
            var (ok, msg, id) = await _service.SaveTemplateAsync(CurrentTenantId, request, User.ResolveUserId());
            if (!ok) return this.JsonAlertWarning(msg, StatusCodes.Status422UnprocessableEntity);
            return this.JsonAlertSuccess(msg, id);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageIdCardTemplates)]
        public async Task<IActionResult> CloneTemplate(Guid id)
        {
            var (ok, msg, newId) = await _service.CloneTemplateAsync(CurrentTenantId, id, User.ResolveUserId());
            if (!ok) return this.JsonAlertWarning(msg);
            return this.JsonAlertSuccess(msg, newId);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageIdCardTemplates)]
        public async Task<IActionResult> SetDefaultTemplate(Guid id)
        {
            var (ok, msg) = await _service.SetDefaultTemplateAsync(CurrentTenantId, id, User.ResolveUserId());
            if (!ok) return this.JsonAlertWarning(msg);
            return this.JsonAlertSuccess(msg);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageIdCardTemplates)]
        public async Task<IActionResult> ToggleTemplateStatus(Guid id, bool isActive)
        {
            var (ok, msg) = await _service.ToggleTemplateStatusAsync(CurrentTenantId, id, isActive, User.ResolveUserId());
            if (!ok) return this.JsonAlertWarning(msg);
            return this.JsonAlertSuccess(msg);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageIdCardTemplates)]
        public async Task<IActionResult> DeleteTemplate(Guid id)
        {
            var (ok, msg) = await _service.DeleteTemplateAsync(CurrentTenantId, id, User.ResolveUserId());
            if (!ok) return this.JsonAlertWarning(msg);
            return this.JsonAlertSuccess(msg);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageIdCardTemplates)]
        public async Task<IActionResult> UploadAsset(IFormFile file, string assetKind = "bg")
        {
            if (file == null) return this.JsonAlertWarning("Please choose an image file.");
            await using var stream = file.OpenReadStream();
            var (ok, msg, url) = await _service.UploadTemplateAssetAsync(CurrentTenantId, stream, file.FileName, file.Length, assetKind);
            if (!ok) return this.JsonAlertWarning(msg, StatusCodes.Status422UnprocessableEntity);
            return this.JsonAlertSuccess(msg, data: new { url });
        }

        [HttpGet]
        [Permission(Permissions.ManageIdCardTemplates)]
        public async Task<IActionResult> PreviewTemplate(Guid id, Guid? samplePersonId = null)
        {
            var bytes = await _service.PreviewTemplatePdfAsync(CurrentTenantId, id, samplePersonId, VerifyBaseUrl);
            if (bytes == null) return NotFound("Template not found.");
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(bytes, "application/pdf");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageIdCardTemplates)]
        public async Task<IActionResult> TogglePortalSetting(bool enabled)
        {
            await _service.SetStudentPortalEnabledAsync(CurrentTenantId, enabled);
            return this.JsonAlertSuccess(enabled
                ? "Student & Parent portal ID card view/download enabled."
                : "Student & Parent portal ID card access disabled.");
        }

        // ─── 3. Print History & Re-download ──────────────────────────────
        [HttpGet]
        [Permission(Permissions.ViewIdCardHistory)]
        public async Task<IActionResult> History([FromQuery] IdCardHistoryFilter filter)
        {
            var (logs, sessions) = await _service.GetHistoryPageDataAsync(CurrentTenantId, filter ?? new());
            ViewBag.Filter = filter ?? new IdCardHistoryFilter();
            ViewBag.Sessions = sessions;
            return View(logs);
        }

        [HttpGet]
        [Permission(Permissions.ViewIdCardHistory)]
        public async Task<IActionResult> BatchDetails(Guid batchId)
        {
            var log = await _service.GetBatchStatusAsync(CurrentTenantId, batchId);
            if (log == null) return NotFound();
            var records = await _service.GetBatchRecordsAsync(CurrentTenantId, batchId);
            var canReprint = User.IsAcademicAdmin() || User.HasEffectivePermission(Permissions.ReprintIdCards, HttpContext);

            ViewBag.Batch = log;
            ViewBag.CanReprint = canReprint;
            ViewBag.DownloadUrl = (log.ICPL_Status == "Completed" || log.ICPL_Status == "Printed")
                ? await _service.CreateDownloadTokenUrlAsync(CurrentTenantId, batchId)
                : null;
            return View(records);
        }

        // ─── 4. Public QR Verification Endpoint (Rate-Limited, Minimal PII) ─
        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> Verify(string t)
        {
            var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var rateKey = $"idcard_verify_rl_{clientIp}";
            int hits = _cache.GetOrCreate(rateKey, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
                return 0;
            });

            if (hits >= 30)
            {
                Response.StatusCode = StatusCodes.Status429TooManyRequests;
                ViewBag.RateLimited = true;
                return View(new IdCardVerifyResult { Found = false, IsValid = false, StatusLabel = "RATE LIMITED" });
            }
            _cache.Set(rateKey, hits + 1, TimeSpan.FromMinutes(1));

            var result = await _service.VerifyPublicTokenAsync(t);
            return View(result);
        }
    }
}
