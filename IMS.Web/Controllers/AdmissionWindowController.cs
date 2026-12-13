using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using IMS.Helpers.Constants;
using IMS.Models.Academic;
using IMS.Models.Common;
using IMS.Services.Interfaces;
using IMS.Web.Authorization;
using IMS.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace IMS.Web.Controllers
{
    [Authorize]
    [Permission(Permissions.ManageAdmissionWindow)]
    public class AdmissionWindowController : Controller
    {
        private readonly IAdmissionWindowService _service;
        private readonly ILogger<AdmissionWindowController> _logger;

        public AdmissionWindowController(IAdmissionWindowService service, ILogger<AdmissionWindowController> logger)
        {
            _service = service;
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

        public async Task<IActionResult> Index(Guid? academicYearId = null, string? admissionType = null)
        {
            var vm = await _service.GetIndexViewModelAsync(CurrentTenantId, academicYearId, admissionType);
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> GetWindow(Guid id)
        {
            var form = await _service.GetFormAsync(CurrentTenantId, id);
            return form == null
                ? this.JsonAlertWarning("Admission window not found.", 404)
                : this.JsonAlertSuccess("Window loaded.", id, form);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(AdmissionWindowFormModel model)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Where(x => x.Value?.Errors.Count > 0)
                    .ToDictionary(k => k.Key, v => v.Value!.Errors.First().ErrorMessage);
                return this.JsonAlertValidation(errors);
            }

            try
            {
                var res = await _service.SaveWindowAsync(CurrentTenantId, model, User.ResolveUserId());
                if (!res.Success)
                {
                    int status = res.Message?.Contains("overlap", StringComparison.OrdinalIgnoreCase) == true ? 409 : 422;
                    return this.JsonAlertWarning(res.Message ?? AlertMessages.Validation, status);
                }
                return this.JsonAlertSuccess(res.Message ?? "Admission window saved successfully.", res.Id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving admission window");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Extend(Guid id, DateTime newEndDate)
        {
            try
            {
                var res = await _service.ExtendEndDateAsync(CurrentTenantId, id, newEndDate, User.ResolveUserId());
                return res.Success
                    ? this.JsonAlertSuccess(res.Message, id)
                    : this.JsonAlertWarning(res.Message, res.Message.Contains("overlap", StringComparison.OrdinalIgnoreCase) ? 409 : 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error extending admission window {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CloseEarly(Guid id)
        {
            try
            {
                var res = await _service.CloseEarlyAsync(CurrentTenantId, id, User.ResolveUserId());
                return res.Success ? this.JsonAlertSuccess(res.Message, id) : this.JsonAlertWarning(res.Message, 404);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error closing admission window {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Pause(Guid id, bool isPaused)
        {
            try
            {
                var res = await _service.SetPausedAsync(CurrentTenantId, id, isPaused, User.ResolveUserId());
                return res.Success ? this.JsonAlertSuccess(res.Message, id) : this.JsonAlertWarning(res.Message, 404);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error pausing/resuming admission window {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleActive(Guid id, bool isActive)
        {
            try
            {
                var res = await _service.SetActiveAsync(CurrentTenantId, id, isActive, User.ResolveUserId());
                return res.Success ? this.JsonAlertSuccess(res.Message, id) : this.JsonAlertWarning(res.Message, 404);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error toggling active state for admission window {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(Guid id)
        {
            try
            {
                var res = await _service.DeleteWindowAsync(CurrentTenantId, id, User.ResolveUserId());
                return res.Success ? this.JsonAlertSuccess(res.Message, id) : this.JsonAlertWarning(res.Message, 404);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting admission window {Id}", id);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CopyFromSession(Guid sourceYearId, Guid targetYearId)
        {
            try
            {
                var res = await _service.CopyFromSessionAsync(CurrentTenantId, sourceYearId, targetYearId, User.ResolveUserId());
                return res.Success ? this.JsonAlertSuccess(res.Message) : this.JsonAlertWarning(res.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error copying admission windows across sessions");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SavePolicySettings(AdmissionWindowPolicySettings settings)
        {
            try
            {
                var res = await _service.SavePolicySettingsAsync(CurrentTenantId, settings);
                return res.Success ? this.JsonAlertSuccess(res.Message) : this.JsonAlertWarning(res.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving admission window policy settings");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        public async Task<IActionResult> OverridesReport(
            Guid? academicYearId = null, string? admissionType = null, DateTime? fromDate = null, DateTime? toDate = null)
        {
            var vm = await _service.GetOverridesReportAsync(CurrentTenantId, academicYearId, admissionType, fromDate, toDate);
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> ExportOverridesCsv(
            Guid? academicYearId = null, string? admissionType = null, DateTime? fromDate = null, DateTime? toDate = null)
        {
            var csv = await _service.ExportOverridesCsvAsync(CurrentTenantId, academicYearId, admissionType, fromDate, toDate);
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
            return File(bytes, "text/csv; charset=utf-8", $"admission-window-overrides-{DateTime.UtcNow:yyyyMMdd}.csv");
        }
    }
}
