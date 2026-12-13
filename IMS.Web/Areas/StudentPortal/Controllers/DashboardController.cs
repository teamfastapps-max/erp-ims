using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using IMS.Services.Interfaces;

namespace IMS.Web.Areas.StudentPortal.Controllers
{
    public class DashboardController : StudentPortalBaseController
    {
        private readonly IStudentPortalService _portalService;
        private readonly IIdCardService _idCardService;

        public DashboardController(IStudentPortalService portalService, IIdCardService idCardService)
        {
            _portalService = portalService;
            _idCardService = idCardService;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty)
            {
                return View("NoStudentLinked");
            }

            var vm = await _portalService.GetDashboardAsync(studentId, CurrentTenantId);
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Profile()
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var vm = await _portalService.GetStudentProfileAsync(studentId, CurrentTenantId);
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> IdCard()
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var verifyBase = $"{Request.Scheme}://{Request.Host}/IdCard/Verify";
            var (enabled, issuedCard, _) = await _idCardService.GetStudentPortalCardAsync(CurrentTenantId, studentId, verifyBase, false);
            if (!enabled)
            {
                ViewBag.PortalIdCardDisabled = true;
                return View(new IMS.Models.Portal.StudentIdCardViewModel());
            }

            var vm = await _portalService.GetStudentIdCardAsync(studentId, CurrentTenantId);
            ViewBag.PortalIdCardDisabled = false;
            ViewBag.IssuedCard = issuedCard;
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> DownloadIdCardPdf()
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return NotFound();

            var verifyBase = $"{Request.Scheme}://{Request.Host}/IdCard/Verify";
            var (enabled, issuedCard, pdfBytes) = await _idCardService.GetStudentPortalCardAsync(CurrentTenantId, studentId, verifyBase, true);
            if (!enabled)
            {
                return StatusCode(403, "Student ID card portal access is currently disabled by administrator.");
            }
            if (issuedCard == null || pdfBytes == null)
            {
                return NotFound("No issued ID card found for your profile yet. Please contact the school office.");
            }

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(pdfBytes, "application/pdf", $"{issuedCard.ICP_CardNumber}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> GuardianIdCard()
        {
            Guid? guardianId = CurrentUserType == "GUARDIAN" ? CurrentUserId : null;
            Guid? studentId = CurrentStudentId;
            var vm = await _portalService.GetGuardianIdCardAsync(guardianId, studentId, CurrentTenantId);
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Notices()
        {
            var notices = await _portalService.GetNoticesAsync(CurrentTenantId);
            return View(notices);
        }
    }
}
