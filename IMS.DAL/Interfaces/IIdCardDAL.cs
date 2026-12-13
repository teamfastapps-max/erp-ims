using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.IdCard;

namespace IMS.DAL.Interfaces
{
    public interface IIdCardDAL
    {
        Task<IdCardSchoolProfile> GetSchoolProfileAsync(Guid tenantId);
        Task<(bool StudentPortalEnabled, string VerifyHmacKey)> GetSettingsAsync(Guid tenantId);
        Task SaveSettingAsync(Guid tenantId, string settingKey, string jsonValue);

        Task<List<IdCardTemplate>> GetTemplatesAsync(Guid tenantId, string? cardType = null, bool activeOnly = false);
        Task<IdCardTemplate?> GetTemplateByIdAsync(Guid tenantId, Guid templateId);
        Task<IdCardTemplate?> GetDefaultTemplateAsync(Guid tenantId, string cardType);
        Task<Guid> SaveTemplateAsync(IdCardTemplate template, Guid userId);
        Task<bool> SetDefaultTemplateAsync(Guid tenantId, Guid templateId, Guid userId);
        Task<bool> ToggleTemplateStatusAsync(Guid tenantId, Guid templateId, bool isActive, Guid userId);
        Task<bool> DeleteTemplateAsync(Guid tenantId, Guid templateId, Guid userId);

        Task<List<IdCardPersonRow>> GetPeopleForSelectionAsync(
            Guid tenantId,
            IdCardSelectionFilter filter,
            IReadOnlyCollection<Guid>? teacherAllowedBatchIds = null);

        Task<List<IdCardPersonRow>> GetPeopleByIdsAsync(
            Guid tenantId,
            string cardType,
            Guid? academicYearId,
            IReadOnlyCollection<Guid> personIds,
            IReadOnlyCollection<Guid>? teacherAllowedBatchIds = null);

        Task<(Guid? TeacherId, HashSet<Guid> AssignedBatchIds)> GetTeacherClassScopeAsync(Guid tenantId, Guid userId);

        Task<(Guid? FeeCategoryId, decimal Amount, string FeeName)> FindActiveReprintFeeRuleAsync(Guid tenantId, Guid? academicYearId);

        Task<(Guid BatchId, string BatchCode, List<IdCardPrintRecord> Records, int FeeInvoicesCreated)> CreatePrintBatchAsync(
            Guid tenantId,
            IdCardPrintLog log,
            List<IdCardPrintRecord> records,
            bool applyReprintFee,
            Guid? userId);

        Task UpdateBatchProgressAsync(
            Guid tenantId,
            Guid batchId,
            string status,
            int processedCount,
            int skippedCount,
            string? outputFilePath,
            string? outputMimeType,
            string? errorMessage = null,
            bool isCompleted = false);

        Task<IdCardPrintLog?> GetPrintLogByIdAsync(Guid tenantId, Guid batchId);
        Task<List<IdCardPrintLog>> GetPrintHistoryAsync(Guid tenantId, IdCardHistoryFilter filter);
        Task<List<IdCardPrintRecord>> GetBatchPrintRecordsAsync(Guid tenantId, Guid batchId);
        Task<IdCardPrintRecord?> GetPrintRecordByIdAsync(Guid tenantId, Guid printId);

        Task<bool> MarkBatchPrintedAsync(Guid tenantId, Guid batchId, Guid userId);
        Task<bool> CancelPrintRecordAsync(Guid tenantId, Guid printId, Guid userId, string reason);

        Task<IdCardVerifyResult?> GetVerifyByTokenAsync(string verifyToken);
        Task<IdCardPrintRecord?> GetLatestActiveStudentCardAsync(Guid tenantId, Guid studentId);

        Task<(List<(Guid Id, string Name, DateTime EndDate, bool IsCurrent)> Sessions,
              List<(Guid Id, string Name)> Courses,
              List<(Guid Id, string Name)> Batches,
              List<string> Sections,
              List<string> Streams,
              List<(Guid Id, string Name)> TransportRoutes,
              List<string> Departments)> GetFilterLookupsAsync(Guid tenantId, Guid? academicYearId);

        Task<DateTime?> GetAcademicYearEndDateAsync(Guid tenantId, Guid? academicYearId);
    }
}
