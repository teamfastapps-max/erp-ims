using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using IMS.Services.Interfaces;

namespace IMS.Web.Controllers
{
    /// <summary>
    /// Route alias preserving /Admission/* URLs while inheriting all
    /// validated AdmissionApplicationController actions without duplication.
    /// </summary>
    [Authorize]
    public class AdmissionController : AdmissionApplicationController
    {
        public AdmissionController(
            IAdmissionApplicationService service,
            ILogger<AdmissionApplicationController> logger,
            IAdmissionWindowService? windowService = null) : base(service, logger, windowService)
        {
        }
    }
}
