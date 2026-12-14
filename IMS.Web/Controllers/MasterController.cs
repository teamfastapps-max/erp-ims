// IMS.Web/Controllers/MasterController.cs
using System;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using IMS.Helpers.Constants;
using IMS.Models.Common;
using IMS.Models.Common.Master;
using IMS.Services.Interfaces;
using IMS.Web.Authorization;
using IMS.Web.Extensions;
using IMS.Web.Models;

namespace IMS.Web.Controllers
{
    /// <summary>
    /// Generic controller serving all master/lookup entities.
    /// Route: /Master/{entityType}
    /// </summary>
    [Authorize]
    [Route("Master")]
    public class MasterController : Controller
    {
        private readonly IMasterService _masterService;

        public MasterController(IMasterService masterService)
        {
            _masterService = masterService;
        }

        private Guid CurrentTenantId
        {
            get
            {
                var raw = User.FindFirst("tenant_id")?.Value;
                return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : HardcodedMasterData.CurrentTenantId;
            }
        }

        private Guid CurrentUserId
        {
            get
            {
                var raw = User.FindFirst("user_id")?.Value ?? User.FindFirst("sub")?.Value;
                return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
            }
        }

        [HttpGet("")]
        [Permission(Permissions.ViewMaster)]
        public IActionResult Menu()
        {
            var menuConfigs = MasterConfigRegistry.GetMenuConfigs();
            return View("Menu", menuConfigs);
        }

        [HttpGet("{entityType}")]
        [Permission(Permissions.ViewMaster)]
        public IActionResult Index(string entityType)
        {
            if (string.Equals(entityType, "Batch", StringComparison.OrdinalIgnoreCase))
                return RedirectToAction("Index", "Batch");

            if (string.Equals(entityType, "FeeStructure", StringComparison.OrdinalIgnoreCase))
                return RedirectToAction("Index", "Fees");

            var config = MasterConfigRegistry.GetByEntityType(entityType);
            if (config == null || !config.IsVisibleInMenu)
                return NotFound();

            ViewBag.Config = config;
            return View(config);
        }

        [HttpGet("{entityType}/List")]
        [Permission(Permissions.ViewMaster)]
        public IActionResult List(string entityType)
        {
            var config = MasterConfigRegistry.GetByEntityType(entityType);
            if (config == null)
                return this.JsonAlertWarning(AlertMessages.NotFound, StatusCodes.Status404NotFound);

            var data = _masterService.GetAll(entityType, CurrentTenantId);
            return this.JsonAlertSuccess("Loaded successfully.", data: data);
        }

        [HttpGet("{entityType}/{id:guid}")]
        [Permission(Permissions.ViewMaster)]
        public IActionResult GetById(string entityType, Guid id)
        {
            var config = MasterConfigRegistry.GetByEntityType(entityType);
            if (config == null)
                return this.JsonAlertWarning(AlertMessages.NotFound, StatusCodes.Status404NotFound);

            var record = _masterService.GetById(entityType, id, CurrentTenantId);
            if (record == null)
                return this.JsonAlertWarning(AlertMessages.NotFound, StatusCodes.Status404NotFound);

            return this.JsonAlertSuccess("Record loaded.", id: id, data: record);
        }

        [HttpPost("{entityType}")]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageMaster)]
        public IActionResult Create(string entityType, [FromBody] MasterFormViewModel model)
        {
            if (model?.Values == null)
                return this.JsonAlertWarning(AlertMessages.Validation, StatusCodes.Status400BadRequest);

            var result = _masterService.CreateWithAlert(entityType, model.Values, CurrentTenantId, CurrentUserId);
            if (!result.Success)
            {
                var code = result.IsConflict ? StatusCodes.Status409Conflict
                    : result.IsValidationFailure ? StatusCodes.Status422UnprocessableEntity
                    : StatusCodes.Status400BadRequest;
                Response.StatusCode = code;
                return Json(result.ToApiResponse());
            }

            return Json(result.ToApiResponse());
        }

        [HttpPut("{entityType}/{id:guid}")]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageMaster)]
        public IActionResult Update(string entityType, Guid id, [FromBody] MasterFormViewModel model)
        {
            if (model?.Values == null)
                return this.JsonAlertWarning(AlertMessages.Validation, StatusCodes.Status400BadRequest);

            var result = _masterService.UpdateWithAlert(entityType, id, model.Values, CurrentTenantId, CurrentUserId);
            if (!result.Success)
            {
                var code = result.IsNotFound ? StatusCodes.Status404NotFound
                    : result.IsConflict ? StatusCodes.Status409Conflict
                    : result.IsValidationFailure ? StatusCodes.Status422UnprocessableEntity
                    : StatusCodes.Status400BadRequest;
                Response.StatusCode = code;
                return Json(result.ToApiResponse());
            }

            return Json(result.ToApiResponse());
        }

        [HttpDelete("{entityType}/{id:guid}")]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageMaster)]
        public IActionResult Delete(string entityType, Guid id)
        {
            var result = _masterService.DeleteWithAlert(entityType, id, CurrentTenantId);
            if (!result.Success)
            {
                var code = result.IsNotFound ? StatusCodes.Status404NotFound
                    : result.IsConflict ? StatusCodes.Status409Conflict
                    : StatusCodes.Status400BadRequest;
                Response.StatusCode = code;
                return Json(result.ToApiResponse());
            }

            return Json(result.ToApiResponse());
        }

        [HttpPost("{entityType}/{id:guid}/ToggleStatus")]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageMaster)]
        public IActionResult ToggleStatus(string entityType, Guid id)
        {
            var result = _masterService.ToggleStatusWithAlert(entityType, id, CurrentTenantId);
            if (!result.Success)
            {
                Response.StatusCode = result.IsNotFound ? StatusCodes.Status404NotFound : StatusCodes.Status400BadRequest;
                return Json(result.ToApiResponse());
            }

            return Json(result.ToApiResponse());
        }
    }
}
