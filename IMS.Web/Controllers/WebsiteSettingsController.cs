using System;
using System.IO;
using System.Threading.Tasks;
using IMS.Helpers.Constants;
using IMS.Models.Common;
using IMS.Services.Interfaces;
using IMS.Web.Authorization;
using IMS.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace IMS.Web.Controllers
{
    [Authorize(Roles = AppRoles.TenantAdmin)]
    [Permission(Permissions.ManageSchoolWebsite)]
    public class WebsiteSettingsController : Controller
    {
        private readonly ITenantWebsiteService _websiteService;
        private readonly IConfiguration _config;
        private readonly IWebHostEnvironment _env;

        private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".svg" };
        private static readonly string[] AllowedContentTypes = { "image/jpeg", "image/jpg", "image/png", "image/webp", "image/svg+xml" };
        private const long MaxUploadBytes = 4 * 1024 * 1024;

        public WebsiteSettingsController(
            ITenantWebsiteService websiteService,
            IConfiguration config,
            IWebHostEnvironment env)
        {
            _websiteService = websiteService;
            _config = config;
            _env = env;
        }

        private Guid CurrentTenantId
        {
            get
            {
                var claimVal = User.FindFirst("tenant_id")?.Value;
                if (Guid.TryParse(claimVal, out var claimTenant) && claimTenant != Guid.Empty)
                    return claimTenant;

                var cfgVal = _config["AppSettings:TenantId"];
                if (Guid.TryParse(cfgVal, out var cfgTenant) && cfgTenant != Guid.Empty)
                    return cfgTenant;

                return HardcodedMasterData.CurrentTenantId;
            }
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var tenantId = CurrentTenantId;
            var model = await _websiteService.GetByTenantIdAsync(tenantId);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(TenantWebsiteSettingsModel model)
        {
            model.TWS_TenantId = CurrentTenantId;
            var res = await _websiteService.SaveAsync(model);
            var isAjax = string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);

            if (isAjax)
            {
                return res.Success
                    ? this.JsonAlertSuccess(res.Message, model.TWS_TenantId)
                    : this.JsonAlertError(res.Message, 422);
            }

            this.SetFlashAlert(res.Success ? "success" : "error", res.Message);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(MaxUploadBytes + 4096)]
        public async Task<IActionResult> UploadAsset(IFormFile file, string assetType = "gallery")
        {
            if (file == null || file.Length == 0)
                return this.JsonAlertWarning("Please choose an image file to upload.", 422);

            if (file.Length > MaxUploadBytes)
                return this.JsonAlertWarning("Image file size must be 4 MB or smaller.", 422);

            var ext = Path.GetExtension(file.FileName)?.ToLowerInvariant();
            var contentType = file.ContentType?.ToLowerInvariant();
            if (string.IsNullOrEmpty(ext) || Array.IndexOf(AllowedExtensions, ext) < 0 ||
                string.IsNullOrEmpty(contentType) || Array.IndexOf(AllowedContentTypes, contentType) < 0)
            {
                return this.JsonAlertWarning("Only JPG, PNG, WEBP, or SVG images are allowed.", 422);
            }

            var safeKind = (assetType ?? "gallery").ToLowerInvariant() switch
            {
                "logo" => "logo",
                "hero" => "hero",
                _ => "gallery"
            };

            var tenantFolder = CurrentTenantId.ToString("N");
            var uploadsDir = Path.Combine(_env.WebRootPath, "uploads", "website", tenantFolder);
            Directory.CreateDirectory(uploadsDir);

            var fileName = $"{safeKind}_{Guid.NewGuid():N}{ext}";
            var fullPath = Path.Combine(uploadsDir, fileName);

            await using (var stream = new FileStream(fullPath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            var relativeUrl = $"/uploads/website/{tenantFolder}/{fileName}";
            return this.JsonAlertSuccess("Image uploaded successfully.", null, new { url = relativeUrl });
        }
    }
}
