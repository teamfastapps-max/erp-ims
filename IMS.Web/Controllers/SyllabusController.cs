using IMS.Helpers.Constants;
using IMS.Models.Common;
using IMS.Models.SubjectSyllabus;
using IMS.Services.Interfaces;
using IMS.Web.Authorization;
using IMS.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace IMS.Web.Controllers
{
    [Authorize]
    public class SyllabusController : Controller
    {
        private readonly ISubjectSyllabusService _syllabusService;
        private readonly IAcademicDeliveryService? _deliveryService;
        private readonly ILogger<SyllabusController> _logger;

        public SyllabusController(
            ISubjectSyllabusService syllabusService,
            ILogger<SyllabusController> logger,
            IAcademicDeliveryService? deliveryService = null)
        {
            _syllabusService = syllabusService;
            _logger = logger;
            _deliveryService = deliveryService;
        }

        private async Task<bool> CanAccessCourseSubjectAsync(Guid courseId, Guid subjectId)
        {
            if (User.IsAcademicAdmin() || _deliveryService == null) return true;
            var uid = User.ResolveUserId();
            return uid != Guid.Empty && await _deliveryService.HasTeacherCourseScopeAsync(CurrentTenantId, uid, courseId, subjectId);
        }

        private Guid CurrentTenantId
        {
            get
            {
                var raw = User.FindFirst("tenant_id")?.Value;
                return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : HardcodedMasterData.CurrentTenantId;
            }
        }

        [Permission(Permissions.ViewSyllabus)]
        public async Task<IActionResult> Index(Guid? courseId, Guid? subjectId, string? status, string? search, int page = 1)
        {
            var vm = await _syllabusService.GetListAsync(CurrentTenantId, courseId, subjectId, status, search, page, pageSize: 10);
            return View(vm);
        }

        [Permission(Permissions.AddSyllabus)]
        public async Task<IActionResult> Create()
        {
            var vm = await _syllabusService.GetEmptyFormAsync(CurrentTenantId);
            return View(vm);
        }

        [Permission(Permissions.EditSyllabus)]
        public async Task<IActionResult> Edit(Guid id)
        {
            var vm = await _syllabusService.GetForEditAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            if (!await CanAccessCourseSubjectAsync(vm.CourseId, vm.SubjectId)) return Forbid();
            return View(vm);
        }

        [HttpGet]
        [Permission(Permissions.ViewSyllabus)]
        public async Task<IActionResult> GetSubjectsByCourse(Guid? courseId)
        {
            try
            {
                var subjects = await _syllabusService.GetSubjectsByCourseAsync(courseId, CurrentTenantId);
                return Json(new { success = true, data = subjects });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching subjects for course {CourseId}", courseId);
                return Json(new { success = false, message = "Unable to load subjects." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.AddSyllabus)]
        public async Task<IActionResult> CreateAjax(SyllabusFormViewModel model)
        {
            var errors = ValidateSyllabus(model);
            if (errors.Count > 0)
                return this.JsonAlertValidation(errors);

            if (!await CanAccessCourseSubjectAsync(model.CourseId, model.SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var result = await _syllabusService.CreateAsync(model, CurrentTenantId);
                if (!result.Success)
                {
                    var customErrors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (result.Message != null && (result.Message.Contains("Unit", StringComparison.OrdinalIgnoreCase) || result.Message.Contains("duplicate", StringComparison.OrdinalIgnoreCase)))
                        customErrors["UnitNumber"] = result.Message;
                    return this.JsonAlertWarning(result.Message ?? AlertMessages.Validation, 409, customErrors);
                }

                return this.JsonAlertSuccess(result.Message ?? AlertMessages.Created("Syllabus unit"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating syllabus unit for tenant {TenantId}", CurrentTenantId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.EditSyllabus)]
        public async Task<IActionResult> EditAjax(SyllabusFormViewModel model)
        {
            var errors = ValidateSyllabus(model);
            if (!model.SS_Id.HasValue || model.SS_Id.Value == Guid.Empty)
                errors["SS_Id"] = "Syllabus ID is required.";

            if (errors.Count > 0)
                return this.JsonAlertValidation(errors);

            if (!await CanAccessCourseSubjectAsync(model.CourseId, model.SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var result = await _syllabusService.UpdateAsync(model, CurrentTenantId);
                if (!result.Success)
                {
                    var customErrors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (result.Message != null && (result.Message.Contains("Unit", StringComparison.OrdinalIgnoreCase) || result.Message.Contains("duplicate", StringComparison.OrdinalIgnoreCase)))
                        customErrors["UnitNumber"] = result.Message;
                    return this.JsonAlertWarning(result.Message ?? AlertMessages.Validation, 409, customErrors);
                }

                return this.JsonAlertSuccess(result.Message ?? AlertMessages.Updated("Syllabus unit"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating syllabus unit {Id}", model?.SS_Id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.EditSyllabus)]
        public async Task<IActionResult> ToggleActiveAjax(Guid id, bool isActive)
        {
            var existing = await _syllabusService.GetForEditAsync(id, CurrentTenantId);
            if (existing == null) return this.JsonAlertError(AlertMessages.NotFound, 404);
            if (!await CanAccessCourseSubjectAsync(existing.CourseId, existing.SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var result = await _syllabusService.ToggleActiveAsync(id, CurrentTenantId, isActive);
                return result.Success ? this.JsonAlertSuccess(result.Message) : this.JsonAlertWarning(result.Message, 409);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error toggling active for syllabus unit {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.EditSyllabus)]
        public async Task<IActionResult> ToggleCompletedAjax(Guid id, bool isCompleted)
        {
            var existing = await _syllabusService.GetForEditAsync(id, CurrentTenantId);
            if (existing == null) return this.JsonAlertError(AlertMessages.NotFound, 404);
            if (!await CanAccessCourseSubjectAsync(existing.CourseId, existing.SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var result = await _syllabusService.ToggleCompletedAsync(id, CurrentTenantId, isCompleted);
                return result.Success ? this.JsonAlertSuccess(result.Message) : this.JsonAlertWarning(result.Message, 409);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error toggling completed for syllabus unit {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.DeleteSyllabus)]
        public async Task<IActionResult> DeleteAjax(Guid id)
        {
            var existing = await _syllabusService.GetForEditAsync(id, CurrentTenantId);
            if (existing == null) return this.JsonAlertError(AlertMessages.NotFound, 404);
            if (!await CanAccessCourseSubjectAsync(existing.CourseId, existing.SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var result = await _syllabusService.DeleteAsync(id, CurrentTenantId);
                return result.Success ? this.JsonAlertSuccess(result.Message) : this.JsonAlertWarning(result.Message, 409);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting syllabus unit {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        private static Dictionary<string, string> ValidateSyllabus(SyllabusFormViewModel model)
        {
            var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (model == null)
            {
                errors["General"] = "Form submission is empty.";
                return errors;
            }

            if (model.CourseId == Guid.Empty)
                errors["CourseId"] = "Please select a Course.";

            if (model.SubjectId == Guid.Empty)
                errors["SubjectId"] = "Please select a Subject.";

            if (model.UnitNumber <= 0)
                errors["UnitNumber"] = "Unit Number must be greater than 0.";

            if (string.IsNullOrWhiteSpace(model.UnitTitle))
                errors["UnitTitle"] = "Unit Title is required.";

            return errors;
        }
    }
}
