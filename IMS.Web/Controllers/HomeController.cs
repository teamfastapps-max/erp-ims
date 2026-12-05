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
        public IActionResult Index()
        {
            if (!User.Identity.IsAuthenticated)
            {
                return View(); 
            }
            return RedirectToAction("Dashboard");
        }

        //[Authorize(Roles = AppRoles.TenantAdmin)]
        [Authorize]
        [Permission(Permissions.ViewDashboard)]
        public async Task<IActionResult> Dashboard([FromServices] IExamService examService)
        {
            var user = User.Identity?.Name;
            var roles = !string.IsNullOrEmpty(user) ? await _redis.GetUserFieldAsync(user, "roles") : string.Empty;
            ViewBag.RedisRoles = roles;

            var tenantRaw = User.FindFirst("tenant_id")?.Value;
            var tenantId = Guid.TryParse(tenantRaw, out var tid) && tid != Guid.Empty ? tid : HardcodedMasterData.CurrentTenantId;
            var userRaw = User.FindFirst("user_id")?.Value ?? User.FindFirst("sub")?.Value;
            var userId = Guid.TryParse(userRaw, out var uid) ? uid : Guid.Empty;
            bool isAdmin = User.IsInRole(AppRoles.TenantAdmin) || User.IsInRole("SYSTEM_ADMIN") ||
                           string.Equals(roles, AppRoles.TenantAdmin, StringComparison.OrdinalIgnoreCase);

            ViewBag.ExamDashboard = await examService.GetDashboardSummaryAsync(tenantId, isAdmin ? null : userId);
            return View();
        }

        //[Permission(Permissions.ReadVendor)]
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
        public IActionResult About() => View();

        [AllowAnonymous]
        public IActionResult Academics() => View();

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Admission()
        {
            var vm = new IMS.Models.ViewModels.AdmissionApplicationFormViewModel();
            return View(vm);
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApplyAdmission(
            IMS.Models.ViewModels.AdmissionApplicationFormViewModel model,
            [FromServices] IAdmissionApplicationService admissionService,
            [FromServices] INotificationService notificationService,
            [FromServices] IMasterService masterService,
            [FromServices] ILogger<HomeController> logger)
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

                if (!model.AA_AcademicYearId.HasValue || model.AA_AcademicYearId == Guid.Empty)
                {
                    model.AA_AcademicYearId = new Guid("33333333-3333-3333-3333-333333333303");
                    ModelState.Remove("AA_AcademicYearId");
                }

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

                var result = model.SaveAsDraft
                    ? await admissionService.SaveDraftAsync(model, tenantId)
                    : await admissionService.CreateAsync(model, tenantId);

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

                if (isAjax) return this.JsonAlertWarning(result.Message ?? "Failed to save application.", 422);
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
            [FromServices] ILogger<HomeController> logger)
        {
            try
            {
                model.SaveAsDraft = true;
                var tenantId = HardcodedMasterData.CurrentTenantId;
                var result = await admissionService.SaveDraftAsync(model, tenantId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? "Draft saved.", result.Id, result.Data)
                    : this.JsonAlertWarning(result.Message ?? "Unable to save draft.", 422);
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
        public IActionResult Notices() => View();

        [AllowAnonymous]
        public IActionResult Gallery() => View();

        [AllowAnonymous]
        public IActionResult Calendar() => View();

        [AllowAnonymous]
        public IActionResult Contact() => View();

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
