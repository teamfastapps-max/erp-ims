using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Threading.Tasks;
using IMS.Helpers.Constants;
using IMS.Models.Common;
using IMS.Models.ViewModels;
using IMS.Services.Interfaces;
using IMS.Web.Authorization;
using IMS.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace IMS.Web.Controllers
{
    [Authorize]
    public class AdmissionApplicationController : Controller
    {
        protected readonly IAdmissionApplicationService _service;
        protected readonly IAdmissionWindowService? _windowService;
        protected readonly ILogger<AdmissionApplicationController> _logger;

        public AdmissionApplicationController(
            IAdmissionApplicationService service,
            ILogger<AdmissionApplicationController> logger,
            IAdmissionWindowService? windowService = null)
        {
            _service = service;
            _logger = logger;
            _windowService = windowService;
        }

        protected Guid CurrentTenantId
        {
            get
            {
                var raw = User.FindFirst("tenant_id")?.Value;
                return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : HardcodedMasterData.CurrentTenantId;
            }
        }

        protected Guid CurrentUserId
        {
            get
            {
                var raw = User.FindFirst("user_id")?.Value ?? User.FindFirst("sub")?.Value;
                return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
            }
        }

        [Permission(Permissions.ViewAdmissionApplication)]
        public async Task<IActionResult> Index(string? searchTerm, Guid? branchId, Guid? classId, Guid? courseId,
            Guid? academicYearId, string? status, string? admissionType = null, int page = 1)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _service.GetListAsync(CurrentTenantId, searchTerm, branchId, classId, courseId, academicYearId, status, page, 10, admissionType);
            return View("~/Views/AdmissionApplication/Index.cshtml", vm);
        }

        [Permission(Permissions.AddAdmissionApplication)]
        public async Task<IActionResult> Create(string? admissionType = null, Guid? academicYearId = null)
        {
            var vm = new AdmissionApplicationFormViewModel
            {
                AA_AdmissionType = string.IsNullOrWhiteSpace(admissionType) ? "New Admission" : admissionType,
                AA_AcademicYearId = academicYearId
            };
            _service.PopulateDropdowns(vm);
            if (_windowService != null)
            {
                var check = await _windowService.CheckAsync(CurrentTenantId, vm.AA_AcademicYearId, vm.AA_AdmissionType, User.ToAdmissionWindowUserContext(HttpContext));
                vm.WindowStatus = check;
                if (!check.Allowed && !check.OverrideAvailable)
                    Response.StatusCode = 403;
            }
            return View("~/Views/AdmissionApplication/Create.cshtml", vm);
        }

        [Permission(Permissions.AddAdmissionApplication)]
        public async Task<IActionResult> Readmission(Guid? studentId = null, Guid? academicYearId = null)
        {
            var userCtx = User.ToAdmissionWindowUserContext(HttpContext);
            if (studentId.HasValue && studentId.Value != Guid.Empty)
            {
                var prep = await _service.PrepareReadmissionAsync(CurrentTenantId, studentId.Value);
                if (prep != null)
                {
                    if (_windowService != null)
                    {
                        var check = await _windowService.CheckAsync(CurrentTenantId, academicYearId ?? prep.Application.AA_AcademicYearId, "READMISSION", userCtx);
                        prep.WindowStatus = check;
                        prep.Application.WindowStatus = check;
                        if (!check.Allowed && !check.OverrideAvailable)
                            Response.StatusCode = 403;
                    }
                    ViewBag.ReadmissionContext = prep;
                    return View("~/Views/AdmissionApplication/Create.cshtml", prep.Application);
                }
            }
            var rmVm = new ReadmissionRequestViewModel();
            if (_windowService != null)
            {
                rmVm.WindowStatus = await _windowService.CheckAsync(CurrentTenantId, academicYearId, "READMISSION", userCtx);
                if (!rmVm.WindowStatus.Allowed && !rmVm.WindowStatus.OverrideAvailable)
                    Response.StatusCode = 403;
            }
            return View("~/Views/AdmissionApplication/Readmission.cshtml", rmVm);
        }

        [Permission(Permissions.UpdateAdmissionApplication)]
        public async Task<IActionResult> Edit(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _service.GetForEditAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            if (_windowService != null)
            {
                vm.WindowStatus = await _windowService.CheckAsync(CurrentTenantId, vm.AA_AcademicYearId, vm.AA_AdmissionType, User.ToAdmissionWindowUserContext(HttpContext), null, id);
            }
            return View("~/Views/AdmissionApplication/Edit.cshtml", vm);
        }

        [Permission(Permissions.ViewAdmissionApplication)]
        public async Task<IActionResult> Details(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _service.GetDetailsAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            if (_windowService != null)
            {
                vm.WindowStatus = await _windowService.CheckAsync(CurrentTenantId, vm.AA_AcademicYearId, vm.AA_AdmissionType, User.ToAdmissionWindowUserContext(HttpContext), null, id);
            }
            return View("~/Views/AdmissionApplication/Details.cshtml", vm);
        }

        [HttpGet]
        [Permission(Permissions.ViewAdmissionApplication)]
        public async Task<IActionResult> CheckWindowStatus(Guid? academicYearId = null, string? admissionType = null, Guid? applicationId = null)
        {
            if (_windowService == null)
                return this.JsonAlertSuccess("Window control inactive.", null, new { allowed = true });

            var check = await _windowService.CheckAsync(
                CurrentTenantId, academicYearId, admissionType ?? "NEW",
                User.ToAdmissionWindowUserContext(HttpContext), null, applicationId);
            return this.JsonAlertSuccess("Window status loaded.", check.Window?.AW_Id, check);
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.AddAdmissionApplication)]
        public async Task<IActionResult> AddApplication(AdmissionApplicationFormViewModel model)
        {
            if (!ModelState.IsValid && !model.SaveAsDraft)
                return this.JsonAlertValidation(ExtractModelStateErrors());

            try
            {
                var r = await _service.CreateAsync(model, CurrentTenantId, CurrentUserId, User.ToAdmissionWindowUserContext(HttpContext));
                return ToAdmissionResult(r, AlertMessages.Created("Application"));
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error creating admission application");
                return this.JsonFromSqlException(ex, "Admission Application");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating admission application");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.AddAdmissionApplication)]
        public async Task<IActionResult> SaveDraft(AdmissionApplicationFormViewModel model)
        {
            try
            {
                var r = await _service.SaveDraftAsync(model, CurrentTenantId, CurrentUserId, User.ToAdmissionWindowUserContext(HttpContext));
                return ToAdmissionResult(r, "Draft saved.");
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error saving admission draft");
                return this.JsonFromSqlException(ex, "Admission Draft");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving admission draft");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateAdmissionApplication)]
        public async Task<IActionResult> EditApplication(AdmissionApplicationFormViewModel model)
        {
            if (!ModelState.IsValid && !model.SaveAsDraft)
                return this.JsonAlertValidation(ExtractModelStateErrors());

            try
            {
                var r = await _service.UpdateAsync(model, CurrentTenantId, CurrentUserId, User.ToAdmissionWindowUserContext(HttpContext));
                return ToAdmissionResult(r, AlertMessages.Updated("Application"));
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error updating admission application");
                return this.JsonFromSqlException(ex, "Admission Application");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating admission application");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.DeleteAdmissionApplication)]
        public async Task<IActionResult> DeleteApplication(Guid id)
        {
            try
            {
                var r = await _service.DeleteAsync(id, CurrentTenantId);
                return r.Success
                    ? this.JsonAlertSuccess(r.Message ?? AlertMessages.Deleted("Application"), id)
                    : this.JsonAlertWarning(r.Message ?? "Unable to delete application.", 409);
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error deleting admission application");
                return this.JsonFromSqlException(ex, "Admission Application");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting admission application");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateAdmissionApplication)]
        public async Task<IActionResult> Review(AdmissionReviewViewModel model)
        {
            try
            {
                var r = await _service.ReviewAsync(model, CurrentTenantId, CurrentUserId, User.ToAdmissionWindowUserContext(HttpContext));
                return ToAdmissionResult(r, "Review decision saved.", model.AA_Id);
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error reviewing admission application");
                return this.JsonFromSqlException(ex, "Admission Review");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error reviewing admission application");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.AddEnrollment)]
        public async Task<IActionResult> Enroll(AdmissionEnrollViewModel model)
        {
            try
            {
                var r = await _service.EnrollStudentAsync(model, CurrentTenantId, CurrentUserId, User.ToAdmissionWindowUserContext(HttpContext));
                return ToAdmissionResult(r, "Student enrolled successfully.");
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error during admission enrollment");
                return this.JsonFromSqlException(ex, "Enrollment");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error enrolling student from application");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateAdmissionApplication)]
        public async Task<IActionResult> Withdraw(Guid id, string reason, bool issueRefund = false, Guid? refundMethodId = null)
        {
            try
            {
                var r = await _service.WithdrawAdmissionAsync(id, reason, issueRefund, refundMethodId, CurrentTenantId, CurrentUserId);
                return r.Success
                    ? this.JsonAlertSuccess(r.Message ?? "Admission withdrawn cleanly.", id)
                    : this.JsonAlertWarning(r.Message ?? "Withdrawal failed.", 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error withdrawing admission {AppId}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateAdmissionApplication)]
        public async Task<IActionResult> UploadAttachment(Guid id, string docType, IFormFile file)
        {
            if (file == null || file.Length == 0)
                return this.JsonAlertWarning("Please select a file to upload.", 422);

            try
            {
                var r = await _service.UploadAttachmentAsync(id, docType, file, CurrentTenantId);
                return r.Success
                    ? this.JsonAlertSuccess(r.Message ?? "File uploaded.", id, new { url = r.Data })
                    : this.JsonAlertWarning(r.Message ?? "Upload rejected.", 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error uploading attachment for application {AppId}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateAdmissionApplication)]
        public async Task<IActionResult> DeleteAttachment(Guid id, string docType)
        {
            try
            {
                var r = await _service.DeleteAttachmentAsync(id, docType, CurrentTenantId);
                return r.Success
                    ? this.JsonAlertSuccess(r.Message ?? "Attachment removed.", id)
                    : this.JsonAlertWarning(r.Message ?? "Unable to remove attachment.", 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting attachment for application {AppId}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateAdmissionApplication)]
        public async Task<IActionResult> VerifyDocument(Guid id, string docKey, string status, string? remarks = null)
        {
            try
            {
                var r = await _service.VerifyDocumentAsync(id, docKey, status, remarks, CurrentTenantId, CurrentUserId);
                return r.Success
                    ? this.JsonAlertSuccess(r.Message ?? "Verification updated.", id, r.Data)
                    : this.JsonAlertWarning(r.Message ?? "Unable to update verification.", 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error verifying document for application {AppId}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetFeeStructureItems(Guid feeStructureId)
        {
            var items = await _service.GetFeeStructureItemsAsync(feeStructureId);
            return this.JsonAlertSuccess("Fee items loaded.", feeStructureId, new { items, total = items.Sum(x => x.Amount) });
        }

        [HttpGet]
        [Permission(Permissions.ViewAdmissionApplication)]
        public async Task<IActionResult> CalculateFee(
            Guid? applicationId, Guid? feeStructureId, Guid? academicYearId, Guid? courseId, Guid? batchId,
            Guid? discountId, string? admissionType = null, bool requiresTransport = false,
            bool requiresHostel = false, string? installmentPlan = "Full", DateTime? dueDate = null)
        {
            try
            {
                var bd = await _service.CalculateAdmissionFeeAsync(
                    CurrentTenantId, applicationId, feeStructureId, academicYearId, courseId, batchId,
                    discountId, admissionType, requiresTransport, requiresHostel, installmentPlan, dueDate);

                if (bd == null)
                    return this.JsonAlertWarning("No active Fee Structure matches the selected Academic Year / Course / Admission Type.", StatusCodes.Status200OK);

                return this.JsonAlertSuccess("Fee breakdown calculated from Fee Master.", bd.FeeStructureId, bd);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calculating admission fee");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetDependentFeeStructures(Guid? academicYearId, Guid? courseId, Guid? batchId, string? admissionType = null)
        {
            var list = await _service.GetDependentFeeStructuresAsync(CurrentTenantId, academicYearId, courseId, batchId, admissionType);
            return this.JsonAlertSuccess("Fee structures loaded.", null, list);
        }

        [HttpGet]
        public async Task<IActionResult> GetBatchCapacity(Guid batchId)
        {
            var cap = await _service.GetBatchCapacityAsync(batchId, CurrentTenantId);
            return cap == null
                ? this.JsonAlertWarning("Batch not found.", 404)
                : this.JsonAlertSuccess("Seat capacity loaded.", batchId, cap);
        }

        [HttpGet]
        [Permission(Permissions.ViewAdmissionApplication)]
        public async Task<IActionResult> SearchReadmissionCandidates(string term)
        {
            var list = await _service.SearchReadmissionCandidatesAsync(CurrentTenantId, term);
            return this.JsonAlertSuccess($"Found {list.Count} candidate(s).", null, list);
        }

        [HttpGet]
        [Permission(Permissions.AddAdmissionApplication)]
        public async Task<IActionResult> PrepareReadmission(Guid studentId, Guid? academicYearId = null)
        {
            var req = await _service.PrepareReadmissionAsync(CurrentTenantId, studentId);
            if (req == null)
                return this.JsonAlertWarning("Student profile not found.", 404);

            if (_windowService != null)
            {
                var check = await _windowService.CheckAsync(CurrentTenantId, academicYearId ?? req.AcademicYearId, "READMISSION", User.ToAdmissionWindowUserContext(HttpContext));
                req.WindowStatus = check;
                if (!check.Allowed && !check.OverrideAvailable)
                    return this.JsonAlertError(check.Message, 403);
            }
            return this.JsonAlertSuccess("Candidate profile loaded.", studentId, req);
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.AddEnrollment)]
        public async Task<IActionResult> CreateGatewayCheckout([FromBody] PaymentGatewayCheckoutRequest request)
        {
            try
            {
                var r = await _service.CreateGatewayCheckoutAsync(request, CurrentTenantId, User.ToAdmissionWindowUserContext(HttpContext));
                return ToAdmissionResult(r, "Order created.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating gateway checkout order");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.AddEnrollment)]
        public async Task<IActionResult> GatewayCallback([FromBody] PaymentGatewayCallbackModel callback)
        {
            try
            {
                // Internal authenticated cashier desk simulation uses server-computed HMAC
                var statusNorm = (callback.Status ?? "paid").Trim().ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(callback.Signature))
                    callback.Signature = _service.ComputeGatewaySignature(callback.OrderNumber, callback.Amount, statusNorm, CurrentTenantId);

                var r = await _service.ProcessGatewayCallbackAsync(callback, CurrentTenantId, CurrentUserId, bypassSignatureCheck: false);
                return r.Success
                    ? this.JsonAlertSuccess(r.Message ?? "Gateway callback processed.", r.Id, r.Data)
                    : this.JsonAlertWarning(r.Message ?? "Payment failed.", 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing gateway callback");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [AllowAnonymous]
        [HttpPost, IgnoreAntiforgeryToken]
        public async Task<IActionResult> GatewayWebhook([FromBody] PaymentGatewayCallbackModel callback, [FromQuery] Guid? tenantId = null)
        {
            try
            {
                var resolvedTenant = tenantId.HasValue && tenantId.Value != Guid.Empty ? tenantId.Value : HardcodedMasterData.CurrentTenantId;
                var r = await _service.ProcessGatewayCallbackAsync(callback, resolvedTenant, Guid.Empty, bypassSignatureCheck: false);
                return r.Success
                    ? this.JsonAlertSuccess(r.Message ?? "Webhook processed.", r.Id, r.Data)
                    : this.JsonAlertWarning(r.Message ?? "Invalid signature or rejected.", r.Message?.Contains("signature", StringComparison.OrdinalIgnoreCase) == true ? 401 : 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in gateway webhook");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        private IActionResult ToAdmissionResult(ServiceResult r, string defaultSuccess, Guid? fallbackId = null)
        {
            if (r.Success)
                return this.JsonAlertSuccess(r.Message ?? defaultSuccess, r.Id ?? fallbackId, r.Data);

            int status = r.Message?.Contains("Duplicate", StringComparison.OrdinalIgnoreCase) == true ? 409 : 422;
            if (r.Data != null)
            {
                var prop = r.Data.GetType().GetProperty("httpStatusCode");
                if (prop?.GetValue(r.Data) is int code && code >= 400)
                    status = code;
            }
            return status == 403
                ? this.JsonAlertError(r.Message ?? "Admission window is closed.", 403)
                : this.JsonAlertWarning(r.Message ?? AlertMessages.Validation, status);
        }

        private Dictionary<string, string> ExtractModelStateErrors()
            => ModelState.Where(x => x.Value?.Errors.Count > 0)
                .ToDictionary(k => k.Key, v => v.Value!.Errors.Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "Invalid value.");
    }
}
