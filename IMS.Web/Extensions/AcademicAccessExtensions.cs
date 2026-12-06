using System;
using System.Security.Claims;
using IMS.Helpers.Constants;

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
    }
}
