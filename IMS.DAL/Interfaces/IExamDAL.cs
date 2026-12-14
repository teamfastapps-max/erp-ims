using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.Entities;
using IMS.Models.ViewModels;

namespace IMS.DAL.Interfaces
{
    public interface IExamDAL
    {
        Task<Exam> GetByIdAsync(Guid id, Guid tenantId);
        Task<(List<Exam> Items, int TotalCount)> GetPagedAsync(
            Guid tenantId, string searchTerm, Guid? courseId, Guid? batchId,
            string status, int pageNumber, int pageSize);
        Task<bool> IsCodeTakenAsync(Guid tenantId, string code, Guid? excludeId);
        Task<Guid> CreateAsync(Exam exam);
        Task<bool> UpdateAsync(Exam exam);
        Task<bool> DeleteAsync(Guid id, Guid tenantId);
        Task<bool> PublishExamAsync(Guid id, Guid tenantId, string? actionBy = null);
        Task<bool> UnpublishExamAsync(Guid id, Guid tenantId, string? actionBy = null);
        Task<bool> CancelExamAsync(Guid id, Guid tenantId, string? actionBy = null);
    }

    public interface IExamSubjectDAL
    {
        Task<List<ExamSubject>> GetByExamIdAsync(Guid examId);
        Task<List<ExamSubject>> GetConfiguredByExamAsync(Guid examId, Guid tenantId);
        Task<List<AvailableCourseSubjectViewModel>> GetAvailableSubjectsAsync(Guid examId, Guid tenantId);
        Task<(bool Success, string Message)> SaveSubjectConfigAsync(Guid examId, Guid tenantId, List<ExamSubjectConfigRowViewModel> subjects);
        Task<bool> SaveSubjectsAsync(Guid examId, List<ExamSubject> subjects);

        Task<List<ExamSubjectScheduleViewModel>> GetScheduleByExamIdAsync(Guid examId, Guid tenantId);
        Task<(bool Success, string Message)> SaveScheduleWithResultAsync(Guid examId, Guid tenantId, string? actionBy, List<ExamSubjectScheduleViewModel> schedule);
        Task<bool> SaveScheduleAsync(Guid examId, Guid tenantId, List<ExamSubjectScheduleViewModel> schedule);
        Task<(bool Success, string Message)> PublishRoutineAsync(Guid examId, Guid tenantId, string? actionBy);

        Task<List<(Guid ExamSubjectId, Guid StaffId, string StaffName, string EmployeeCode)>> GetAssignedTeachersAsync(Guid examId);
        Task<(bool Success, string Message)> SaveTeacherAssignmentsAsync(Guid examId, Guid tenantId, List<(Guid ExamSubjectId, Guid StaffId)> assignments);
        Task<List<(Guid StaffId, string StaffName, string StaffCode, string RoleType)>> GetStaffLookupAsync(Guid tenantId);
        Task<List<(Guid ClassroomId, string Name, int Capacity)>> GetClassroomsLookupAsync(Guid tenantId);
        Task<List<(Guid ExamSubjectId, Guid StaffId, string StaffName, bool IsHead)>> GetInvigilatorsByExamAsync(Guid examId, Guid tenantId);
        Task<(bool Success, string Message)> SaveInvigilatorsAsync(Guid examId, Guid tenantId, List<(Guid ExamSubjectId, Guid StaffId, bool IsHead)> allocations);
    }

    public interface IMarkDAL
    {
        Task<List<Mark>> GetByExamIdAsync(Guid examId);
        Task<bool> SaveMarksAsync(Guid examId, List<Mark> marks);
    }

    public interface IResultDAL
    {
        Task<List<Result>> GetByExamIdAsync(Guid examId);
        Task<bool> PublishResultsAsync(Guid examId, List<Result> results);
    }
}
