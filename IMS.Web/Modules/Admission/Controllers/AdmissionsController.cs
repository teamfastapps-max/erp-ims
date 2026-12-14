using System;
using System.Threading.Tasks;
using IMS.Helpers.Constants;
using IMS.Helpers.Modules.Admission;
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
    /// Thin Presentation controller for Admission Officers, Accountants, and Admins/Principals.
    /// Zero business logic or direct SQL; every endpoint delegates to a focused Use Case or QueryService.
    /// </summary>
    [Authorize(AuthenticationSchemes = "Cookies")]
    [Route("Admissions")]
    public class AdmissionsController : Controller
    {
        private readonly IAdmissionQueryService _queries;
        private readonly MoveToReviewUseCase _moveToReview;
        private readonly RequestDocumentsUseCase _requestDocs;
        private readonly VerifyDocumentUseCase _verifyDoc;
        private readonly BulkQueueActionUseCase _bulkAction;
        private readonly ApproveApplicationUseCase _approve;
        private readonly RejectApplicationUseCase _reject;
        private readonly WaitlistApplicationUseCase _waitlist;
        private readonly ReopenApplicationUseCase _reopen;
        private readonly CancelApplicationUseCase _cancel;
        private readonly GenerateAdmissionInvoiceUseCase _genInvoice;
        private readonly RecordAdmissionPaymentUseCase _payment;
        private readonly EnrollStudentUseCase _enroll;
        private readonly UploadApplicationDocumentUseCase _uploadDoc;

        public AdmissionsController(
            IAdmissionQueryService queries,
            MoveToReviewUseCase moveToReview,
            RequestDocumentsUseCase requestDocs,
            VerifyDocumentUseCase verifyDoc,
            BulkQueueActionUseCase bulkAction,
            ApproveApplicationUseCase approve,
            RejectApplicationUseCase reject,
            WaitlistApplicationUseCase waitlist,
            ReopenApplicationUseCase reopen,
            CancelApplicationUseCase cancel,
            GenerateAdmissionInvoiceUseCase genInvoice,
            RecordAdmissionPaymentUseCase payment,
            EnrollStudentUseCase enroll,
            UploadApplicationDocumentUseCase uploadDoc)
        {
            _queries = queries;
            _moveToReview = moveToReview;
            _requestDocs = requestDocs;
            _verifyDoc = verifyDoc;
            _bulkAction = bulkAction;
            _approve = approve;
            _reject = reject;
            _waitlist = waitlist;
            _reopen = reopen;
            _cancel = cancel;
            _genInvoice = genInvoice;
            _payment = payment;
            _enroll = enroll;
            _uploadDoc = uploadDoc;
        }

        private Guid TenantId => AdmissionUserContextFactory.ResolveTenantId(User);
        private AdmissionUserContext CurrentUser => AdmissionUserContextFactory.Build(User, HttpContext);

        private bool CanViewStaffQueue(AdmissionUserContext u)
            => u.IsAdminOrPrincipal || u.CanReview || u.CanApprove || u.CanEnroll || u.CanCollectFee
               || User.HasEffectivePermission(AdmissionPermissions.View, HttpContext)
               || User.HasEffectivePermission(Permissions.ViewAdmissionApplication, HttpContext);

        [HttpGet("")]
        [HttpGet("Dashboard")]
        public async Task<IActionResult> Index([FromQuery] AdmissionQueueFilter filter)
        {
            var u = CurrentUser;
            if (!CanViewStaffQueue(u))
            {
                this.SetFlashAlert("error", AlertMessages.Forbidden, "Access Denied");
                return View("~/Views/Home/AccessDenied.cshtml");
            }

            var vm = await _queries.GetQueuePageAsync(TenantId, filter, u);
            return View("~/Modules/Admission/Views/Index.cshtml", vm);
        }

        [HttpGet("Details/{id:guid}")]
        public async Task<IActionResult> Details(Guid id)
        {
            var u = CurrentUser;
            if (!CanViewStaffQueue(u))
            {
                this.SetFlashAlert("error", AlertMessages.Forbidden, "Access Denied");
                return View("~/Views/Home/AccessDenied.cshtml");
            }

            var vm = await _queries.GetDetailPageAsync(TenantId, id, u);
            if (vm == null)
            {
                this.SetFlashAlert("warning", "Admission application not found.");
                return RedirectToAction(nameof(Index));
            }

            return View("~/Modules/Admission/Views/Details.cshtml", vm);
        }

        [HttpGet("ExportExcel")]
        public async Task<IActionResult> ExportExcel([FromQuery] AdmissionQueueFilter filter)
        {
            var u = CurrentUser;
            if (!u.IsAdminOrPrincipal && !u.CanExport)
                return StatusCode(StatusCodes.Status403Forbidden, ApiAlertResponse.Fail(AlertMessages.Forbidden));

            var bytes = await _queries.ExportQueueExcelAsync(TenantId, filter);
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"Admissions_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
        }

        [HttpGet("DownloadAdmissionLetter/{id:guid}")]
        public async Task<IActionResult> DownloadAdmissionLetter(Guid id)
        {
            var u = CurrentUser;
            if (!CanViewStaffQueue(u) && !u.IsApplicantOrParent)
                return StatusCode(StatusCodes.Status403Forbidden, ApiAlertResponse.Fail(AlertMessages.Forbidden));

            var pdf = await _queries.RenderAdmissionLetterPdfAsync(TenantId, id);
            if (pdf == null) return NotFound();
            return File(pdf, "application/pdf", $"AdmissionLetter_{id:N}.pdf");
        }

        [AllowAnonymous]
        [HttpGet("DownloadDocument")]
        public async Task<IActionResult> DownloadDocument([FromQuery] string? token, [FromQuery] Guid? applicationId, [FromQuery] string? docTypeCode)
        {
            if (!string.IsNullOrWhiteSpace(token))
            {
                var signed = await _queries.AuthorizeSignedDocumentDownloadAsync(token);
                if (!signed.Allowed || signed.PhysicalPath == null)
                    return StatusCode(StatusCodes.Status403Forbidden, ApiAlertResponse.Fail(signed.Error ?? AlertMessages.Forbidden));

                return PhysicalFile(signed.PhysicalPath, "application/octet-stream", signed.FileName ?? "document");
            }

            if (applicationId.HasValue && !string.IsNullOrWhiteSpace(docTypeCode) && User.Identity?.IsAuthenticated == true)
            {
                var u = CurrentUser;
                var auth = await _queries.AuthorizeApplicationDocumentDownloadAsync(TenantId, applicationId.Value, docTypeCode, u);
                if (!auth.Allowed || auth.PhysicalPath == null)
                    return StatusCode(StatusCodes.Status403Forbidden, ApiAlertResponse.Fail(auth.Error ?? AlertMessages.Forbidden));

                return PhysicalFile(auth.PhysicalPath, "application/octet-stream", auth.FileName ?? "document");
            }

            return StatusCode(StatusCodes.Status403Forbidden, ApiAlertResponse.Fail(AlertMessages.Forbidden));
        }

        [HttpGet("SearchReadmission")]
        public async Task<IActionResult> SearchReadmission([FromQuery] string term = "")
        {
            var list = await _queries.SearchReadmissionCandidatesAsync(TenantId, term);
            return Json(list);
        }

        [AllowAnonymous]
        [HttpGet("Sections")]
        public async Task<IActionResult> Sections([FromQuery] Guid? sessionId, [FromQuery] Guid? classId)
        {
            var list = await _queries.GetDependentSectionsAsync(TenantId, sessionId, classId);
            return Json(list);
        }

        [HttpGet("FeeStructures")]
        public async Task<IActionResult> FeeStructures([FromQuery] Guid? sessionId, [FromQuery] Guid? classId, [FromQuery] string admissionType = "NEW")
        {
            var list = await _queries.GetDependentFeeStructuresAsync(TenantId, sessionId, classId, admissionType);
            return Json(list);
        }

        [HttpGet("CalculateFee")]
        public async Task<IActionResult> CalculateFee([FromQuery] Guid applicationId, [FromQuery] Guid? feeStructureId, [FromQuery] Guid? discountId, [FromQuery] string plan = "Full")
        {
            var breakdown = await _queries.CalculateFeeAsync(TenantId, applicationId, feeStructureId, discountId, plan);
            if (breakdown == null)
                return NotFound(ApiAlertResponse.Warn("No matching Fee Structure configured in Payment Master."));

            return Ok(ApiAlertResponse.Ok("Fee calculated.", applicationId, breakdown));
        }

        [HttpPost("MoveToReview")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MoveToReview([FromBody] StatusReasonRequest req)
            => AdmissionUserContextFactory.ToActionResult(this, await _moveToReview.ExecuteAsync(TenantId, req.ApplicationId, req.Reason, CurrentUser));

        [HttpPost("RequestDocuments")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestDocuments([FromBody] RequestDocumentsRequest req)
            => AdmissionUserContextFactory.ToActionResult(this, await _requestDocs.ExecuteAsync(TenantId, req, CurrentUser));

        [HttpPost("VerifyDocument")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyDocument([FromBody] VerifyDocumentRequest req)
            => AdmissionUserContextFactory.ToActionResult(this, await _verifyDoc.ExecuteAsync(TenantId, req, CurrentUser));

        [HttpPost("BulkAction")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BulkAction([FromBody] BulkActionRequest req)
            => AdmissionUserContextFactory.ToActionResult(this, await _bulkAction.ExecuteAsync(TenantId, req, CurrentUser));

        [HttpPost("Approve")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Approve([FromBody] ApproveApplicationRequest req)
            => AdmissionUserContextFactory.ToActionResult(this, await _approve.ExecuteAsync(TenantId, req, CurrentUser));

        [HttpPost("Reject")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reject([FromBody] StatusReasonRequest req)
            => AdmissionUserContextFactory.ToActionResult(this, await _reject.ExecuteAsync(TenantId, req, CurrentUser));

        [HttpPost("Waitlist")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Waitlist([FromBody] StatusReasonRequest req)
            => AdmissionUserContextFactory.ToActionResult(this, await _waitlist.ExecuteAsync(TenantId, req.ApplicationId, req.Reason, CurrentUser));

        [HttpPost("Reopen")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reopen([FromBody] StatusReasonRequest req)
            => AdmissionUserContextFactory.ToActionResult(this, await _reopen.ExecuteAsync(TenantId, req, CurrentUser));

        [HttpPost("Cancel")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel([FromBody] StatusReasonRequest req)
            => AdmissionUserContextFactory.ToActionResult(this, await _cancel.ExecuteAsync(TenantId, req, CurrentUser));

        [HttpPost("GenerateInvoice")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GenerateInvoice([FromBody] GenerateInvoiceRequest req)
            => AdmissionUserContextFactory.ToActionResult(this,
                await _genInvoice.ExecuteAsync(TenantId, req.ApplicationId, req.FeeStructureId, req.DiscountId, req.InstallmentPlan ?? "Full", CurrentUser));

        [HttpPost("RecordPayment")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RecordPayment([FromBody] RecordAdmissionFeeRequest req)
            => AdmissionUserContextFactory.ToActionResult(this, await _payment.ExecuteAsync(TenantId, req, CurrentUser));

        [HttpPost("Enroll")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Enroll([FromBody] EnrollStudentRequest req)
            => AdmissionUserContextFactory.ToActionResult(this, await _enroll.ExecuteAsync(TenantId, req, CurrentUser));

        [HttpPost("AddNote")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddNote([FromBody] StatusReasonRequest req)
            => AdmissionUserContextFactory.ToActionResult(this, await _queries.AddNoteAsync(TenantId, req.ApplicationId, req.Reason, CurrentUser));

        [HttpPost("UploadDocument")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadDocument([FromForm] Guid applicationId, [FromForm] string docTypeCode, [FromForm] IFormFile file)
        {
            var u = CurrentUser;
            if (!CanViewStaffQueue(u))
                return StatusCode(StatusCodes.Status403Forbidden, ApiAlertResponse.Fail(AlertMessages.Forbidden));

            return AdmissionUserContextFactory.ToActionResult(this, await _uploadDoc.ExecuteAsync(TenantId, applicationId, docTypeCode, file, u));
        }

        public class GenerateInvoiceRequest
        {
            public Guid ApplicationId { get; set; }
            public Guid? FeeStructureId { get; set; }
            public Guid? DiscountId { get; set; }
            public string? InstallmentPlan { get; set; }
        }
    }
}
