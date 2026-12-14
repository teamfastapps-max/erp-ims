using System;
using System.Linq;
using System.Threading.Tasks;
using IMS.Models.Common;
using IMS.Models.Modules.Admission;
using IMS.Services.Modules.Admission.UseCases;
using IMS.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Modules.Admission.Controllers
{
    /// <summary>
    /// Applicant & Parent Portal controller for the 5-step application stepper, draft auto-save,
    /// status tracker timeline, pending document uploads, and online fee payment.
    /// </summary>
    [AllowAnonymous]
    [Route("Admissions")]
    public class ApplicantPortalController : Controller
    {
        private readonly IAdmissionQueryService _queries;
        private readonly SaveDraftUseCase _saveDraft;
        private readonly SubmitApplicationUseCase _submit;
        private readonly UploadApplicationDocumentUseCase _uploadDoc;
        private readonly RecordAdmissionPaymentUseCase _payment;

        public ApplicantPortalController(
            IAdmissionQueryService queries,
            SaveDraftUseCase saveDraft,
            SubmitApplicationUseCase submit,
            UploadApplicationDocumentUseCase uploadDoc,
            RecordAdmissionPaymentUseCase payment)
        {
            _queries = queries;
            _saveDraft = saveDraft;
            _submit = submit;
            _uploadDoc = uploadDoc;
            _payment = payment;
        }

        private Guid TenantId => AdmissionUserContextFactory.ResolveTenantId(User);
        private AdmissionUserContext CurrentUser => AdmissionUserContextFactory.Build(User, HttpContext);

        [HttpGet("Apply")]
        public async Task<IActionResult> Apply([FromQuery] Guid? applicationId = null, [FromQuery] Guid? existingStudentId = null)
        {
            var u = CurrentUser;
            var vm = await _queries.GetApplyPageAsync(TenantId, applicationId, existingStudentId, u);
            return View("~/Modules/Admission/Views/Apply.cshtml", vm);
        }

        [HttpGet("Readmission")]
        public async Task<IActionResult> Readmission([FromQuery] Guid? existingStudentId = null)
        {
            var u = CurrentUser;
            var vm = await _queries.GetApplyPageAsync(TenantId, null, existingStudentId, u);
            vm.Form.AdmissionType = "READMISSION";
            return View("~/Modules/Admission/Views/Apply.cshtml", vm);
        }

        [HttpPost("SaveDraft")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveDraft([FromBody] SaveApplicationRequest req)
        {
            var u = CurrentUser;
            if (u.IsApplicantOrParent)
                req.WindowOverrideRequested = false;

            return AdmissionUserContextFactory.ToActionResult(this, await _saveDraft.ExecuteAsync(TenantId, req, u));
        }

        [HttpPost("Submit")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Submit([FromBody] SaveApplicationRequest req)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState
                    .Where(x => x.Value?.Errors.Count > 0)
                    .ToDictionary(k => k.Key, v => v.Value!.Errors.Select(e => e.ErrorMessage).FirstOrDefault() ?? "Invalid value.");
                return BadRequest(ApiAlertResponse.Warn(AlertMessages.Validation, errors));
            }

            var u = CurrentUser;
            if (u.IsApplicantOrParent)
                req.WindowOverrideRequested = false;

            return AdmissionUserContextFactory.ToActionResult(this, await _submit.ExecuteAsync(TenantId, req, u));
        }

        [HttpPost("PortalUploadDocument")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PortalUploadDocument(
            [FromForm] Guid applicationId,
            [FromForm] string appNo,
            [FromForm] string? tokenOrPhone,
            [FromForm] string docTypeCode,
            [FromForm] IFormFile file)
        {
            var u = CurrentUser;
            if (u.IsApplicantOrParent)
            {
                var owned = await _queries.GetForTrackingAsync(appNo, tokenOrPhone);
                if (owned == null || owned.TenantId != TenantId || owned.Id != applicationId)
                    return StatusCode(StatusCodes.Status403Forbidden, ApiAlertResponse.Fail(AlertMessages.Forbidden));
            }

            return AdmissionUserContextFactory.ToActionResult(this, await _uploadDoc.ExecuteAsync(TenantId, applicationId, docTypeCode, file, u));
        }

        [HttpGet("Track")]
        public async Task<IActionResult> Track([FromQuery] string? appNo = null, [FromQuery] string? phoneOrToken = null)
        {
            ViewBag.SearchAppNo = appNo;
            ViewBag.SearchToken = phoneOrToken;

            if (string.IsNullOrWhiteSpace(appNo))
                return View("~/Modules/Admission/Views/Track.cshtml", null);

            if (string.IsNullOrWhiteSpace(phoneOrToken) && User.Identity?.IsAuthenticated != true)
            {
                this.SetFlashAlert("warning", "Please enter your registered mobile number or tracking token to view application status.");
                return View("~/Modules/Admission/Views/Track.cshtml", null);
            }

            var app = await _queries.GetForTrackingAsync(appNo.Trim(), phoneOrToken?.Trim());
            if (app == null || app.TenantId != TenantId)
            {
                this.SetFlashAlert("warning", "No matching admission application found for those credentials.");
                return View("~/Modules/Admission/Views/Track.cshtml", null);
            }

            return View("~/Modules/Admission/Views/Track.cshtml", app);
        }

        [HttpPost("PayOnline")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PayOnline([FromBody] PortalPaymentRequest req)
        {
            var u = CurrentUser;
            if (u.IsApplicantOrParent)
            {
                var owned = await _queries.GetForTrackingAsync(req.ApplicationNo, req.PhoneOrToken);
                if (owned == null || owned.TenantId != TenantId || owned.Id != req.Payment.ApplicationId)
                    return StatusCode(StatusCodes.Status403Forbidden, ApiAlertResponse.Fail(AlertMessages.Forbidden));
            }

            return AdmissionUserContextFactory.ToActionResult(this, await _payment.ExecuteAsync(TenantId, req.Payment, u));
        }

        public class PortalPaymentRequest
        {
            public string ApplicationNo { get; set; } = string.Empty;
            public string? PhoneOrToken { get; set; }
            public RecordAdmissionFeeRequest Payment { get; set; } = new();
        }
    }
}
