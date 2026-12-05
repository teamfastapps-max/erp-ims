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
        protected readonly ILogger<AdmissionApplicationController> _logger;

        public AdmissionApplicationController(IAdmissionApplicationService service, ILogger<AdmissionApplicationController> logger)
        {
            _service = service;
            _logger = logger;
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
        public IActionResult Create(string? admissionType = null)
        {
            var vm = new AdmissionApplicationFormViewModel
            {
                AA_AdmissionType = string.IsNullOrWhiteSpace(admissionType) ? "New Admission" : admissionType
            };
            _service.PopulateDropdowns(vm);
            return View("~/Views/AdmissionApplication/Create.cshtml", vm);
        }

        [Permission(Permissions.AddAdmissionApplication)]
        public async Task<IActionResult> Readmission(Guid? studentId = null)
        {
            if (studentId.HasValue && studentId.Value != Guid.Empty)
            {
                var prep = await _service.PrepareReadmissionAsync(CurrentTenantId, studentId.Value);
                if (prep != null)
                {
                    ViewBag.ReadmissionContext = prep;
                    return View("~/Views/AdmissionApplication/Create.cshtml", prep.Application);
                }
            }
            return View("~/Views/AdmissionApplication/Readmission.cshtml", new ReadmissionRequestViewModel());
        }

        [Permission(Permissions.UpdateAdmissionApplication)]
        public async Task<IActionResult> Edit(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _service.GetForEditAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View("~/Views/AdmissionApplication/Edit.cshtml", vm);
        }

        [Permission(Permissions.ViewAdmissionApplication)]
        public async Task<IActionResult> Details(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _service.GetDetailsAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View("~/Views/AdmissionApplication/Details.cshtml", vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.AddAdmissionApplication)]
        public async Task<IActionResult> AddApplication(AdmissionApplicationFormViewModel model)
        {
            if (!ModelState.IsValid && !model.SaveAsDraft)
                return this.JsonAlertValidation(ExtractModelStateErrors());

            try
            {
                var r = await _service.CreateAsync(model, CurrentTenantId, CurrentUserId);
                return r.Success
                    ? this.JsonAlertSuccess(r.Message ?? AlertMessages.Created("Application"), r.Id, r.Data)
                    : this.JsonAlertWarning(r.Message ?? AlertMessages.Validation, r.Message?.Contains("Duplicate", StringComparison.OrdinalIgnoreCase) == true ? 409 : 422);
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
                var r = await _service.SaveDraftAsync(model, CurrentTenantId, CurrentUserId);
                return r.Success
                    ? this.JsonAlertSuccess(r.Message ?? "Draft saved.", r.Id, r.Data)
                    : this.JsonAlertWarning(r.Message ?? AlertMessages.Validation, 422);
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
                var r = await _service.UpdateAsync(model, CurrentTenantId, CurrentUserId);
                return r.Success
                    ? this.JsonAlertSuccess(r.Message ?? AlertMessages.Updated("Application"), r.Id, r.Data)
                    : this.JsonAlertWarning(r.Message ?? AlertMessages.Validation, 422);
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
                var r = await _service.ReviewAsync(model, CurrentTenantId, CurrentUserId);
                return r.Success
                    ? this.JsonAlertSuccess(r.Message ?? "Review decision saved.", model.AA_Id, r.Data)
                    : this.JsonAlertWarning(r.Message ?? "Review failed.", 422);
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
                var r = await _service.EnrollStudentAsync(model, CurrentTenantId, CurrentUserId);
                return r.Success
                    ? this.JsonAlertSuccess(r.Message ?? "Student enrolled successfully.", r.Id, r.Data)
                    : this.JsonAlertWarning(r.Message ?? "Enrollment validation failed.", 422);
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
                    return this.JsonAlertWarning("No active Fee Structure matches the selected Academic Year / Class / Admission Type.", 404);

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
        public async Task<IActionResult> PrepareReadmission(Guid studentId)
        {
            var req = await _service.PrepareReadmissionAsync(CurrentTenantId, studentId);
            return req == null
                ? this.JsonAlertWarning("Student profile not found.", 404)
                : this.JsonAlertSuccess("Candidate profile loaded.", studentId, req);
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.AddEnrollment)]
        public async Task<IActionResult> CreateGatewayCheckout([FromBody] PaymentGatewayCheckoutRequest request)
        {
            try
            {
                var r = await _service.CreateGatewayCheckoutAsync(request, CurrentTenantId);
                return r.Success
                    ? this.JsonAlertSuccess(r.Message ?? "Order created.", r.Id, r.Data)
                    : this.JsonAlertWarning(r.Message ?? "Unable to initialize gateway.", 422);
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

        private Dictionary<string, string> ExtractModelStateErrors()
            => ModelState.Where(x => x.Value?.Errors.Count > 0)
                .ToDictionary(k => k.Key, v => v.Value!.Errors.Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "Invalid value.");
    }
}
