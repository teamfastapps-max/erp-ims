using System;
using System.Threading.Tasks;
using IMS.Models.Common;

namespace IMS.Services.Interfaces
{
    public interface ITenantWebsiteService
    {
        Task<TenantWebsiteSettingsModel> GetByTenantIdAsync(Guid tenantId);
        Task<PublicWebsiteHomeViewModel> GetPublicHomeDataAsync(Guid tenantId);
        Task<PublicWebsiteHomeViewModel> GetPublicNoticesAsync(Guid tenantId);
        Task<PublicWebsiteAcademicsViewModel> GetPublicAcademicsAsync(Guid tenantId);
        Task<(bool Success, string Message)> SaveAsync(TenantWebsiteSettingsModel model);
    }
}
