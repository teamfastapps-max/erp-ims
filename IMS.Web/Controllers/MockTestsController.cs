using System;
using System.Threading.Tasks;
using IMS.Helpers.Constants;
using IMS.Models.Common;
using IMS.Models.MockTest;
using IMS.Services.Interfaces;
using IMS.Web.Authorization;
using IMS.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace IMS.Web.Controllers
{
    [Authorize]
    public class MockTestsController : Controller
    {
        private readonly IMockTestService _mockTestService;
        private readonly IAcademicDeliveryService? _deliveryService;
        private readonly ILogger<MockTestsController> _logger;

        public MockTestsController(
            IMockTestService mockTestService,
            ILogger<MockTestsController> logger,
            IAcademicDeliveryService? deliveryService = null)
        {
            _mockTestService = mockTestService;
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

        [Permission(Permissions.ViewMockTests)]
        public async Task<IActionResult> Index(Guid? batchId, Guid? subjectId, string? status, string? search, int page = 1)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();

            var vm = await _mockTestService.GetListAsync(CurrentTenantId, batchId, subjectId, status, search, page, pageSize: 10);
            return View(vm);
        }

        [Permission(Permissions.ViewMockTests)]
        public async Task<IActionResult> Details(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();

            var vm = await _mockTestService.GetDetailsAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            if (!await CanAccessScopeAsync(vm.Test.MT_BatchId, vm.Test.MT_SubjectId)) return Forbid();
            return View(vm);
        }

        [Permission(Permissions.AddMockTests)]
        public async Task<IActionResult> Create()
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();

            var vm = await _mockTestService.GetEmptyFormAsync(CurrentTenantId);
            return View(vm);
        }

        [Permission(Permissions.UpdateMockTests)]
        public async Task<IActionResult> Edit(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();

            var vm = await _mockTestService.GetForEditAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            if (!await CanAccessScopeAsync(vm.MT_BatchId, vm.MT_SubjectId)) return Forbid();
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.AddMockTests)]
        public async Task<IActionResult> CreateAjax(MockTestFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError(AlertMessages.SessionExpired, 401);

            if (!await CanAccessScopeAsync(model.MT_BatchId, model.MT_SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var result = await _mockTestService.CreateAsync(model, CurrentTenantId);
                return result.Success ? this.JsonAlertSuccess(result.Message, result.Id) : this.JsonAlertWarning(result.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating mock test for tenant {TenantId}", CurrentTenantId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateMockTests)]
        public async Task<IActionResult> EditAjax(MockTestFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError(AlertMessages.SessionExpired, 401);

            if (!await CanAccessScopeAsync(model.MT_BatchId, model.MT_SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var result = await _mockTestService.UpdateAsync(model, CurrentTenantId);
                return result.Success ? this.JsonAlertSuccess(result.Message, result.Id) : this.JsonAlertWarning(result.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating mock test {Id}", model?.MT_Id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateMockTests)]
        public async Task<IActionResult> ToggleActiveAjax(Guid id, bool isActive)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError(AlertMessages.SessionExpired, 401);

            var existing = await _mockTestService.GetForEditAsync(id, CurrentTenantId);
            if (existing == null) return this.JsonAlertError(AlertMessages.NotFound, 404);
            if (!await CanAccessScopeAsync(existing.MT_BatchId, existing.MT_SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var result = await _mockTestService.ToggleActiveAsync(id, CurrentTenantId, isActive);
                return result.Success ? this.JsonAlertSuccess(result.Message) : this.JsonAlertWarning(result.Message, 409);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error toggling active for mock test {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.DeleteMockTests)]
        public async Task<IActionResult> DeleteAjax(Guid id)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError(AlertMessages.SessionExpired, 401);

            var existing = await _mockTestService.GetForEditAsync(id, CurrentTenantId);
            if (existing == null) return this.JsonAlertError(AlertMessages.NotFound, 404);
            if (!await CanAccessScopeAsync(existing.MT_BatchId, existing.MT_SubjectId))
                return this.JsonAlertError(AlertMessages.Forbidden, 403);

            try
            {
                var result = await _mockTestService.DeleteAsync(id, CurrentTenantId);
                return result.Success ? this.JsonAlertSuccess(result.Message) : this.JsonAlertWarning(result.Message, 409);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting mock test {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }
    }
}
