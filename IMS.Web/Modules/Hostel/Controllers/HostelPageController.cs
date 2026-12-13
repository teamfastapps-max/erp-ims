using System;
using System.Security.Claims;
using System.Threading.Tasks;
using IMS.Helpers.Constants;
using IMS.Helpers.Modules.Hostel;
using IMS.Models.Modules.Hostel;
using IMS.Services.Modules.Hostel;
using IMS.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Modules.Hostel.Controllers
{
    [Authorize(AuthenticationSchemes = "Cookies,StudentPortalAuth")]
    [Route("hostel")]
    public class HostelPageController : Controller
    {
        private readonly IHostelService _service;

        public HostelPageController(IHostelService service) => _service = service;

        private Guid CurrentTenantId
        {
            get
            {
                var raw = User?.FindFirst("tenant_id")?.Value ?? User?.FindFirst("TenantId")?.Value;
                return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : HardcodedMasterData.CurrentTenantId;
            }
        }

        internal static async Task<HostelUserContext> BuildContextAsync(ClaimsPrincipal user, HttpContext httpContext, IHostelService service, Guid tenantId)
        {
            if (user?.Identity?.IsAuthenticated != true)
                return new HostelUserContext();

            var roleName = user.FindFirst("custom_role_name")?.Value ?? string.Empty;
            var rolesClaim = user.FindFirst("roles")?.Value ?? string.Empty;

            bool isAdminOrWarden = user.IsAcademicAdmin()
                || user.IsInRole("WARDEN")
                || roleName.Contains("Warden", StringComparison.OrdinalIgnoreCase)
                || roleName.Contains("HostelAdmin", StringComparison.OrdinalIgnoreCase)
                || user.HasEffectivePermission(HostelPermissions.Admin, httpContext);

            bool isStudent = !isAdminOrWarden && (
                user.IsInRole("STUDENT")
                || user.IsInRole("GUARDIAN")
                || roleName.Contains("Student", StringComparison.OrdinalIgnoreCase)
                || user.HasEffectivePermission(HostelPermissions.StudentReadOnly, httpContext));

            bool isAccountant = !isAdminOrWarden && !isStudent && (
                user.IsInRole("ACCOUNTANT")
                || roleName.Contains("Accountant", StringComparison.OrdinalIgnoreCase)
                || rolesClaim.Contains("Accountant", StringComparison.OrdinalIgnoreCase)
                || user.HasEffectivePermission(HostelPermissions.Accountant, httpContext));

            var email = user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirst("email")?.Value ?? string.Empty;
            Guid? ownStudentId = isStudent ? await service.ResolveOwnHostelStudentIdAsync(tenantId, email) : null;

            return new HostelUserContext
            {
                UserId = user.ResolveUserId(),
                UserName = user.Identity?.Name ?? user.FindFirst("preferred_username")?.Value ?? "User",
                Email = email,
                IsAdminOrWarden = isAdminOrWarden,
                IsAccountant = isAccountant,
                IsStudent = isStudent,
                OwnHostelStudentId = ownStudentId
            };
        }

        private Task<HostelUserContext> CurrentCtxAsync() => BuildContextAsync(User, HttpContext, _service, CurrentTenantId);

        private IActionResult Denied(string msg)
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            this.SetFlashAlert("error", msg, "Access Denied");
            return View("~/Views/Home/AccessDenied.cshtml");
        }

        // Public application page
        [AllowAnonymous]
        [HttpGet("apply")]
        public async Task<IActionResult> Apply()
        {
            var settings = await _service.GetSettingsAsync(HardcodedMasterData.CurrentTenantId);
            return View("~/Modules/Hostel/Views/Apply.cshtml", settings);
        }

        [HttpGet("")]
        [HttpGet("dashboard")]
        public async Task<IActionResult> Dashboard()
        {
            var ctx = await CurrentCtxAsync();
            if (ctx.IsStudent) return RedirectToAction(nameof(Students));
            if (!ctx.CanReadDirectory) return Denied("You do not have permission to view Hostel Dashboard.");
            return View("~/Modules/Hostel/Views/Dashboard.cshtml", await _service.GetPageContextAsync(CurrentTenantId, ctx));
        }

        [HttpGet("applications")]
        public async Task<IActionResult> Applications()
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanManageOperations) return Denied("Only Hostel Admin / Warden can review applications.");
            return View("~/Modules/Hostel/Views/Applications.cshtml", await _service.GetPageContextAsync(CurrentTenantId, ctx));
        }

        [HttpGet("students")]
        public async Task<IActionResult> Students()
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanReadDirectory && !ctx.IsStudent) return Denied("Permission denied.");
            return View("~/Modules/Hostel/Views/Students.cshtml", await _service.GetPageContextAsync(CurrentTenantId, ctx));
        }

        [HttpGet("rooms")]
        public async Task<IActionResult> Rooms()
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanManageOperations) return Denied("Only Hostel Admin / Warden can manage blocks, rooms, and beds.");
            return View("~/Modules/Hostel/Views/Rooms.cshtml", await _service.GetPageContextAsync(CurrentTenantId, ctx));
        }

        [HttpGet("invoices")]
        public async Task<IActionResult> Invoices()
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanManageFinance && !ctx.IsStudent) return Denied("Permission denied.");
            return View("~/Modules/Hostel/Views/Invoices.cshtml", await _service.GetPageContextAsync(CurrentTenantId, ctx));
        }

        [HttpGet("expenses")]
        public async Task<IActionResult> Expenses()
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanManageFinance) return Denied("Only Admin / Warden or Accountant can manage student hostel expenses.");
            return View("~/Modules/Hostel/Views/Expenses.cshtml", await _service.GetPageContextAsync(CurrentTenantId, ctx));
        }

        [HttpGet("reports")]
        public async Task<IActionResult> Reports()
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanManageFinance) return Denied("Only Admin / Warden or Accountant can view hostel reports.");
            return View("~/Modules/Hostel/Views/Reports.cshtml", await _service.GetPageContextAsync(CurrentTenantId, ctx));
        }

        [HttpGet("settings")]
        public async Task<IActionResult> Settings()
        {
            var ctx = await CurrentCtxAsync();
            if (!ctx.CanManageOperations && !ctx.CanManageFinance) return Denied("Permission denied.");
            return View("~/Modules/Hostel/Views/Settings.cshtml", await _service.GetPageContextAsync(CurrentTenantId, ctx));
        }
    }
}
