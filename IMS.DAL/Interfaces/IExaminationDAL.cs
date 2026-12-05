using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.Entities;
using IMS.Models.ViewModels;

namespace IMS.DAL.Interfaces
{
    public interface IExamRollNumberDAL
    {
        Task<List<ExamRollNumber>> GetByExamAsync(Guid examId, Guid tenantId);
        Task<AdmitCardViewModel?> GetAdmitCardAsync(Guid studentId, Guid tenantId, Guid? examId);
        Task<(bool Success, string Message)> EvaluateEligibilityAsync(Guid examId, Guid tenantId, string? actionBy = null);
        Task<(bool Success, string Message)> GenerateBatchRollNumbersWithMessageAsync(Guid examId, Guid tenantId, string? prefix = null);
        Task<bool> GenerateBatchRollNumbersAsync(Guid examId, Guid tenantId);
        Task<bool> UpdateEligibilityAsync(Guid examId, Guid studentId, Guid tenantId, bool isEligible, string remarks);
    }

    public interface IExamAttendanceDAL
    {
        Task<List<ExamAttendanceRecord>> GetByExamSubjectAsync(Guid examSubjectId, Guid tenantId);
        Task<List<ExamAttendanceRecord>> GetByExamAndSubjectAsync(Guid examId, Guid examSubjectId, Guid tenantId);
        Task<(bool Success, string Message)> SaveBulkAttendanceWithMessageAsync(Guid examId, Guid examSubjectId, Guid tenantId, Guid markedById, string? markedByName, List<(Guid StudentId, string Status, string Remarks)> entries);
        Task<bool> SaveBulkAttendanceAsync(Guid examId, Guid examSubjectId, Guid tenantId, Guid markedById, List<(Guid StudentId, string Status, string Remarks)> entries);
    }

    public interface IExamMarksDAL
    {
        Task<List<Mark>> GetByExamAsync(Guid examId, Guid tenantId);
        Task<List<Mark>> GetByExamSubjectAsync(Guid examSubjectId, Guid tenantId);
        Task<BulkMarksEntryViewModel?> GetBulkMarksEntryAsync(Guid examId, Guid examSubjectId, Guid tenantId);
        Task<(bool Success, string Message)> SaveBulkMarksWithMessageAsync(Guid examId, Guid examSubjectId, Guid tenantId, Guid? updatedById, string? updatedByName, List<StudentBulkMarkEntryViewModel> entries);
        Task<bool> SaveBulkMarksAsync(Guid examId, Guid examSubjectId, Guid tenantId, List<StudentBulkMarkEntryViewModel> entries);

        Task<(bool Success, string Message)> UpdateVerificationStatusAsync(Guid examId, Guid examSubjectId, Guid tenantId, string action, string? remarks, Guid actionById, string actionBy);
        Task<bool> SubmitMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById);
        Task<bool> VerifyMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById);
        Task<bool> ApproveMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById);
        Task<bool> LockMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById);
        Task<ExamSubjectSubmission?> GetSubmissionStatusAsync(Guid examSubjectId);
        Task<(List<SubjectVerificationStatusViewModel> Subjects, List<MarksAuditLogRowViewModel> AuditLog)> GetVerificationStatusAndLogAsync(Guid examId, Guid tenantId);
    }

    public interface IExamResultsDAL
    {
        Task<List<Result>> GetByExamAdminAsync(Guid examId, Guid tenantId);
        Task<List<Result>> GetFilteredAsync(Guid tenantId, Guid? examId, Guid? courseId, Guid? batchId, Guid? subjectId, string? resultStatus, string? searchTerm);
        Task<List<Result>> GetPublishedByStudentAsync(Guid studentId, Guid tenantId);
        Task<(bool Success, string Message)> CalculateResultsWithMessageAsync(Guid examId, Guid tenantId);
        Task<bool> CalculateResultsAsync(Guid examId, Guid tenantId);
        Task<(bool Success, string Message)> PublishResultsWithMessageAsync(Guid examId, Guid tenantId, string publishedBy);
        Task<bool> PublishResultsAsync(Guid examId, Guid tenantId, string publishedBy);
        Task<(bool Success, string Message)> UnpublishResultsAsync(Guid examId, Guid tenantId, string actionBy);
        Task<MarksheetViewModel?> GetMarksheetFromSpAsync(Guid examId, Guid studentId, Guid tenantId);
        Task<List<ResultPublicationHistory>> GetHistoryAsync(Guid examId, Guid tenantId);
    }

    public interface IExamAnalyticsDAL
    {
        Task<ExamAnalyticsViewModel> GetAnalyticsAsync(Guid examId, Guid tenantId);
    }

    public interface IPortalExaminationDAL
    {
        Task<List<PortalExamRoutineViewModel>> GetUpcomingExamsAsync(Guid studentId, Guid tenantId);
        Task<PortalExamRoutineViewModel?> GetExamRoutineAsync(Guid examId, Guid studentId, Guid tenantId);
        Task<AdmitCardViewModel?> GetAdmitCardAsync(Guid studentId, Guid tenantId);
        Task<List<PortalExamResultViewModel>> GetPublishedResultsAsync(Guid studentId, Guid tenantId);
        Task<PortalMarksheetViewModel?> GetMarksheetAsync(Guid examId, Guid studentId, Guid tenantId);
        Task<List<ExamAttendanceRecord>> GetExamAttendanceAsync(Guid examId, Guid studentId, Guid tenantId);
    }

    public interface IExamPromotionDAL
    {
        Task<List<StudentPromotionRowViewModel>> GetEligibleStudentsAsync(Guid examId, Guid tenantId);
        Task<bool> SaveDecisionAsync(Guid examId, Guid studentId, Guid tenantId, Guid? targetBatchId, string decision, string remarks);
        Task<bool> ConfirmBatchPromotionAsync(Guid examId, Guid tenantId, Guid confirmedById);
    }

    public interface IExamManagementDAL
    {
        // Exam Types
        Task<List<ExamType>> GetExamTypesAsync(Guid tenantId);
        Task<ExamType?> GetExamTypeByIdAsync(Guid id, Guid tenantId);
        Task<(bool Success, string Message, Guid Id)> SaveExamTypeAsync(ExamType examType, Guid tenantId);
        Task<bool> ToggleExamTypeActiveAsync(Guid id, Guid tenantId, bool? isActive = null);
        Task<bool> DeleteExamTypeAsync(Guid id, Guid tenantId);

        // Grade Scales
        Task<List<GradeScaleViewModel>> GetGradeScalesWithItemsAsync(Guid tenantId, Guid? gradeScaleId = null);
        Task<(bool Success, string Message, Guid? Id)> SaveGradeScaleAsync(Guid tenantId, GradeScaleViewModel model);
        Task<(bool Success, string Message)> SaveGradeScaleItemsAsync(Guid tenantId, Guid gradeScaleId, List<GradeScaleItemViewModel> items);

        // Teacher Scoping & Summaries
        Task<List<TeacherAssignedPaperViewModel>> GetTeacherAssignedPapersAsync(Guid tenantId, Guid teacherId);
        Task<bool> CheckTeacherPaperAccessAsync(Guid tenantId, Guid teacherId, Guid examSubjectId);
        Task<List<TeacherInvigilationDutyViewModel>> GetTeacherInvigilationDutiesAsync(Guid tenantId, Guid teacherId);
        Task<SubjectResultSummaryViewModel?> GetSubjectResultSummaryAsync(Guid tenantId, Guid examSubjectId);

        // Dashboard Widgets
        Task<ExamDashboardSummaryViewModel> GetDashboardSummaryAsync(Guid tenantId, Guid? teacherId = null);
    }
}
