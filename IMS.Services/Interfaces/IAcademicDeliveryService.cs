using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.Academic;
using IMS.Models.Portal;
using IMS.Services.Interfaces;
using Microsoft.AspNetCore.Http;

namespace IMS.Services.Interfaces
{
    public interface IAcademicDeliveryService
    {
        // Teacher Scoping
        Task<bool> HasTeacherScopeAsync(Guid tenantId, Guid userOrTeacherId, Guid batchId, Guid? subjectId = null);
        Task<bool> HasTeacherCourseScopeAsync(Guid tenantId, Guid userOrTeacherId, Guid courseId, Guid? subjectId = null);

        // Allocations & Substitutions
        Task<TeacherAllocationIndexViewModel> GetAllocationsPageAsync(Guid tenantId, Guid? academicYearId, Guid? batchId, Guid? teacherId);
        Task<ServiceResult> SaveAllocationAsync(Guid tenantId, TeacherAllocationFormModel model);
        Task<ServiceResult> BulkAssignAllocationsAsync(Guid tenantId, Guid academicYearId, Guid batchId, Guid teacherId, List<Guid> subjectIds);
        Task<ServiceResult> CopyAllocationsYearAsync(Guid tenantId, Guid sourceYearId, Guid targetYearId);
        Task<ServiceResult> DeleteAllocationAsync(Guid tenantId, Guid allocationId);
        Task<ServiceResult> CreateSubstitutionAsync(Guid tenantId, TeacherSubstitutionFormModel model);
        Task<ServiceResult> DeleteSubstitutionAsync(Guid tenantId, Guid substitutionId);

        // Student Electives & Cascades
        Task<StudentElectivePageViewModel> GetStudentElectivesPageAsync(Guid tenantId, Guid? academicYearId, Guid? batchId);
        Task<ServiceResult> SaveStudentElectivesAsync(Guid tenantId, Guid studentId, Guid batchId, Guid academicYearId, List<Guid> subjectIds);
        Task<List<(Guid Id, string Name, string Code)>> GetElectiveSubjectsByBatchAsync(Guid tenantId, Guid batchId);
        Task<List<(Guid Id, string Name, string Code)>> GetSubjectsByBatchAsync(Guid tenantId, Guid batchId);

        // Learning Hub (Lesson Plans, Materials, Online Classes, Diary)
        Task<LearningHubAdminViewModel> GetLearningHubAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, Guid? batchId, Guid? subjectId);
        Task<ServiceResult> SaveLessonPlanAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, LessonPlan model);
        Task<ServiceResult> DeleteLessonPlanAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, Guid id);
        Task<ServiceResult> SaveStudyMaterialAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, StudyMaterialFormModel model, string webRootPath);
        Task<ServiceResult> ToggleStudyMaterialPublishAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, Guid id, bool isPublished);
        Task<ServiceResult> DeleteStudyMaterialAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, Guid id);
        Task<ServiceResult> SaveOnlineClassAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, OnlineClassFormModel model);
        Task<ServiceResult> UpdateOnlineClassStatusAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, Guid id, string status);
        Task<ServiceResult> DeleteOnlineClassAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, Guid id);
        Task<ServiceResult> CreateDiaryEntryAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, StudentDiaryEntry model);
        Task<ServiceResult> DeleteDiaryEntryAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, Guid id);

        // Dashboards, Reports, & Holidays
        Task<AcademicDeliveryReportsViewModel> GetAdminReportsAsync(Guid tenantId, Guid? academicYearId);
        Task<TeacherWorkspaceViewModel> GetTeacherDashboardAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin);
        Task<string?> CheckHolidayOnDateAsync(Guid tenantId, DateTime date);
    }
}
