using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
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
    public class EnrollmentController : Controller
    {
        private readonly IEnrollmentService _service;
        private readonly IAdmissionWindowService? _windowService;
        private readonly ILogger<EnrollmentController> _logger;

        public EnrollmentController(IEnrollmentService service, ILogger<EnrollmentController> logger, IAdmissionWindowService? windowService = null)
        {
            _service = service;
            _logger = logger;
            _windowService = windowService;
        }

        private Guid CurrentTenantId
        {
            get
            {
                var raw = User.FindFirst("tenant_id")?.Value;
                return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : HardcodedMasterData.CurrentTenantId;
            }
        }

        [Permission(Permissions.ViewEnrollment)]
        public async Task<IActionResult> Index(string? searchTerm, Guid? academicYearId, Guid? courseId,
            Guid? batchId, string? status, Guid? branchId, Guid? classId, Guid? sectionId, int page = 1)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _service.GetListAsync(CurrentTenantId, searchTerm, academicYearId, courseId, batchId, status, page, 10, branchId, classId, sectionId);
            return View(vm);
        }

        [Permission(Permissions.AddEnrollment)]
        public async Task<IActionResult> Create(Guid? academicYearId = null, string? enrollmentType = null)
        {
            var vm = new EnrollmentFormViewModel
            {
                E_AcademicYearId = academicYearId ?? Guid.Empty,
                E_EnrollmentType = string.IsNullOrWhiteSpace(enrollmentType) ? "New Admission" : enrollmentType
            };
            _service.PopulateDropdowns(vm);
            if (_windowService != null)
            {
                var userCtx = User.ToAdmissionWindowUserContext(HttpContext);
                vm.WindowStatus = await _windowService.CheckAsync(CurrentTenantId, academicYearId, vm.E_EnrollmentType, userCtx);
                if (!vm.WindowStatus.Allowed && !vm.WindowStatus.OverrideAvailable)
                    Response.StatusCode = 403;
            }
            return View(vm);
        }

        [Permission(Permissions.UpdateEnrollment)]
        public async Task<IActionResult> Edit(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _service.GetForEditAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [Permission(Permissions.ViewEnrollment)]
        public async Task<IActionResult> Details(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _service.GetDetailsAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.AddEnrollment)]
        public async Task<IActionResult> AddEnrollment(EnrollmentFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired. Please log in again.", 401);

            if (!ModelState.IsValid)
            {
                var errors = ModelState
                    .Where(x => x.Value?.Errors.Count > 0)
                    .ToDictionary(k => k.Key, v => v.Value!.Errors.First().ErrorMessage);
                return this.JsonAlertValidation(errors);
            }

            try
            {
                var result = await _service.CreateAsync(model, CurrentTenantId, User.ToAdmissionWindowUserContext(HttpContext));
                if (result.Success)
                    return this.JsonAlertSuccess(result.Message ?? AlertMessages.Created("Enrollment"), result.Id);

                int status = 422;
                if (result.Data != null)
                {
                    var prop = result.Data.GetType().GetProperty("httpStatusCode");
                    if (prop?.GetValue(result.Data) is int code) status = code;
                }
                return status == 403
                    ? this.JsonAlertError(result.Message ?? "Admission window is closed.", 403)
                    : this.JsonAlertWarning(result.Message ?? "Unable to create enrollment.", status);
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error creating enrollment");
                return this.JsonFromSqlException(ex, "Enrollment");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating enrollment");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateEnrollment)]
        public async Task<IActionResult> EditEnrollment(EnrollmentFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired. Please log in again.", 401);

            if (!ModelState.IsValid)
            {
                var errors = ModelState
                    .Where(x => x.Value?.Errors.Count > 0)
                    .ToDictionary(k => k.Key, v => v.Value!.Errors.First().ErrorMessage);
                return this.JsonAlertValidation(errors);
            }

            try
            {
                var result = await _service.UpdateAsync(model, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? AlertMessages.Updated("Enrollment"), result.Id)
                    : this.JsonAlertWarning(result.Message ?? "Unable to update enrollment.", 422);
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error updating enrollment");
                return this.JsonFromSqlException(ex, "Enrollment");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating enrollment");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateEnrollment)]
        public async Task<IActionResult> Withdraw(Guid id, string reason)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired.", 401);
            var userIdRaw = User.FindFirst("user_id")?.Value ?? User.FindFirst("sub")?.Value;
            var userId = Guid.TryParse(userIdRaw, out var uid) ? uid : Guid.Empty;
            try
            {
                var result = await _service.WithdrawAsync(id, reason, CurrentTenantId, userId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? "Enrollment withdrawn.", id)
                    : this.JsonAlertWarning(result.Message ?? "Unable to withdraw enrollment.", 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error withdrawing enrollment {EnrollmentId}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.DeleteEnrollment)]
        public async Task<IActionResult> DeleteEnrollment(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired. Please log in again.", 401);
            try
            {
                var result = await _service.DeleteAsync(id, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? AlertMessages.Deleted("Enrollment"), id)
                    : this.JsonAlertWarning(result.Message ?? "Unable to delete enrollment.", 409);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting enrollment");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        // =========================================================================
        // Student Promotion & Academic Progression Actions
        // =========================================================================

        [Permission(Permissions.AddEnrollment)]
        public async Task<IActionResult> Promote(Guid? academicYearId, Guid? branchId, Guid? classId, Guid? sectionId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _service.GetBulkPromotionViewModelAsync(CurrentTenantId, branchId, academicYearId, classId, sectionId);
            return View(vm);
        }

        [HttpGet]
        [Permission(Permissions.ViewEnrollment)]
        public async Task<IActionResult> GetCandidates(Guid academicYearId, Guid classId, Guid? sectionId, Guid? branchId)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired.", 401);
            try
            {
                var students = await _service.GetStudentsForPromotionAsync(CurrentTenantId, branchId, academicYearId, classId, sectionId);
                return this.JsonAlertSuccess("Candidates loaded.", null, students);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching promotion candidates");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.AddEnrollment)]
        public async Task<IActionResult> ProcessBulkPromotion([FromBody] BulkPromotionSubmitViewModel model)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired. Please log in again.", 401);
            if (model == null || model.Students == null || model.Students.Count == 0)
                return this.JsonAlertWarning("No students selected for promotion.", 422);

            try
            {
                var result = await _service.ProcessBulkPromotionAsync(model, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? "Promotion completed.", null, result)
                    : this.JsonAlertWarning(result.Message ?? "Promotion failed.", 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing bulk promotion");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpGet]
        [Permission(Permissions.AddEnrollment)]
        public async Task<IActionResult> GetStudentPromotionForm(Guid studentId)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired.", 401);
            try
            {
                var vm = await _service.GetPromotionFormForStudentAsync(studentId, CurrentTenantId);
                if (vm == null) return this.JsonAlertWarning("Student not found.", 404);
                return this.JsonAlertSuccess("Promotion form loaded.", studentId, vm);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading promotion form for student {StudentId}", studentId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.AddEnrollment)]
        public async Task<IActionResult> PromoteStudent(StudentPromotionRequestViewModel model)
        {
            if (CurrentTenantId == Guid.Empty) return this.JsonAlertError("Session expired. Please log in again.", 401);

            if (!ModelState.IsValid)
            {
                var errors = ModelState
                    .Where(x => x.Value?.Errors.Count > 0)
                    .ToDictionary(k => k.Key, v => v.Value!.Errors.First().ErrorMessage);
                return this.JsonAlertValidation(errors, "Please fill in all required promotion fields.");
            }

            try
            {
                var result = await _service.PromoteStudentAsync(model, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? "Student promoted.", result.Id)
                    : this.JsonAlertWarning(result.Message ?? "Promotion failed.", 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error promoting student {StudentId}", model.StudentId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }
    }
}
