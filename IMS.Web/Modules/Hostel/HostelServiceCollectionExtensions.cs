using IMS.DAL.Modules.Hostel;
using IMS.Services.Modules.Hostel;
using Microsoft.Extensions.DependencyInjection;

namespace IMS.Web.Modules.Hostel
{
    public static class HostelServiceCollectionExtensions
    {
        public static IServiceCollection AddHostelModule(this IServiceCollection services)
        {
            services.AddScoped<IHostelDAL, HostelDAL>();
            services.AddScoped<IHostelService, HostelService>();
            services.AddHostedService<HostelMonthlyBillingWorker>();
            return services;
        }
    }
}
