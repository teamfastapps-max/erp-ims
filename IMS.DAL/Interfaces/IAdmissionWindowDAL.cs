using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.Academic;

namespace IMS.DAL.Interfaces
{
    public interface IAdmissionWindowDAL
    {
        Task<List<AdmissionWindow>> GetAllAsync(Guid tenantId, Guid? academicYearId = null, string? admissionType = null);
        Task<AdmissionWindow?> GetByIdAsync(Guid id, Guid tenantId);
        Task<AdmissionWindow?> FindOverlapAsync(Guid tenantId, Guid academicYearId, string admissionType, DateTime startDate, DateTime endDate, Guid? excludeId = null);
        Task<(DateTime? StartDate, DateTime? EndDate, string Name, bool IsActive)?> GetAcademicSessionBoundsAsync(Guid academicYearId, Guid tenantId);
        Task<Guid?> GetCurrentAcademicSessionIdAsync(Guid tenantId);
        Task<Guid> CreateAsync(AdmissionWindow entity);
        Task<bool> UpdateAsync(AdmissionWindow entity);
        Task<bool> SoftDeleteAsync(Guid id, Guid tenantId, Guid? updatedBy);
        Task<bool> SetPausedAsync(Guid id, Guid tenantId, bool isPaused, Guid? updatedBy);
        Task<bool> SetActiveAsync(Guid id, Guid tenantId, bool isActive, Guid? updatedBy);
        Task<int> CopyFromSessionAsync(Guid tenantId, Guid sourceYearId, Guid targetYearId, Guid? userId);
        Task<AdmissionWindowPolicySettings> GetPolicySettingsAsync(Guid tenantId);
        Task SavePolicySettingsAsync(Guid tenantId, AdmissionWindowPolicySettings settings);
        Task<Guid> InsertOverrideLogAsync(AdmissionWindowOverrideLog log);
        Task<List<AdmissionWindowOverrideLog>> GetOverrideLogsAsync(Guid tenantId, Guid? academicYearId = null, string? admissionType = null, DateTime? fromUtc = null, DateTime? toUtc = null);
        Task LinkApplicationWindowAsync(Guid applicationId, Guid? windowId, bool overrideUsed, string? reason, Guid? overrideBy, DateTime? overrideAtUtc);
        Task LinkEnrollmentWindowAsync(Guid enrollmentId, Guid? windowId, bool overrideUsed, string? reason);
        Task<bool> CheckExistingStudentIdentityAsync(Guid tenantId, string? firstName, string? lastName, DateTime? dob, string? phone, string? aadhaarNumber);
    }
}
