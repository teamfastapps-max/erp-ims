using System;
using System.Threading.Tasks;
using IMS.Helpers.Constants;
using IMS.Models.Common;
using IMS.Models.HomeTask;
using IMS.Services;
using IMS.Services.Interfaces;
using IMS.Web.Authorization;
using IMS.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace IMS.Web.Controllers
{
    [Authorize]
    public class HomeTasksController : Controller
    {
        private readonly IHomeTaskService _homeTaskService;
        private readonly IAcademicDeliveryService? _deliveryService;
        private readonly IWebHostEnvironment? _env;
        private readonly ILogger<HomeTasksController> _logger;

        public HomeTasksController(
            IHomeTaskService homeTaskService,
            ILogger<HomeTasksController> logger,
            IAcademicDeliveryService? deliveryService = null,
            IWebHostEnvironment? env = null)
        {
            _homeTaskService = homeTaskService;
            _logger = logger;
            _deliveryService = deliveryService;
            _env = env;
        }

        private Guid CurrentTenantId
        {
            get
            {
                var raw = User.FindFirst("tenant_id")?.Value;
                return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : HardcodedMasterData.CurrentTenantId;
            }
        }

        private async Task<bool> CanAccessScopeAsync(Guid batchId, Guid? subjectId = null)
        {
            if (User.IsAcademicAdmin() || _deliveryService == null) return true;
            var uid = User.ResolveUserId();
            if (uid == Guid.Empty) return false;
            return await _deliveryService.HasTeacherScopeAsync(CurrentTenantId, uid, batchId, subjectId);
        }

        [Permission(Permissions.ViewHomeTasks)]
        public async Task<IActionResult> Index(Guid? batchId, Guid? subjectId, string? status, string? search, int page = 1)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();

            Guid? teacherScope = User.IsAcademicAdmin() ? null : User.ResolveUserId();
            var vm = await _homeTaskService.GetListAsync(CurrentTenantId, batchId, subjectId, status, search, page, pageSize: 10, teacherId: teacherScope == Guid.Empty ? null : teacherScope);
            return View(vm);
        }

        [Permission(Permissions.ViewHomeTasks)]
        public async Task<IActionResult> Details(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();

            var vm = await _homeTaskService.GetDetailsAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            if (!await CanAccessScopeAsync(vm.Task.HT_BatchId, vm.Task.HT_SubjectId)) return Forbid();
            return View(vm);
        }

        [Permission(Permissions.AddHomeTasks)]
        public async Task<IActionResult> Create()
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();

            var vm = await _homeTaskService.GetEmptyFormAsync(CurrentTenantId);
            return View(vm);
        }

        [Permission(Permissions.UpdateHomeTasks)]
        public async Task<IActionResult> Edit(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();

            var vm = await _homeTaskService.GetForEditAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            if (!await CanAccessScopeAsync(vm.HT_BatchId, vm.HT_SubjectId)) return Forbid();
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.AddHomeTasks)]
        public async Task<IActionResult> CreateAjax(HomeTaskFormViewModel model, IFormFile? AttachmentFile = null)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError(AlertMessages.SessionExpired, 401);

            if (!await CanAccessScopeAsync(model.HT_BatchId, model.HT_SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                if (!User.IsAcademicAdmin() && (!model.HT_TeacherId.HasValue || model.HT_TeacherId == Guid.Empty))
                    model.HT_TeacherId = User.ResolveUserId();

                if (AttachmentFile != null && AttachmentFile.Length > 0)
                {
                    var (valid, errMsg, url) = await AcademicDeliveryService.ValidateAndSaveUploadAsync(AttachmentFile, _env?.WebRootPath ?? string.Empty);
                    if (!valid) return this.JsonAlertWarning(errMsg ?? "Invalid file attachment.", 422);
                    model.HT_AttachmentUrl = url;
                }

                string? holidayWarning = null;
                if (_deliveryService != null)
                {
                    var hol = await _deliveryService.CheckHolidayOnDateAsync(CurrentTenantId, model.HT_DueDate);
                    if (!string.IsNullOrWhiteSpace(hol))
                        holidayWarning = $"Note: Due date falls on holiday '{hol}'.";
                }

                var result = await _homeTaskService.CreateAsync(model, CurrentTenantId);
                if (!result.Success)
                    return this.JsonAlertWarning(result.Message ?? AlertMessages.Validation, 422);

                var msg = string.IsNullOrWhiteSpace(holidayWarning) ? result.Message : $"{result.Message} ({holidayWarning})";
                return this.JsonAlertSuccess(msg ?? AlertMessages.Created("Home task"), result.Id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating home task for tenant {TenantId}", CurrentTenantId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateHomeTasks)]
        public async Task<IActionResult> EditAjax(HomeTaskFormViewModel model, IFormFile? AttachmentFile = null)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError(AlertMessages.SessionExpired, 401);

            if (!await CanAccessScopeAsync(model.HT_BatchId, model.HT_SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                if (AttachmentFile != null && AttachmentFile.Length > 0)
                {
                    var (valid, errMsg, url) = await AcademicDeliveryService.ValidateAndSaveUploadAsync(AttachmentFile, _env?.WebRootPath ?? string.Empty);
                    if (!valid) return this.JsonAlertWarning(errMsg ?? "Invalid file attachment.", 422);
                    model.HT_AttachmentUrl = url;
                }

                var result = await _homeTaskService.UpdateAsync(model, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? AlertMessages.Updated("Home task"), result.Id)
                    : this.JsonAlertWarning(result.Message ?? AlertMessages.Validation, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating home task {Id}", model?.HT_Id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateHomeTasks)]
        public async Task<IActionResult> GradeSubmission(GradeHomeTaskSubmissionRequest model)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError(AlertMessages.SessionExpired, 401);

            var details = await _homeTaskService.GetDetailsAsync(model.HomeTaskId, CurrentTenantId);
            if (details == null)
                return this.JsonAlertError(AlertMessages.NotFound, 404);

            if (!await CanAccessScopeAsync(details.Task.HT_BatchId, details.Task.HT_SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var evaluatorId = User.ResolveUserId();
                var res = await _homeTaskService.GradeSubmissionAsync(model, CurrentTenantId, evaluatorId == Guid.Empty ? CurrentTenantId : evaluatorId);
                return res.Success
                    ? this.JsonAlertSuccess(res.Message)
                    : this.JsonAlertWarning(res.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error grading submission {SubmissionId}", model?.HTS_Id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateHomeTasks)]
        public async Task<IActionResult> ToggleActiveAjax(Guid id, bool isActive)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError(AlertMessages.SessionExpired, 401);

            var details = await _homeTaskService.GetDetailsAsync(id, CurrentTenantId);
            if (details == null) return this.JsonAlertError(AlertMessages.NotFound, 404);
            if (!await CanAccessScopeAsync(details.Task.HT_BatchId, details.Task.HT_SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var result = await _homeTaskService.ToggleActiveAsync(id, CurrentTenantId, isActive);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message)
                    : this.JsonAlertWarning(result.Message, 409);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error toggling active for home task {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.DeleteHomeTasks)]
        public async Task<IActionResult> DeleteAjax(Guid id, bool confirmWithSubmissions = false)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError(AlertMessages.SessionExpired, 401);

            var details = await _homeTaskService.GetDetailsAsync(id, CurrentTenantId);
            if (details == null) return this.JsonAlertError(AlertMessages.NotFound, 404);
            if (!await CanAccessScopeAsync(details.Task.HT_BatchId, details.Task.HT_SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var result = await _homeTaskService.DeleteAsync(id, CurrentTenantId, confirmWithSubmissions);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? AlertMessages.Deleted("Home task"))
                    : this.JsonAlertWarning(result.Message ?? AlertMessages.Failed, 409);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting home task {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }
    }
}
