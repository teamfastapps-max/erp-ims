using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.Entities;
using IMS.Models.ViewModels;

namespace IMS.Services.Interfaces
{
    public interface IExamService
    {
        Task<ExamIndexViewModel> GetExamListAsync(
            Guid tenantId, string searchTerm, Guid? courseId, Guid? batchId,
            string status, int pageNumber, int pageSize);

        Task<ExamDetailsViewModel> GetExamDetailsAsync(Guid id, Guid tenantId);
        Task<ExamFormViewModel> GetExamForEditAsync(Guid id, Guid tenantId);
        Task<ServiceResult> CreateExamAsync(ExamFormViewModel model, Guid tenantId);
        Task<ServiceResult> UpdateExamAsync(ExamFormViewModel model, Guid tenantId);
        Task<ServiceResult> DeleteExamAsync(Guid id, Guid tenantId);

        Task<MarksEntryViewModel> GetMarksEntryAsync(Guid examId, Guid tenantId);
        Task<ServiceResult> SaveMarksAsync(MarksEntryViewModel model, Guid tenantId);
        void PopulateDropdowns(ExamFormViewModel vm);

        // Exam Types Master
        Task<List<ExamType>> GetExamTypesAsync(Guid tenantId);
        Task<ServiceResult> SaveExamTypeAsync(ExamType examType, Guid tenantId);
        Task<ServiceResult> ToggleExamTypeActiveAsync(Guid id, Guid tenantId);
        Task<ServiceResult> DeleteExamTypeAsync(Guid id, Guid tenantId);

        // Subjects & Teacher Assignment
        Task<ExamSubjectConfigPageViewModel?> GetExamSubjectConfigAsync(Guid examId, Guid tenantId);
        Task<ServiceResult> SaveExamSubjectConfigAsync(Guid examId, Guid tenantId, List<ExamSubjectConfigRowViewModel> subjects);
        Task<ServiceResult> SaveTeacherAssignmentsAsync(Guid examId, Guid tenantId, List<(Guid ExamSubjectId, Guid StaffId)> assignments);

        // Routine & Invigilators
        Task<ExamRoutineViewModel?> GetExamRoutineAsync(Guid examId, Guid tenantId);
        Task<ServiceResult> SaveExamRoutineAsync(ExamRoutineViewModel model, Guid tenantId, string? actionBy = null);
        Task<ServiceResult> PublishRoutineAsync(Guid examId, Guid tenantId, string? actionBy = null);
        Task<List<(Guid ExamSubjectId, Guid StaffId, string StaffName, bool IsHead)>> GetInvigilatorsAsync(Guid examId, Guid tenantId);
        Task<ServiceResult> SaveInvigilatorsAsync(Guid examId, Guid tenantId, List<(Guid ExamSubjectId, Guid StaffId, bool IsHead)> allocations);

        // Grade Scales
        Task<List<GradeScaleViewModel>> GetGradeScalesAsync(Guid tenantId, Guid? gradeScaleId = null);
        Task<ServiceResult> SaveGradeScaleAsync(Guid tenantId, GradeScaleViewModel model);
        Task<ServiceResult> SaveGradeScaleItemsAsync(Guid tenantId, Guid gradeScaleId, List<GradeScaleItemViewModel> items);

        // Eligibility & Roll Numbers
        Task<ExamEligibilityViewModel?> GetEligibilityAsync(Guid examId, Guid tenantId);
        Task<ServiceResult> EvaluateEligibilityAsync(Guid examId, Guid tenantId, string? actionBy = null);
        Task<ServiceResult> GenerateRollNumbersAsync(Guid examId, Guid tenantId);
        Task<ServiceResult> UpdateEligibilityAsync(Guid examId, Guid studentId, Guid tenantId, bool isEligible, string? remarks);

        // Admit Cards
        Task<AdmitCardViewModel?> GetAdmitCardAsync(Guid studentId, Guid tenantId, Guid? examId);

        // Exam Attendance
        Task<ExamAttendanceViewModel?> GetExamAttendanceAsync(Guid examId, Guid examSubjectId, Guid tenantId);
        Task<ServiceResult> SaveExamAttendanceAsync(Guid examId, Guid examSubjectId, Guid tenantId, Guid markedById, string? markedByName, List<(Guid StudentId, string Status, string? Remarks)> entries);

        // Marks Entry & Workflow
        Task<BulkMarksEntryViewModel?> GetBulkMarksEntryAsync(Guid examId, Guid examSubjectId, Guid tenantId);
        Task<ServiceResult> SaveBulkMarksAsync(BulkMarksEntryViewModel model, Guid tenantId, Guid? updatedById = null, string? updatedByName = null);
        Task<ServiceResult> UpdateMarksWorkflowAsync(Guid examId, Guid examSubjectId, Guid tenantId, string action, string? remarks, Guid actionById, string actionBy);
        Task<ServiceResult> SubmitMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById);
        Task<ServiceResult> VerifyMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById);
        Task<ServiceResult> ApproveMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById);
        Task<ServiceResult> LockMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById);
        Task<MarksVerificationViewModel?> GetMarksVerificationAsync(Guid examId, Guid tenantId);

        // Results & Filtering
        Task<ExamResultViewModel?> GetResultsAsync(Guid examId, Guid tenantId, Guid? courseId = null, Guid? batchId = null, Guid? subjectId = null, string? resultStatus = null, string? searchTerm = null);
        Task<ServiceResult> CalculateResultsAsync(Guid examId, Guid tenantId);
        Task<ServiceResult> PublishResultsAsync(Guid examId, Guid tenantId, string publishedBy);
        Task<ServiceResult> UnpublishResultsAsync(Guid examId, Guid tenantId, string actionBy);

        // Marksheet
        Task<MarksheetViewModel?> GetMarksheetAsync(Guid examId, Guid studentId, Guid tenantId);

        // Analytics
        Task<ExamAnalyticsViewModel?> GetAnalyticsAsync(Guid examId, Guid tenantId);

        // Status Management
        Task<ServiceResult> PublishExamAsync(Guid examId, Guid tenantId, string? actionBy = null);
        Task<ServiceResult> UnpublishExamAsync(Guid examId, Guid tenantId, string? actionBy = null);
        Task<ServiceResult> CancelExamAsync(Guid examId, Guid tenantId, string? actionBy = null);

        // Student Promotion
        Task<PromotionProcessViewModel?> GetPromotionAsync(Guid examId, Guid tenantId);
        Task<ServiceResult> SavePromotionDecisionAsync(Guid examId, Guid studentId, Guid tenantId, Guid? targetBatchId, string decision, string? remarks);
        Task<ServiceResult> ConfirmPromotionAsync(Guid examId, Guid tenantId, Guid confirmedById);

        // Teacher Scoping & Summaries & Dashboard
        Task<List<TeacherAssignedPaperViewModel>> GetTeacherAssignedPapersAsync(Guid tenantId, Guid teacherId);
        Task<bool> HasTeacherPaperAccessAsync(Guid tenantId, Guid teacherId, Guid examSubjectId);
        Task<List<TeacherInvigilationDutyViewModel>> GetTeacherInvigilationDutiesAsync(Guid tenantId, Guid teacherId);
        Task<SubjectResultSummaryViewModel?> GetSubjectResultSummaryAsync(Guid tenantId, Guid examSubjectId);
        Task<ExamDashboardSummaryViewModel> GetDashboardSummaryAsync(Guid tenantId, Guid? teacherId = null);
    }
}
