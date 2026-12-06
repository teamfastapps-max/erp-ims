using System;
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
    public class AttendanceController : Controller
    {
        private readonly IAttendanceService _attendanceService;
        private readonly IAcademicDeliveryService? _deliveryService;
        private readonly ILogger<AttendanceController> _logger;

        public AttendanceController(
            IAttendanceService attendanceService,
            ILogger<AttendanceController> logger,
            IAcademicDeliveryService? deliveryService = null)
        {
            _attendanceService = attendanceService;
            _logger = logger;
            _deliveryService = deliveryService;
        }

        private async Task<bool> CanAccessScopeAsync(Guid batchId, Guid? subjectId = null)
        {
            if (User.IsAcademicAdmin() || _deliveryService == null) return true;
            var uid = User.ResolveUserId();
            return uid != Guid.Empty && await _deliveryService.HasTeacherScopeAsync(CurrentTenantId, uid, batchId, subjectId);
        }

        private Guid CurrentTenantId
        {
            get
            {
                var raw = User.FindFirst("tenant_id")?.Value;
                return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : HardcodedMasterData.CurrentTenantId;
            }
        }

        [Permission(Permissions.ViewAttendance)]
        public async Task<IActionResult> Index(string searchTerm, Guid? branchId, Guid? batchId, DateTime? date, int page = 1)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _attendanceService.GetSessionListAsync(
                CurrentTenantId, searchTerm, branchId, batchId, date, page, pageSize: 10);
            return View(vm);
        }

        [Permission(Permissions.ManageAttendance)]
        public IActionResult Create()
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = new AttendanceSessionFormViewModel();
            _attendanceService.PopulateSessionDropdowns(vm);
            return View(vm);
        }

        [Permission(Permissions.ManageAttendance)]
        public async Task<IActionResult> Edit(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _attendanceService.GetSessionForEditAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            if (!await CanAccessScopeAsync(vm.AS_BatchId, vm.AS_SubjectId)) return Forbid();
            return View(vm);
        }

        [Permission(Permissions.ManageAttendance)]
        public async Task<IActionResult> MarkAttendance(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var session = await _attendanceService.GetSessionForEditAsync(id, CurrentTenantId);
            if (session == null) return NotFound();
            if (!await CanAccessScopeAsync(session.AS_BatchId, session.AS_SubjectId)) return Forbid();

            var vm = await _attendanceService.GetMarkAttendanceAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageAttendance)]
        public async Task<IActionResult> AddSession(AttendanceSessionFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError(AlertMessages.SessionExpired, 401);

            if (!await CanAccessScopeAsync(model.AS_BatchId, model.AS_SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                if (_deliveryService != null)
                {
                    var hol = await _deliveryService.CheckHolidayOnDateAsync(CurrentTenantId, model.AS_AttendanceDate);
                    if (!string.IsNullOrWhiteSpace(hol))
                        return this.JsonAlertWarning($"Attendance cannot be marked on a declared holiday ({hol}).", 422);
                }

                var result = await _attendanceService.CreateSessionAsync(model, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message, result.Id)
                    : this.JsonAlertWarning(result.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating attendance session for tenant {TenantId}", CurrentTenantId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageAttendance)]
        public async Task<IActionResult> EditSession(AttendanceSessionFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError(AlertMessages.SessionExpired, 401);

            if (!await CanAccessScopeAsync(model.AS_BatchId, model.AS_SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var result = await _attendanceService.UpdateSessionAsync(model, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message, result.Id)
                    : this.JsonAlertWarning(result.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating session {SessionId} for tenant {TenantId}", model?.AS_Id, CurrentTenantId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageAttendance)]
        public async Task<IActionResult> DeleteSession(Guid id)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError(AlertMessages.SessionExpired, 401);

            var existing = await _attendanceService.GetSessionForEditAsync(id, CurrentTenantId);
            if (existing == null) return this.JsonAlertError(AlertMessages.NotFound, 404);
            if (!await CanAccessScopeAsync(existing.AS_BatchId, existing.AS_SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var result = await _attendanceService.DeleteSessionAsync(id, CurrentTenantId);
                return result.Success ? this.JsonAlertSuccess(result.Message) : this.JsonAlertWarning(result.Message, 409);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting session {SessionId} for tenant {TenantId}", id, CurrentTenantId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageAttendance)]
        public async Task<IActionResult> SaveAttendance(AttendanceRecordSaveViewModel model)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError(AlertMessages.SessionExpired, 401);

            var existing = await _attendanceService.GetSessionForEditAsync(model.SessionId, CurrentTenantId);
            if (existing == null) return this.JsonAlertError(AlertMessages.NotFound, 404);
            if (!await CanAccessScopeAsync(existing.AS_BatchId, existing.AS_SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var result = await _attendanceService.SaveAttendanceAsync(model, CurrentTenantId);
                return result.Success ? this.JsonAlertSuccess(result.Message) : this.JsonAlertWarning(result.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving attendance for session {SessionId}", model?.SessionId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }
    }
}
