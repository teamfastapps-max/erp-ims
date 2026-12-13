using System;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Models.ViewModels;
using IMS.Services.Interfaces;

namespace IMS.Services
{
    public class AdminDashboardService : IAdminDashboardService
    {
        private readonly IAdminDashboardDAL _dal;
        private readonly IAppTimeProvider _timeProvider;

        public AdminDashboardService(IAdminDashboardDAL dal, IAppTimeProvider timeProvider)
        {
            _dal = dal;
            _timeProvider = timeProvider;
        }

        public Task<AdminDashboardViewModel> GetSummaryAsync(Guid tenantId)
        {
            var localNow = _timeProvider.ConvertUtcToTimeZone(_timeProvider.UtcNow);
            return _dal.GetSummaryAsync(tenantId, localNow);
        }
    }
}
