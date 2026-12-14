using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using IMS.Web.Extensions;
using IMS.Models.Common;
using StackExchange.Redis;
using System.Diagnostics;
using IMS.Helpers.Constants;
using IMS.Services;
using IMS.Services.Interfaces;
using IMS.Web.Authorization;
using IMS.Web.Models;

namespace IMS.Web.Controllers
{
    public class HomeController : Controller
    {

        private readonly IUserSessionService _sessionService;
        private readonly IRedisService _redis;

        public HomeController(IUserSessionService sessionService, IRedisService redis)
        {
            _sessionService = sessionService;
            _redis = redis;
        }
        private static Guid ResolveSiteTenantId(IConfiguration config)
        {
            var cfg = config["AppSettings:TenantId"];
            return Guid.TryParse(cfg, out var tid) && tid != Guid.Empty ? tid : HardcodedMasterData.CurrentTenantId;
        }

        public async Task<IActionResult> Index(
            [FromServices] ITenantWebsiteService websiteService,
            [FromServices] IConfiguration config)
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Dashboard");
            }

            var vm = await websiteService.GetPublicHomeDataAsync(ResolveSiteTenantId(config));
            return View(vm);
        }

        //[Authorize(Roles = AppRoles.TenantAdmin)]
        [Authorize]
        [Permission(Permissions.ViewDashboard)]
        public async Task<IActionResult> Dashboard(
            [FromServices] IExamService examService,
            [FromServices] IAdminDashboardService dashboardService,
            [FromServices] IConfiguration config,
            [FromServices] IAdmissionWindowService? windowService = null)
        {
            var tenantRaw = User.FindFirst("tenant_id")?.Value;
            var tenantId = Guid.TryParse(tenantRaw, out var tid) && tid != Guid.Empty ? tid : ResolveSiteTenantId(config);
            var userRaw = User.FindFirst("user_id")?.Value ?? User.FindFirst("sub")?.Value;
            var userId = Guid.TryParse(userRaw, out var uid) ? uid : Guid.Empty;
            bool isAdmin = User.IsInRole(AppRoles.TenantAdmin) || User.IsInRole("SYSTEM_ADMIN");

            var examTask = examService.GetDashboardSummaryAsync(tenantId, isAdmin ? null : userId);
            var dashTask = dashboardService.GetSummaryAsync(tenantId);
            var windowTask = windowService != null
                ? windowService.GetDashboardSummaryAsync(tenantId, notifyClosingSoon: isAdmin)
                : Task.FromResult<IMS.Models.Academic.AdmissionDashboardSummaryViewModel?>(null);

            await Task.WhenAll(examTask, dashTask, windowTask);

            ViewBag.ExamDashboard = await examTask;
            if (windowService != null)
                ViewBag.AdmissionWindowDashboard = await windowTask;

            return View(await dashTask);
        }

        [Authorize(Roles = AppRoles.TenantAdmin)]
        public IActionResult AdminPage()
        {
            return Content("Only TENANT_ADMIN can see this");
        }

        public IActionResult Login()
        {
            return Challenge(new AuthenticationProperties
            {
                RedirectUri = "/Home/Dashboard"
            });
        }
       
        public async Task<IActionResult> Logout()
        {
            var username = User.Identity?.Name;
            await _sessionService.RemoveUserSessionAsync(username);

            return SignOut(new AuthenticationProperties { RedirectUri = Url.Action("Index", "Home") },OpenIdConnectDefaults.AuthenticationScheme,CookieAuthenticationDefaults.AuthenticationScheme);
        }
        [AllowAnonymous]
        public IActionResult AccessDenied()
        {
            return View();
        }
        [AllowAnonymous]
        public async Task<IActionResult> About(
            [FromServices] ITenantWebsiteService websiteService,
            [FromServices] IConfiguration config)
        {
            var site = await websiteService.GetByTenantIdAsync(ResolveSiteTenantId(config));
            return View(site);
        }

        [AllowAnonymous]
        public async Task<IActionResult> Academics(
            [FromServices] ITenantWebsiteService websiteService,
            [FromServices] IConfiguration config)
        {
            var vm = await websiteService.GetPublicAcademicsAsync(ResolveSiteTenantId(config));
            return View(vm);
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> Admission(
            [FromServices] IAdmissionWindowService? windowService = null,
            Guid? academicYearId = null,
            string? admissionType = null)
        {
            var tenantId = HardcodedMasterData.CurrentTenantId;
            var vm = new IMS.Models.ViewModels.AdmissionApplicationFormViewModel
            {
                AA_AdmissionType = string.IsNullOrWhiteSpace(admissionType) ? "New Admission" : admissionType,
                AA_AcademicYearId = academicYearId
            };
            if (windowService != null)
            {
                var targetSession = academicYearId ?? await windowService.ResolveDefaultAcademicYearIdAsync(tenantId);
                vm.AA_AcademicYearId = targetSession;
                var newCheck = await windowService.CheckAsync(tenantId, targetSession, "NEW", null);
                var reCheck = await windowService.CheckAsync(tenantId, targetSession, "READMISSION", null);
                ViewBag.NewWindowStatus = newCheck;
                ViewBag.ReadmissionWindowStatus = reCheck;
                vm.WindowStatus = vm.AA_AdmissionType.Contains("Re", StringComparison.OrdinalIgnoreCase) ? reCheck : newCheck;
            }
            return View(vm);
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> GetPublicWindowStatus(
            Guid? academicYearId, string? admissionType,
            [FromServices] IAdmissionWindowService? windowService = null)
        {
            if (windowService == null)
                return this.JsonAlertSuccess("Open", null, new { allowed = true });

            var check = await windowService.CheckAsync(HardcodedMasterData.CurrentTenantId, academicYearId, admissionType ?? "NEW", null);
            return this.JsonAlertSuccess("Window status loaded.", check.Window?.AW_Id, check);
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApplyAdmission(
            IMS.Models.ViewModels.AdmissionApplicationFormViewModel model,
            [FromServices] IAdmissionApplicationService admissionService,
            [FromServices] INotificationService notificationService,
            [FromServices] IMasterService masterService,
            [FromServices] ILogger<HomeController> logger,
            [FromServices] IAdmissionWindowService? windowService = null)
        {
            var isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest" || 
                         Request.ContentType?.Contains("application/json") == true ||
                         Request.Headers["Accept"].ToString().Contains("application/json");

            try
            {
                if (!model.AA_BranchId.HasValue || model.AA_BranchId == Guid.Empty)
                {
                    model.AA_BranchId = HardcodedMasterData.Branches[0].Id;
                    ModelState.Remove("AA_BranchId");
                }

                var tenantId = HardcodedMasterData.CurrentTenantId;
                if (User.Identity?.IsAuthenticated == true)
                {
                    var raw = User.FindFirst("tenant_id")?.Value;
                    if (Guid.TryParse(raw, out var tId) && tId != Guid.Empty) tenantId = tId;
                }
                else if (model.AA_BranchId.HasValue && model.AA_BranchId != Guid.Empty)
                {
                    try
                    {
                        var branchObj = masterService.GetById("Branch", model.AA_BranchId.Value);
                        if (branchObj != null && branchObj.TryGetValue("B_TenantId", out var bTenant) && Guid.TryParse(bTenant?.ToString(), out var branchTenant) && branchTenant != Guid.Empty)
                            tenantId = branchTenant;
                    }
                    catch { }
                }

                if ((!model.AA_AcademicYearId.HasValue || model.AA_AcademicYearId == Guid.Empty) && windowService != null)
                {
                    var defaultYearId = await windowService.ResolveDefaultAcademicYearIdAsync(tenantId);
                    if (defaultYearId.HasValue)
                    {
                        model.AA_AcademicYearId = defaultYearId.Value;
                        ModelState.Remove("AA_AcademicYearId");
                    }
                }

                // Public/anonymous portal never permits override flags
                model.WindowOverrideRequested = false;
                model.WindowOverrideReason = null;

                if (!ModelState.IsValid && !model.SaveAsDraft)
                {
                    var errors = ModelState
                        .Where(x => x.Value?.Errors.Count > 0)
                        .ToDictionary(
                            k => k.Key,
                            v => v.Value!.Errors.Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "Invalid value."
                        );
                    if (isAjax) return this.JsonAlertValidation(errors);
                    return View("Admission", model);
                }

                var result = model.SaveAsDraft
                    ? await admissionService.SaveDraftAsync(model, tenantId, Guid.Empty, new IMS.Models.Academic.AdmissionWindowUserContext())
                    : await admissionService.CreateAsync(model, tenantId, Guid.Empty, new IMS.Models.Academic.AdmissionWindowUserContext());

                if (result.Success)
                {
                    var appNo = model.AA_ApplicationNumber;
                    if (result.Data != null)
                    {
                        var prop = result.Data.GetType().GetProperty("applicationNumber");
                        if (prop != null) appNo = prop.GetValue(result.Data)?.ToString() ?? appNo;
                    }

                    if (!model.SaveAsDraft)
                    {
                        try
                        {
                            await notificationService.RaiseNotificationAsync(
                                tenantId,
                                "ADMISSION_SUBMITTED",
                                $"New Admission Application: {model.AA_FirstName} {model.AA_LastName}",
                                $"Application #{appNo} submitted for review.",
                                "/AdmissionApplication",
                                "TENANT_ADMIN",
                                null,
                                model.AA_Email
                            );
                        }
                        catch (Exception notifEx)
                        {
                            logger.LogWarning(notifEx, "Notification delivery skipped for {AppNum}", appNo);
                        }
                    }

                    if (isAjax)
                    {
                        return this.JsonAlertSuccess(
                            result.Message ?? $"Application saved. Reference Number: {appNo}",
                            result.Id,
                            new { applicationNumber = appNo, isDraft = model.SaveAsDraft });
                    }

                    this.SetFlashAlert("success", $"Your application has been received! Reference Number: {appNo}.");
                    return RedirectToAction(nameof(Admission));
                }

                if (isAjax)
                {
                    int status = 422;
                    if (result.Data != null)
                    {
                        var prop = result.Data.GetType().GetProperty("httpStatusCode");
                        if (prop?.GetValue(result.Data) is int code && code >= 400) status = code;
                    }
                    return status == 403
                        ? this.JsonAlertError(result.Message ?? "Admission window is closed.", 403)
                        : this.JsonAlertWarning(result.Message ?? "Failed to save application.", status);
                }
                ModelState.AddModelError(string.Empty, result.Message ?? "Failed to submit application. Please try again.");
                return View("Admission", model);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error submitting public admission application");
                if (isAjax) return this.JsonAlertError(AlertMessages.Failed, 500);
                ModelState.AddModelError(string.Empty, AlertMessages.Failed);
                return View("Admission", model);
            }
        }

        [AllowAnonymous]
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SavePublicDraft(
            IMS.Models.ViewModels.AdmissionApplicationFormViewModel model,
            [FromServices] IAdmissionApplicationService admissionService,
            [FromServices] ILogger<HomeController> logger,
            [FromServices] IAdmissionWindowService? windowService = null)
        {
            try
            {
                model.SaveAsDraft = true;
                model.WindowOverrideRequested = false;
                model.WindowOverrideReason = null;
                var tenantId = HardcodedMasterData.CurrentTenantId;
                if ((!model.AA_AcademicYearId.HasValue || model.AA_AcademicYearId == Guid.Empty) && windowService != null)
                    model.AA_AcademicYearId = await windowService.ResolveDefaultAcademicYearIdAsync(tenantId);

                var result = await admissionService.SaveDraftAsync(model, tenantId, Guid.Empty, new IMS.Models.Academic.AdmissionWindowUserContext());
                if (result.Success)
                    return this.JsonAlertSuccess(result.Message ?? "Draft saved.", result.Id, result.Data);

                int status = 422;
                if (result.Data != null)
                {
                    var prop = result.Data.GetType().GetProperty("httpStatusCode");
                    if (prop?.GetValue(result.Data) is int code && code >= 400) status = code;
                }
                return status == 403
                    ? this.JsonAlertError(result.Message ?? "Admission window is closed.", 403)
                    : this.JsonAlertWarning(result.Message ?? "Unable to save draft.", status);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error saving public draft");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> GetPublicFeeEstimate(
            Guid? courseId, Guid? academicYearId, string? admissionType, bool requiresTransport, bool requiresHostel,
            [FromServices] IAdmissionApplicationService admissionService)
        {
            var bd = await admissionService.CalculateAdmissionFeeAsync(
                HardcodedMasterData.CurrentTenantId, null, null, academicYearId, courseId, null, null,
                admissionType ?? "New Admission", requiresTransport, requiresHostel, "Full");
            if (bd == null) return this.JsonAlertWarning("Fee structure not configured for selection.", 404);
            return this.JsonAlertSuccess("Fee estimate loaded.", bd.FeeStructureId, bd);
        }

        [AllowAnonymous]
        public async Task<IActionResult> TrackAdmission(
            string appNumber, 
            string phone, 
            [FromServices] IAdmissionApplicationService admissionService)
        {
            if (string.IsNullOrWhiteSpace(appNumber))
            {
                return View();
            }

            var app = await admissionService.GetDetailsByNumberAsync(appNumber, phone);
            ViewBag.SearchAttempted = true;
            ViewBag.AppNumber = appNumber;
            ViewBag.Phone = phone;
            return View(app);
        }

        [AllowAnonymous]
        [HttpPost]
        public async Task<IActionResult> TrackAdmissionStatus(
            string appNumber, 
            string phone, 
            [FromServices] IAdmissionApplicationService admissionService)
        {
            if (string.IsNullOrWhiteSpace(appNumber))
                return this.JsonAlertWarning("Please enter an Application Reference Number.", 422);

            var app = await admissionService.GetDetailsByNumberAsync(appNumber, phone);
            if (app == null)
                return this.JsonAlertWarning("No application found matching the provided reference number.", 404);

            return this.JsonAlertSuccess("Application status loaded.", app.AA_Id, new {
                    id = app.AA_Id,
                    applicationNumber = app.AA_ApplicationNumber,
                    fullName = app.FullName,
                    phone = app.AA_Phone,
                    email = app.AA_Email,
                    status = app.AA_Status,
                    admissionType = app.AA_AdmissionType,
                    branchName = app.BranchName,
                    className = app.ClassName,
                    courseName = app.CourseName,
                    academicYear = app.AcademicYearName,
                    submittedAt = app.AA_SubmittedAt?.ToString("dd-MMM-yyyy hh:mm tt") ?? "-",
                    reviewedAt = app.AA_ReviewedAt?.ToString("dd-MMM-yyyy hh:mm tt") ?? "-",
                    notes = app.AA_Notes,
                    studentCode = app.AdmittedStudentCode,
                    photoUrl = app.AA_StudentPhotoUrl
                });
        }

        [AllowAnonymous]
        public async Task<IActionResult> Notices(
            [FromServices] ITenantWebsiteService websiteService,
            [FromServices] IConfiguration config)
        {
            var vm = await websiteService.GetPublicNoticesAsync(ResolveSiteTenantId(config));
            return View(vm);
        }

        [AllowAnonymous]
        public async Task<IActionResult> Gallery(
            [FromServices] ITenantWebsiteService websiteService,
            [FromServices] IConfiguration config)
        {
            var site = await websiteService.GetByTenantIdAsync(ResolveSiteTenantId(config));
            return View(site);
        }

        [AllowAnonymous]
        public IActionResult Calendar() => View();

        [AllowAnonymous]
        public async Task<IActionResult> Contact(
            [FromServices] ITenantWebsiteService websiteService,
            [FromServices] IConfiguration config)
        {
            var site = await websiteService.GetByTenantIdAsync(ResolveSiteTenantId(config));
            return View(site);
        }

        [AllowAnonymous]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel
            {
                RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier
            });
        }
    }
}
