using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.Academic;
using IMS.Models.Entities;
using IMS.Models.HomeTask;
using IMS.Models.Portal;

namespace IMS.DAL.Interfaces
{
    public interface IAcademicDeliveryDAL
    {
        // Teacher Allocations & Scope
        Task<List<TeacherSubjectAllocation>> GetAllocationsAsync(Guid tenantId, Guid? academicYearId = null, Guid? batchId = null, Guid? teacherId = null);
        Task<bool> UpsertAllocationAsync(Guid tenantId, TeacherAllocationFormModel model);
        Task<bool> DeleteAllocationAsync(Guid tenantId, Guid allocationId);
        Task<int> CopyAllocationsFromYearAsync(Guid tenantId, Guid sourceYearId, Guid targetYearId);
        Task<bool> HasTeacherScopeAsync(Guid tenantId, Guid teacherOrUserId, Guid batchId, Guid? subjectId = null);
        Task<bool> HasTeacherCourseScopeAsync(Guid tenantId, Guid teacherOrUserId, Guid courseId, Guid? subjectId = null);
        Task<HashSet<Guid>> GetTeacherScopedBatchIdsAsync(Guid tenantId, Guid teacherOrUserId);

        // Substitutions
        Task<List<TeacherSubstitution>> GetSubstitutionsAsync(Guid tenantId, Guid? batchId = null, Guid? substituteTeacherId = null, DateTime? onDate = null);
        Task<Guid> CreateSubstitutionAsync(Guid tenantId, TeacherSubstitutionFormModel model);
        Task<bool> DeleteSubstitutionAsync(Guid tenantId, Guid substitutionId);

        // Student Electives
        Task<List<StudentSubjectEnrollment>> GetStudentElectivesAsync(Guid tenantId, Guid? batchId = null, Guid? studentId = null);
        Task<bool> SaveStudentElectivesAsync(Guid tenantId, Guid studentId, Guid batchId, Guid academicYearId, List<Guid> subjectIds);
        Task<List<(Guid Id, string Name, string Code)>> GetElectiveSubjectsByBatchAsync(Guid tenantId, Guid batchId);
        Task<List<(Guid Id, string Name, string Code)>> GetSubjectsByBatchAsync(Guid tenantId, Guid batchId);

        // Holidays & PeriodSlots lookup
        Task<string?> CheckHolidayOnDateAsync(Guid tenantId, DateTime date, Guid? branchId = null);
        Task<List<PortalHolidayDto>> GetUpcomingHolidaysAsync(Guid tenantId, int count = 10);
        Task<List<(Guid Id, string Name, string StartTime, string EndTime, bool IsBreak)>> GetActivePeriodSlotsAsync(Guid tenantId);

        // Lesson Plans
        Task<List<LessonPlan>> GetLessonPlansAsync(Guid tenantId, Guid? batchId = null, Guid? subjectId = null, Guid? teacherId = null, bool studentViewOnly = false);
        Task<LessonPlan?> GetLessonPlanByIdAsync(Guid tenantId, Guid id);
        Task<Guid> UpsertLessonPlanAsync(LessonPlan plan);
        Task<bool> DeleteLessonPlanAsync(Guid tenantId, Guid id);

        // Study Materials
        Task<List<StudyMaterial>> GetStudyMaterialsAsync(Guid tenantId, Guid? batchId = null, Guid? subjectId = null, Guid? teacherId = null, bool studentViewOnly = false);
        Task<StudyMaterial?> GetStudyMaterialByIdAsync(Guid tenantId, Guid id);
        Task<Guid> CreateStudyMaterialAsync(StudyMaterial item);
        Task<bool> ToggleStudyMaterialPublishAsync(Guid tenantId, Guid id, bool isPublished);
        Task<bool> DeleteStudyMaterialAsync(Guid tenantId, Guid id);

        // Online Classes
        Task<List<OnlineClassSession>> GetOnlineClassesAsync(Guid tenantId, Guid? batchId = null, Guid? subjectId = null, Guid? teacherId = null, bool studentViewOnly = false);
        Task<OnlineClassSession?> GetOnlineClassByIdAsync(Guid tenantId, Guid id);
        Task<Guid> UpsertOnlineClassAsync(OnlineClassSession session);
        Task<bool> UpdateOnlineClassStatusAsync(Guid tenantId, Guid id, string status);
        Task<bool> DeleteOnlineClassAsync(Guid tenantId, Guid id);

        // Student Diary
        Task<List<StudentDiaryEntry>> GetDiaryEntriesAsync(Guid tenantId, Guid? batchId = null, Guid? studentId = null, Guid? teacherId = null, bool studentViewOnly = false);
        Task<Guid> CreateDiaryEntryAsync(StudentDiaryEntry entry);
        Task<bool> DeleteDiaryEntryAsync(Guid tenantId, Guid id);

        // Admin Reports & Teacher Dashboard
        Task<AcademicDeliveryReportsViewModel> GetAdminReportsAsync(Guid tenantId, Guid? academicYearId = null);
        Task<TeacherWorkspaceViewModel> GetTeacherDashboardAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin);
        Task<(List<LessonPlan> Lessons, List<StudyMaterial> Materials, List<OnlineClassSession> Classes, List<StudentDiaryEntry> Diary)> GetStudentLearningFeedAsync(Guid tenantId, Guid studentId);
    }
}
