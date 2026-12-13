using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IMS.Helpers.Constants;
using IMS.Models.Academic;
using IMS.Models.Common;
using IMS.Services.Interfaces;
using IMS.Web.Authorization;
using IMS.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace IMS.Web.Controllers
{
    [Authorize]
    public class AcademicDeliveryController : Controller
    {
        private readonly IAcademicDeliveryService _service;
        private readonly IWebHostEnvironment _env;
        private readonly ILogger<AcademicDeliveryController> _logger;

        public AcademicDeliveryController(
            IAcademicDeliveryService service,
            IWebHostEnvironment env,
            ILogger<AcademicDeliveryController> logger)
        {
            _service = service;
            _env = env;
            _logger = logger;
        }

        private Guid CurrentTenantId
        {
            get
            {
                var raw = User.FindFirst("tenant_id")?.Value;
                return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : HardcodedMasterData.CurrentTenantId;
            }
        }

        private Guid CurrentUserId => User.ResolveUserId();

        // ─── Teacher / Academic Dashboard ──────────────────────────────────────────
        [Permission(Permissions.ViewAcademicWorkspace)]
        public async Task<IActionResult> MyDashboard()
        {
            var isAdmin = User.IsAcademicAdmin();
            var vm = await _service.GetTeacherDashboardAsync(CurrentTenantId, CurrentUserId, isAdmin);
            vm.TeacherName = User.Identity?.Name ?? "Educator";
            return View(vm);
        }

        // ─── Admin: Teacher Allocations & Substitutions ─────────────────────────────
        [Permission(Permissions.ViewTeacherAllocations)]
        public async Task<IActionResult> TeacherAllocations(Guid? academicYearId = null, Guid? batchId = null, Guid? teacherId = null)
        {
            var vm = await _service.GetAllocationsPageAsync(CurrentTenantId, academicYearId, batchId, teacherId);
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageTeacherAllocations)]
        public async Task<IActionResult> SaveAllocation(TeacherAllocationFormModel model)
        {
            try
            {
                var r = await _service.SaveAllocationAsync(CurrentTenantId, model);
                return r.Success ? this.JsonAlertSuccess(r.Message) : this.JsonAlertWarning(r.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving teacher allocation");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageTeacherAllocations)]
        public async Task<IActionResult> BulkAssignAllocations(Guid academicYearId, Guid batchId, Guid teacherId, [FromForm] List<Guid> subjectIds)
        {
            try
            {
                var r = await _service.BulkAssignAllocationsAsync(CurrentTenantId, academicYearId, batchId, teacherId, subjectIds);
                return r.Success ? this.JsonAlertSuccess(r.Message) : this.JsonAlertWarning(r.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error bulk assigning teacher allocations");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageTeacherAllocations)]
        public async Task<IActionResult> CopyAllocationsYear(Guid sourceYearId, Guid targetYearId)
        {
            try
            {
                var r = await _service.CopyAllocationsYearAsync(CurrentTenantId, sourceYearId, targetYearId);
                return r.Success ? this.JsonAlertSuccess(r.Message) : this.JsonAlertWarning(r.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error copying teacher allocations across years");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageTeacherAllocations)]
        public async Task<IActionResult> DeleteAllocation(Guid id)
        {
            try
            {
                var r = await _service.DeleteAllocationAsync(CurrentTenantId, id);
                return r.Success ? this.JsonAlertSuccess(r.Message) : this.JsonAlertWarning(r.Message, 409);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting teacher allocation {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageTeacherAllocations)]
        public async Task<IActionResult> CreateSubstitution(TeacherSubstitutionFormModel model)
        {
            try
            {
                var r = await _service.CreateSubstitutionAsync(CurrentTenantId, model);
                return r.Success ? this.JsonAlertSuccess(r.Message, r.Id) : this.JsonAlertWarning(r.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating teacher substitution");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageTeacherAllocations)]
        public async Task<IActionResult> DeleteSubstitution(Guid id)
        {
            try
            {
                var r = await _service.DeleteSubstitutionAsync(CurrentTenantId, id);
                return r.Success ? this.JsonAlertSuccess(r.Message) : this.JsonAlertWarning(r.Message, 404);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting substitution {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        // ─── Admin: Student Electives & Cascading Endpoints ────────────────────────
        [Permission(Permissions.ViewStudentElectives)]
        public async Task<IActionResult> StudentElectives(Guid? academicYearId = null, Guid? batchId = null)
        {
            var vm = await _service.GetStudentElectivesPageAsync(CurrentTenantId, academicYearId, batchId);
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageStudentElectives)]
        public async Task<IActionResult> SaveStudentElectives(Guid studentId, Guid batchId, Guid academicYearId, [FromForm] List<Guid> subjectIds)
        {
            try
            {
                var r = await _service.SaveStudentElectivesAsync(CurrentTenantId, studentId, batchId, academicYearId, subjectIds);
                return r.Success ? this.JsonAlertSuccess(r.Message) : this.JsonAlertWarning(r.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving student electives for student {StudentId}", studentId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetBatchSubjects(Guid batchId)
        {
            var items = await _service.GetSubjectsByBatchAsync(CurrentTenantId, batchId);
            return Json(new { success = true, data = items.Select(x => new { value = x.Id, text = string.IsNullOrWhiteSpace(x.Code) ? x.Name : $"{x.Name} ({x.Code})" }) });
        }

        [HttpGet]
        public async Task<IActionResult> GetBatchElectives(Guid batchId)
        {
            var items = await _service.GetElectiveSubjectsByBatchAsync(CurrentTenantId, batchId);
            return Json(new { success = true, data = items.Select(x => new { value = x.Id, text = string.IsNullOrWhiteSpace(x.Code) ? x.Name : $"{x.Name} ({x.Code})" }) });
        }

        // ─── Teacher & Admin: Learning Hub (Lesson Plans, Materials, Online Classes, Diary) ──
        [Permission(Permissions.ViewLearningHub)]
        public async Task<IActionResult> LearningHub(Guid? batchId = null, Guid? subjectId = null)
        {
            var vm = await _service.GetLearningHubAsync(CurrentTenantId, CurrentUserId, User.IsAcademicAdmin(), batchId, subjectId);
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageLearningHub)]
        public async Task<IActionResult> SaveLessonPlan(LessonPlan model)
        {
            try
            {
                var r = await _service.SaveLessonPlanAsync(CurrentTenantId, CurrentUserId, User.IsAcademicAdmin(), model);
                return ToScopedActionResult(r);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving lesson plan");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageLearningHub)]
        public async Task<IActionResult> DeleteLessonPlan(Guid id)
        {
            try
            {
                var r = await _service.DeleteLessonPlanAsync(CurrentTenantId, CurrentUserId, User.IsAcademicAdmin(), id);
                return ToScopedActionResult(r);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting lesson plan {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageLearningHub)]
        public async Task<IActionResult> SaveStudyMaterial(StudyMaterialFormModel model)
        {
            try
            {
                var r = await _service.SaveStudyMaterialAsync(CurrentTenantId, CurrentUserId, User.IsAcademicAdmin(), model, _env?.WebRootPath ?? string.Empty);
                return ToScopedActionResult(r);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving study material");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageLearningHub)]
        public async Task<IActionResult> ToggleStudyMaterialPublish(Guid id, bool isPublished)
        {
            try
            {
                var r = await _service.ToggleStudyMaterialPublishAsync(CurrentTenantId, CurrentUserId, User.IsAcademicAdmin(), id, isPublished);
                return ToScopedActionResult(r);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error toggling study material publish {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageLearningHub)]
        public async Task<IActionResult> DeleteStudyMaterial(Guid id)
        {
            try
            {
                var r = await _service.DeleteStudyMaterialAsync(CurrentTenantId, CurrentUserId, User.IsAcademicAdmin(), id);
                return ToScopedActionResult(r);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting study material {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageLearningHub)]
        public async Task<IActionResult> SaveOnlineClass(OnlineClassFormModel model)
        {
            try
            {
                var r = await _service.SaveOnlineClassAsync(CurrentTenantId, CurrentUserId, User.IsAcademicAdmin(), model);
                return ToScopedActionResult(r);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving online class");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageLearningHub)]
        public async Task<IActionResult> UpdateOnlineClassStatus(Guid id, string status)
        {
            try
            {
                var r = await _service.UpdateOnlineClassStatusAsync(CurrentTenantId, CurrentUserId, User.IsAcademicAdmin(), id, status);
                return ToScopedActionResult(r);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating online class status {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageLearningHub)]
        public async Task<IActionResult> DeleteOnlineClass(Guid id)
        {
            try
            {
                var r = await _service.DeleteOnlineClassAsync(CurrentTenantId, CurrentUserId, User.IsAcademicAdmin(), id);
                return ToScopedActionResult(r);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting online class {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageLearningHub)]
        public async Task<IActionResult> CreateDiaryEntry(StudentDiaryEntry model)
        {
            try
            {
                var r = await _service.CreateDiaryEntryAsync(CurrentTenantId, CurrentUserId, User.IsAcademicAdmin(), model);
                return ToScopedActionResult(r);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating diary entry");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Permission(Permissions.ManageLearningHub)]
        public async Task<IActionResult> DeleteDiaryEntry(Guid id)
        {
            try
            {
                var r = await _service.DeleteDiaryEntryAsync(CurrentTenantId, CurrentUserId, User.IsAcademicAdmin(), id);
                return ToScopedActionResult(r);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting diary entry {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        // ─── Admin: Academic Delivery Health Reports ────────────────────────────────
        [Permission(Permissions.ViewAcademicReports)]
        public async Task<IActionResult> Reports(Guid? academicYearId = null)
        {
            var vm = await _service.GetAdminReportsAsync(CurrentTenantId, academicYearId);
            return View(vm);
        }

        private IActionResult ToScopedActionResult(ServiceResult r)
        {
            if (r.Success)
                return this.JsonAlertSuccess(r.Message, r.Id);

            if (r.Message != null && r.Message.StartsWith("Forbidden", StringComparison.OrdinalIgnoreCase))
                return this.JsonAlertError(r.Message, 403);

            return this.JsonAlertWarning(r.Message ?? AlertMessages.Validation, 422);
        }
    }
}
