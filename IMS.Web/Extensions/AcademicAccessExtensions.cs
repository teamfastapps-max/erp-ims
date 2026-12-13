using System;
using System.Collections.Generic;
using System.Security.Claims;
using IMS.Helpers.Constants;
using IMS.Models.Academic;
using Microsoft.AspNetCore.Http;

namespace IMS.Web.Extensions
{
    public static class AcademicAccessExtensions
    {
        public static bool IsAcademicAdmin(this ClaimsPrincipal? user)
        {
            if (user == null) return false;
            return user.IsInRole(AppRoles.TenantAdmin)
                || user.IsInRole("SYSTEM_ADMIN")
                || user.IsInRole("Admin")
                || string.Equals(user.FindFirst("custom_role_name")?.Value, "Admin", StringComparison.OrdinalIgnoreCase);
        }

        public static Guid ResolveUserId(this ClaimsPrincipal? user)
        {
            var raw = user?.FindFirst("user_id")?.Value
                   ?? user?.FindFirst("sub")?.Value
                   ?? user?.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
        }

        public static AdmissionWindowUserContext ToAdmissionWindowUserContext(this ClaimsPrincipal? user, HttpContext? httpContext = null)
        {
            if (user == null || user.Identity?.IsAuthenticated != true)
            {
                return new AdmissionWindowUserContext();
            }

            var isAdmin = user.IsAcademicAdmin();
            var roleName = user.FindFirst("custom_role_name")?.Value ?? string.Empty;
            var rolesClaim = user.FindFirst("roles")?.Value ?? string.Empty;

            bool isTeacherOrStudent = !isAdmin && (
                user.IsInRole("TEACHER")
                || user.IsInRole("STUDENT")
                || user.IsInRole("GUARDIAN")
                || roleName.Contains("Teacher", StringComparison.OrdinalIgnoreCase)
                || roleName.Contains("Student", StringComparison.OrdinalIgnoreCase)
                || roleName.Contains("Parent", StringComparison.OrdinalIgnoreCase)
                || rolesClaim.Contains("Teacher", StringComparison.OrdinalIgnoreCase)
                || rolesClaim.Contains("Student", StringComparison.OrdinalIgnoreCase));

            bool hasOverridePerm = false;
            if (!isTeacherOrStudent)
            {
                hasOverridePerm = user.HasClaim(c =>
                    (c.Type == "permission" || c.Type == "permissions") &&
                    string.Equals(c.Value, Permissions.OverrideAdmissionWindow, StringComparison.OrdinalIgnoreCase));

                if (!hasOverridePerm && httpContext != null)
                {
                    var roleId = user.FindFirst("custom_role_id")?.Value;
                    if (!string.IsNullOrEmpty(roleId) &&
                        httpContext.Items.TryGetValue("ims_resolved_permissions_" + roleId, out var cached) &&
                        cached is ICollection<string> perms)
                    {
                        hasOverridePerm = perms.Contains(Permissions.OverrideAdmissionWindow);
                    }
                }
            }

            return new AdmissionWindowUserContext
            {
                UserId = user.ResolveUserId(),
                UserName = user.Identity?.Name,
                IsAdmin = isAdmin,
                HasOverridePermission = hasOverridePerm,
                IsTeacherOrStudent = isTeacherOrStudent
            };
        }

        public static bool HasEffectivePermission(this ClaimsPrincipal? user, string permission, HttpContext? httpContext = null)
        {
            if (user == null || user.Identity?.IsAuthenticated != true) return false;
            if (user.IsAcademicAdmin()) return true;

            if (user.HasClaim(c =>
                (c.Type == "permission" || c.Type == "permissions") &&
                string.Equals(c.Value, permission, StringComparison.OrdinalIgnoreCase)))
                return true;

            if (httpContext != null)
            {
                var roleId = user.FindFirst("custom_role_id")?.Value;
                if (!string.IsNullOrEmpty(roleId) &&
                    httpContext.Items.TryGetValue("ims_resolved_permissions_" + roleId, out var cached) &&
                    cached is ICollection<string> perms &&
                    perms.Contains(permission))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
