using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using IMS.Models.ViewModels;
using IMS.Services.Interfaces;
using IMS.Helpers.Constants;
using IMS.Models.Common;
using IMS.Web.Authorization;
using IMS.Web.Extensions;

namespace IMS.Web.Controllers
{
    [Authorize]
    public class ExpenseController : Controller
    {
        private readonly IExpenseService _expenseService;
        private readonly ILogger<ExpenseController> _logger;

        public ExpenseController(IExpenseService expenseService, ILogger<ExpenseController> logger)
        {
            _expenseService = expenseService;
            _logger = logger;
        }

        private Guid CurrentTenantId
        {
            get
            {
                var raw = User.FindFirst("tenant_id")?.Value;
                if (Guid.TryParse(raw, out var id) && id != Guid.Empty)
                    return id;
                return IMS.Helpers.Constants.HardcodedMasterData.CurrentTenantId;
            }
        }

        private Guid CurrentUserId
        {
            get
            {
                var raw = User.FindFirst("sub")?.Value ?? User.FindFirst("user_id")?.Value;
                return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
            }
        }

        [Permission(Permissions.ViewExpense)]
        public async Task<IActionResult> Index(string searchTerm, Guid? branchId, Guid? expenseCategoryId, int page = 1)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _expenseService.GetExpenseListAsync(
                CurrentTenantId, searchTerm, branchId, expenseCategoryId, page, pageSize: 10);
            return View(vm);
        }

        [Permission(Permissions.AddExpense)]
        public IActionResult Create()
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = new ExpenseFormViewModel();
            _expenseService.PopulateDropdowns(vm, CurrentTenantId);
            return View(vm);
        }

        [Permission(Permissions.UpdateExpense)]
        public async Task<IActionResult> Edit(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _expenseService.GetExpenseForEditAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [Permission(Permissions.ViewExpense)]
        public async Task<IActionResult> Details(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _expenseService.GetExpenseDetailsAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.AddExpense)]
        public async Task<IActionResult> AddExpense(ExpenseFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError("Your session has expired.", 401);
            try
            {
                var result = await _expenseService.CreateExpenseAsync(model, CurrentTenantId, CurrentUserId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message, result.Id)
                    : this.JsonAlertWarning(result.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating expense for tenant {TenantId}", CurrentTenantId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateExpense)]
        public async Task<IActionResult> EditExpense(ExpenseFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError("Your session has expired.", 401);
            try
            {
                var result = await _expenseService.UpdateExpenseAsync(model, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message, result.Id)
                    : this.JsonAlertWarning(result.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating expense {ExpenseId} for tenant {TenantId}", model?.EXP_Id, CurrentTenantId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.DeleteExpense)]
        public async Task<IActionResult> DeleteExpense(Guid id)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError("Your session has expired.", 401);
            try
            {
                var result = await _expenseService.DeleteExpenseAsync(id, CurrentTenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message, id)
                    : this.JsonAlertWarning(result.Message, 409);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting expense {ExpenseId} for tenant {TenantId}", id, CurrentTenantId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }
    }
}
