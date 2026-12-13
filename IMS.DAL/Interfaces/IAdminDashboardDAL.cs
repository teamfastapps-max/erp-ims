using System;
using System.Threading.Tasks;
using IMS.Models.ViewModels;

namespace IMS.DAL.Interfaces
{
    public interface IAdminDashboardDAL
    {
        Task<AdminDashboardViewModel> GetSummaryAsync(Guid tenantId, DateTime localNow);
    }
}
