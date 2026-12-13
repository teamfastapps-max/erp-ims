using System;
using System.Collections.Generic;
using System.Security.Claims;
using IMS.Helpers.Constants;
using IMS.Helpers.Modules.Admission;
using IMS.Models.Common;
using IMS.Models.Modules.Admission;
using IMS.Web.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Modules.Admission.Controllers
{
    internal static class AdmissionUserContextFactory
    {
        public static Guid ResolveTenantId(ClaimsPrincipal? user)
        {
            var raw = user?.FindFirst("tenant_id")?.Value ?? user?.FindFirst("TenantId")?.Value;
            return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : HardcodedMasterData.CurrentTenantId;
        }

        public static AdmissionUserContext Build(ClaimsPrincipal? user, HttpContext httpContext)
        {
            if (user?.Identity?.IsAuthenticated != true)
            {
                return new AdmissionUserContext
                {
                    UserId = Guid.Empty,
                    UserName = "Applicant (Portal)",
                    IsApplicantOrParent = true
                };
            }

            var roleName = user.FindFirst("custom_role_name")?.Value ?? string.Empty;
            var rolesClaim = user.FindFirst("roles")?.Value ?? string.Empty;

            bool isAdmin = user.IsAcademicAdmin()
                || roleName.Contains("Principal", StringComparison.OrdinalIgnoreCase)
                || rolesClaim.Contains("Principal", StringComparison.OrdinalIgnoreCase);

            bool isApplicant = !isAdmin && (
                user.IsInRole("STUDENT")
                || user.IsInRole("GUARDIAN")
                || user.IsInRole("APPLICANT")
                || roleName.Contains("Student", StringComparison.OrdinalIgnoreCase)
                || roleName.Contains("Parent", StringComparison.OrdinalIgnoreCase)
                || roleName.Contains("Guardian", StringComparison.OrdinalIgnoreCase));

            bool isOfficer = !isAdmin && !isApplicant && (
                roleName.Contains("Admission", StringComparison.OrdinalIgnoreCase)
                || rolesClaim.Contains("Admission", StringComparison.OrdinalIgnoreCase)
                || user.HasEffectivePermission(AdmissionPermissions.Review, httpContext));

            bool isAccountant = !isAdmin && !isApplicant && (
                roleName.Contains("Accountant", StringComparison.OrdinalIgnoreCase)
                || roleName.Contains("Cashier", StringComparison.OrdinalIgnoreCase)
                || rolesClaim.Contains("Accountant", StringComparison.OrdinalIgnoreCase)
                || user.HasEffectivePermission(AdmissionPermissions.FeeCollect, httpContext));

            return new AdmissionUserContext
            {
                UserId = user.ResolveUserId(),
                UserName = user.Identity?.Name ?? user.FindFirst("preferred_username")?.Value ?? "User",
                Email = user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirst("email")?.Value,
                IsAdminOrPrincipal = isAdmin,
                CanReview = isAdmin || isOfficer || user.HasEffectivePermission(AdmissionPermissions.Review, httpContext),
                CanApprove = isAdmin || user.HasEffectivePermission(AdmissionPermissions.Approve, httpContext),
                CanEnroll = isAdmin || user.HasEffectivePermission(AdmissionPermissions.Enroll, httpContext),
                CanOverride = isAdmin || user.HasEffectivePermission(AdmissionPermissions.Override, httpContext)
                    || user.HasEffectivePermission(Permissions.OverrideAdmissionWindow, httpContext),
                CanCollectFee = isAdmin || isAccountant || user.HasEffectivePermission(AdmissionPermissions.FeeCollect, httpContext),
                CanExport = isAdmin || isOfficer || user.HasEffectivePermission(AdmissionPermissions.Export, httpContext),
                IsApplicantOrParent = isApplicant
            };
        }

        public static IActionResult ToActionResult<T>(Controller controller, UseCaseResult<T> result)
        {
            if (result.Success)
            {
                return controller.Ok(ApiAlertResponse.Ok(result.Message, result.EntityId, result.Data));
            }

            if (result.IsWarning)
            {
                return controller.StatusCode(result.StatusCode, new ApiAlertResponse
                {
                    Status = AlertStatus.Warning,
                    Message = result.Message,
                    Errors = string.IsNullOrEmpty(result.Code)
                        ? new Dictionary<string, string>()
                        : new Dictionary<string, string> { ["code"] = result.Code },
                    Data = result.Data
                });
            }

            return controller.StatusCode(result.StatusCode, ApiAlertResponse.Fail(
                result.Message,
                string.IsNullOrEmpty(result.Code)
                    ? null
                    : new Dictionary<string, string> { ["code"] = result.Code }));
        }
    }
}
