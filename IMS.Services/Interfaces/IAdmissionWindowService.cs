using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.Academic;
using IMS.Models.Common;

namespace IMS.Services.Interfaces
{
    public interface IAdmissionWindowService
    {
        Task<AdmissionWindowCheckResult> CheckAsync(
            Guid tenantId,
            Guid? academicYearId,
            string admissionType,
            AdmissionWindowUserContext? user,
            DateTime? asOfUtc = null,
            Guid? applicationId = null,
            bool isDraftSave = false,
            bool isPaymentCallback = false);

        Task<AdmissionWindowEnforcementOutcome> EnforceAsync(
            Guid tenantId,
            Guid? academicYearId,
            string admissionType,
            AdmissionWindowUserContext? user,
            bool overrideRequested,
            string? overrideReason,
            string actionSource,
            Guid? applicationId = null,
            Guid? enrollmentId = null,
            Guid? studentId = null,
            string? applicantName = null,
            bool isDraftSave = false,
            bool isPaymentCallback = false);

        Task<bool> IsExistingStudentTryingNewAdmissionAsync(
            Guid tenantId, string? firstName, string? lastName, DateTime? dob, string? phone, string? aadhaarNumber);

        Task<Guid?> ResolveDefaultAcademicYearIdAsync(Guid tenantId);
        Task LinkApplicationWindowAsync(Guid applicationId, Guid? windowId, bool overrideUsed, string? reason, Guid? overrideBy);
        Task LinkEnrollmentWindowAsync(Guid enrollmentId, Guid? windowId, bool overrideUsed, string? reason);

        Task<AdmissionWindowIndexViewModel> GetIndexViewModelAsync(Guid tenantId, Guid? academicYearId = null, string? admissionType = null);
        Task<AdmissionWindowFormModel?> GetFormAsync(Guid tenantId, Guid? id = null);
        Task<ServiceResult> SaveWindowAsync(Guid tenantId, AdmissionWindowFormModel model, Guid? userId);
        Task<ServiceResult> ExtendEndDateAsync(Guid tenantId, Guid id, DateTime newEndDate, Guid? userId);
        Task<ServiceResult> CloseEarlyAsync(Guid tenantId, Guid id, Guid? userId);
        Task<ServiceResult> SetPausedAsync(Guid tenantId, Guid id, bool isPaused, Guid? userId);
        Task<ServiceResult> SetActiveAsync(Guid tenantId, Guid id, bool isActive, Guid? userId);
        Task<ServiceResult> DeleteWindowAsync(Guid tenantId, Guid id, Guid? userId);
        Task<ServiceResult> CopyFromSessionAsync(Guid tenantId, Guid sourceYearId, Guid targetYearId, Guid? userId);

        Task<AdmissionWindowPolicySettings> GetPolicySettingsAsync(Guid tenantId);
        Task<ServiceResult> SavePolicySettingsAsync(Guid tenantId, AdmissionWindowPolicySettings settings);

        Task<AdmissionWindowOverridesReportViewModel> GetOverridesReportAsync(
            Guid tenantId, Guid? academicYearId = null, string? admissionType = null, DateTime? fromDate = null, DateTime? toDate = null);
        Task<string> ExportOverridesCsvAsync(
            Guid tenantId, Guid? academicYearId = null, string? admissionType = null, DateTime? fromDate = null, DateTime? toDate = null);

        Task<AdmissionDashboardSummaryViewModel> GetDashboardSummaryAsync(Guid tenantId, bool notifyClosingSoon = false);
    }

    public class AdmissionWindowEnforcementOutcome
    {
        public bool Allowed { get; set; }
        public int HttpStatusCode { get; set; } = 200;
        public string Message { get; set; } = string.Empty;
        public bool OverrideUsed { get; set; }
        public string? OverrideReason { get; set; }
        public Guid? EffectiveWindowId { get; set; }
        public AdmissionWindowCheckResult CheckResult { get; set; } = new();
    }
}
