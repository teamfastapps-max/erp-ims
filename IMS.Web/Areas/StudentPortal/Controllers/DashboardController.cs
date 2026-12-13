using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using IMS.Services.Interfaces;

namespace IMS.Web.Areas.StudentPortal.Controllers
{
    public class DashboardController : StudentPortalBaseController
    {
        private readonly IStudentPortalService _portalService;
        private readonly IWebHostEnvironment _env;
        private static readonly string[] AllowedPhotoExtensions = { ".jpg", ".jpeg", ".png", ".webp" };
        private static readonly string[] AllowedPhotoContentTypes = { "image/jpeg", "image/jpg", "image/png", "image/webp" };
        private const long MaxPhotoBytes = 2 * 1024 * 1024;

        public DashboardController(IStudentPortalService portalService, IWebHostEnvironment env)
        {
            _portalService = portalService;
            _env = env;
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

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(MaxPhotoBytes + 4096)]
        public async Task<IActionResult> UploadStudentPhoto(IFormFile file)
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty)
                return Json(new { success = false, message = "No active student selected." });

            if (file == null || file.Length == 0)
                return Json(new { success = false, message = "Please select a photo to upload." });

            if (file.Length > MaxPhotoBytes)
                return Json(new { success = false, message = "Photo must be 2 MB or smaller." });

            var ext = Path.GetExtension(file.FileName)?.ToLowerInvariant();
            var contentType = file.ContentType?.ToLowerInvariant();
            if (string.IsNullOrEmpty(ext) || Array.IndexOf(AllowedPhotoExtensions, ext) < 0 ||
                string.IsNullOrEmpty(contentType) || Array.IndexOf(AllowedPhotoContentTypes, contentType) < 0)
            {
                return Json(new { success = false, message = "Only JPG, PNG, or WEBP images are allowed." });
            }

            try
            {
                var uploadsDir = Path.Combine(_env.WebRootPath, "uploads", "students");
                Directory.CreateDirectory(uploadsDir);

                var fileName = $"student_{studentId:N}_{Guid.NewGuid():N}{ext}";
                var fullPath = Path.Combine(uploadsDir, fileName);

                await using (var stream = new FileStream(fullPath, FileMode.Create))
                {
                    await file.CopyToAsync(stream);
                }

                var relativeUrl = $"/uploads/students/{fileName}";
                var updated = await _portalService.UpdateStudentPhotoAsync(studentId, CurrentTenantId, relativeUrl);
                if (!updated)
                    return Json(new { success = false, message = "Could not update student photo." });

                return Json(new { success = true, message = "Student photo updated.", photoUrl = relativeUrl });
            }
            catch
            {
                return Json(new { success = false, message = "Failed to upload photo. Please try again." });
            }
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
