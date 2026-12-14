using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using IMS.Models.IdCard;

namespace IMS.Services.Interfaces
{
    public interface IIdCardService
    {
        Task<IdCardUserContext> BuildUserContextAsync(Guid tenantId, Guid userId, string? userName, bool isAdmin, bool canManageTemplates, bool canPrint, bool canReprint, bool canViewHistory, bool isTeacher, bool isStudentOrGuardian);

        Task<IdCardIndexPageViewModel> GetIndexPageModelAsync(Guid tenantId, string cardType, IdCardUserContext user, Guid? sessionId = null);
        Task<IdCardSchoolProfile> GetSchoolProfileAsync(Guid tenantId);
        Task<List<IdCardTemplate>> GetTemplatesAsync(Guid tenantId, string? cardType = null, bool activeOnly = false);
        Task<IdCardTemplate?> GetTemplateByIdAsync(Guid tenantId, Guid templateId);
        Task<(bool Success, string Message, Guid Id)> SaveTemplateAsync(Guid tenantId, IdCardTemplateSaveRequest request, Guid userId);
        Task<(bool Success, string Message, Guid Id)> CloneTemplateAsync(Guid tenantId, Guid sourceTemplateId, Guid userId);
        Task<(bool Success, string Message)> SetDefaultTemplateAsync(Guid tenantId, Guid templateId, Guid userId);
        Task<(bool Success, string Message)> ToggleTemplateStatusAsync(Guid tenantId, Guid templateId, bool isActive, Guid userId);
        Task<(bool Success, string Message)> DeleteTemplateAsync(Guid tenantId, Guid templateId, Guid userId);
        Task<(bool Success, string Message, string? Url)> UploadTemplateAssetAsync(Guid tenantId, Stream fileStream, string fileName, long length, string assetKind);

        Task<byte[]?> PreviewTemplatePdfAsync(Guid tenantId, Guid templateId, Guid? samplePersonId, string verifyBaseUrl);
        Task<(bool Allowed, string Message, byte[]? PdfBytes)> PreviewSelectedAsync(Guid tenantId, string cardType, Guid templateId, Guid? academicYearId, List<Guid> personIds, string sideMode, string paperLayout, bool cropMarks, IdCardUserContext user, string verifyBaseUrl);
        Task<(List<IdCardPrintLog> Logs, List<(Guid Id, string Name, DateTime EndDate, bool IsCurrent)> Sessions)> GetHistoryPageDataAsync(Guid tenantId, IdCardHistoryFilter filter);

        Task<(bool Allowed, string Message, List<IdCardPersonRow> Rows)> SearchPeopleAsync(Guid tenantId, IdCardSelectionFilter filter, IdCardUserContext user);

        Task<IdCardGenerateResult> GenerateBatchAsync(Guid tenantId, IdCardBatchGenerateRequest request, IdCardUserContext user, string verifyBaseUrl);
        Task ProcessQueuedBatchAsync(Guid tenantId, Guid batchId, string verifyBaseUrl);

        Task<IdCardPrintLog?> GetBatchStatusAsync(Guid tenantId, Guid batchId);
        Task<List<IdCardPrintLog>> GetPrintHistoryAsync(Guid tenantId, IdCardHistoryFilter filter);
        Task<List<IdCardPrintRecord>> GetBatchRecordsAsync(Guid tenantId, Guid batchId);
        Task<(bool Success, string Message)> MarkBatchPrintedAsync(Guid tenantId, Guid batchId, IdCardUserContext user);
        Task<(bool Success, string Message)> CancelCardAsync(Guid tenantId, Guid printId, string reason, IdCardUserContext user);

        Task<string> CreateDownloadTokenUrlAsync(Guid tenantId, Guid batchId, TimeSpan? ttl = null);
        Task<(bool Allowed, string Message, string? FullPath, string? MimeType, string? FileName)> ResolveAuthorizedDownloadAsync(Guid tenantId, Guid batchId, string? token);

        Task<IdCardVerifyResult> VerifyPublicTokenAsync(string? token);
        Task<bool> IsStudentPortalDownloadEnabledAsync(Guid tenantId);
        Task SetStudentPortalEnabledAsync(Guid tenantId, bool enabled);
        Task<(bool Enabled, IdCardPrintRecord? Card, byte[]? PdfBytes)> GetStudentPortalCardAsync(Guid tenantId, Guid studentId, string verifyBaseUrl, bool includePdf);
    }
}
