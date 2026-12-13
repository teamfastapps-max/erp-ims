using System;
using System.Threading.Tasks;
using IMS.Models.Common;

namespace IMS.DAL.Interfaces
{
    public interface ITenantWebsiteDAL
    {
        Task<TenantWebsiteSettingsModel> GetByTenantIdAsync(Guid tenantId);
        Task<PublicWebsiteHomeViewModel> GetPublicHomeDataAsync(Guid tenantId);
        Task<PublicWebsiteHomeViewModel> GetPublicNoticesAsync(Guid tenantId);
        Task<PublicWebsiteAcademicsViewModel> GetPublicAcademicsAsync(Guid tenantId);
        Task<bool> UpsertAsync(TenantWebsiteSettingsModel model);
    }
}
