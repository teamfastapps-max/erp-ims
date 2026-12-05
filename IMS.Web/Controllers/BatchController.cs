using System;
using System.Data.SqlClient;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using IMS.Helpers.Constants;
using IMS.Models.Common;
using IMS.Models.ViewModels;
using IMS.Services.Interfaces;
using IMS.Web.Authorization;
using IMS.Web.Extensions;

namespace IMS.Web.Controllers
{
    [Authorize]
    public class BatchController : Controller
    {
        private readonly IBatchService _batchService;
        private readonly ILogger<BatchController> _logger;

        public BatchController(IBatchService batchService, ILogger<BatchController> logger)
        {
            _batchService = batchService;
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

        [Permission(Permissions.ViewBatch)]
        public async Task<IActionResult> Index(string searchTerm, Guid? branchId, Guid? courseId,
            Guid? academicYearId, string status, int page = 1)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _batchService.GetBatchListAsync(
                CurrentTenantId, searchTerm, branchId, courseId, academicYearId, status, page, pageSize: 10);
            return View(vm);
        }

        [Permission(Permissions.AddBatch)]
        public IActionResult Create()
        {
            var vm = new BatchFormViewModel();
            _batchService.PopulateDropdowns(vm);
            return View(vm);
        }

        [Permission(Permissions.UpdateBatch)]
        public async Task<IActionResult> Edit(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _batchService.GetBatchForEditAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [Permission(Permissions.ViewBatch)]
        public async Task<IActionResult> Details(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _batchService.GetBatchDetailsAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.AddBatch)]
        public async Task<IActionResult> AddBatch(BatchFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError("Your session has expired.", 401);
            try
            {
                var result = await _batchService.CreateBatchAsync(model, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message, result.Id)
                    : this.JsonAlertWarning(result.Message, result.Message?.Contains("already", StringComparison.OrdinalIgnoreCase) == true ? 409 : 422);
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error creating batch for tenant {TenantId}", CurrentTenantId);
                return this.JsonFromSqlException(ex, "Batch");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating batch for tenant {TenantId}", CurrentTenantId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateBatch)]
        public async Task<IActionResult> EditBatch(BatchFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError("Your session has expired.", 401);
            try
            {
                var result = await _batchService.UpdateBatchAsync(model, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message, result.Id)
                    : this.JsonAlertWarning(result.Message, result.Message?.Contains("already", StringComparison.OrdinalIgnoreCase) == true ? 409 : 422);
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error updating batch {BatchId} for tenant {TenantId}", model?.BT_Id, CurrentTenantId);
                return this.JsonFromSqlException(ex, "Batch");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating batch {BatchId} for tenant {TenantId}", model?.BT_Id, CurrentTenantId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.DeleteBatch)]
        public async Task<IActionResult> DeleteBatch(Guid id)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError("Your session has expired.", 401);
            try
            {
                var result = await _batchService.DeleteBatchAsync(id, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message, id)
                    : this.JsonAlertWarning(result.Message, 409);
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error deleting batch {BatchId} for tenant {TenantId}", id, CurrentTenantId);
                return this.JsonFromSqlException(ex, "Batch");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting batch {BatchId} for tenant {TenantId}", id, CurrentTenantId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }
    }
}
