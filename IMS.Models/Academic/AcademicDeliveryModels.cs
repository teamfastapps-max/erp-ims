using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.Models.Academic
{
    public class TeacherSubjectAllocation
    {
        public Guid TSA_Id { get; set; }
        public Guid TSA_TenantId { get; set; }
        public Guid TSA_AcademicYearId { get; set; }
        public Guid TSA_BatchId { get; set; }
        public Guid TSA_SubjectId { get; set; }
        public Guid TSA_TeacherId { get; set; }
        public bool TSA_IsClassTeacher { get; set; }
        public int? TSA_MaxWeeklyPeriods { get; set; }
        public bool TSA_IsActive { get; set; } = true;
        public DateTime TSA_CreatedAt { get; set; }

        public string AcademicYearName { get; set; } = "-";
        public string BatchName { get; set; } = "-";
        public string? SectionName { get; set; }
        public string CourseName { get; set; } = "-";
        public string SubjectName { get; set; } = "-";
        public string? SubjectCode { get; set; }
        public string TeacherName { get; set; } = "-";
    }

    public class TeacherAllocationFormModel
    {
        public Guid? TSA_Id { get; set; }
        public Guid TSA_AcademicYearId { get; set; }
        public Guid TSA_BatchId { get; set; }
        public Guid TSA_SubjectId { get; set; }
        public Guid TSA_TeacherId { get; set; }
        public bool TSA_IsClassTeacher { get; set; }
        public int? TSA_MaxWeeklyPeriods { get; set; } = 24;
    }

    public class BulkAllocationItem
    {
        public Guid SubjectId { get; set; }
        public Guid TeacherId { get; set; }
        public bool IsClassTeacher { get; set; }
    }

    public class TeacherSubstitution
    {
        public Guid TSB_Id { get; set; }
        public Guid TSB_TenantId { get; set; }
        public Guid? TSB_TimetableId { get; set; }
        public Guid TSB_BatchId { get; set; }
        public Guid TSB_SubjectId { get; set; }
        public DateTime TSB_SubstitutionDate { get; set; }
        public TimeSpan? TSB_StartTime { get; set; }
        public TimeSpan? TSB_EndTime { get; set; }
        public Guid? TSB_OriginalTeacherId { get; set; }
        public Guid TSB_SubstituteTeacherId { get; set; }
        public string? TSB_Reason { get; set; }
        public string TSB_Status { get; set; } = "Active";

        public string BatchName { get; set; } = "-";
        public string SubjectName { get; set; } = "-";
        public string OriginalTeacherName { get; set; } = "-";
        public string SubstituteTeacherName { get; set; } = "-";
    }

    public class TeacherSubstitutionFormModel
    {
        public Guid? TSB_TimetableId { get; set; }
        public Guid TSB_BatchId { get; set; }
        public Guid TSB_SubjectId { get; set; }
        public DateTime TSB_SubstitutionDate { get; set; } = DateTime.Today;
        public string? TSB_StartTime { get; set; }
        public string? TSB_EndTime { get; set; }
        public Guid? TSB_OriginalTeacherId { get; set; }
        public Guid TSB_SubstituteTeacherId { get; set; }
        public string? TSB_Reason { get; set; }
    }

    public class StudentSubjectEnrollment
    {
        public Guid SSB_Id { get; set; }
        public Guid SSB_StudentId { get; set; }
        public Guid SSB_BatchId { get; set; }
        public Guid SSB_AcademicYearId { get; set; }
        public Guid SSB_SubjectId { get; set; }
        public string SSB_SubjectType { get; set; } = "Elective";
        public string StudentName { get; set; } = "-";
        public string StudentCode { get; set; } = "-";
        public string SubjectName { get; set; } = "-";
        public string SubjectCode { get; set; } = "-";
    }

    public class LessonPlan
    {
        public Guid LP_Id { get; set; }
        public Guid LP_TenantId { get; set; }
        public Guid? LP_AcademicYearId { get; set; }
        public Guid LP_BatchId { get; set; }
        public Guid LP_SubjectId { get; set; }
        public Guid LP_TeacherId { get; set; }
        public Guid? LP_SyllabusId { get; set; }
        public string LP_Title { get; set; } = string.Empty;
        public string? LP_Objectives { get; set; }
        public string? LP_Content { get; set; }
        public DateTime LP_PlannedDate { get; set; } = DateTime.Today;
        public int? LP_DurationMinutes { get; set; }
        public string? LP_AttachmentUrl { get; set; }
        public bool LP_IsSharedWithStudents { get; set; }
        public string LP_Status { get; set; } = "Draft";

        public string BatchName { get; set; } = "-";
        public string SubjectName { get; set; } = "-";
        public string TeacherName { get; set; } = "-";
        public string? SyllabusTitle { get; set; }
    }

    public class StudyMaterial
    {
        public Guid SM_Id { get; set; }
        public Guid SM_TenantId { get; set; }
        public Guid? SM_AcademicYearId { get; set; }
        public Guid SM_BatchId { get; set; }
        public Guid SM_SubjectId { get; set; }
        public Guid SM_TeacherId { get; set; }
        public Guid? SM_SyllabusId { get; set; }
        public string SM_Title { get; set; } = string.Empty;
        public string? SM_Description { get; set; }
        public string SM_MaterialType { get; set; } = "Document";
        public string SM_FileUrl { get; set; } = string.Empty;
        public bool SM_IsPublished { get; set; } = true;
        public DateTime SM_CreatedAt { get; set; }

        public string BatchName { get; set; } = "-";
        public string SubjectName { get; set; } = "-";
        public string TeacherName { get; set; } = "-";
    }

    public class StudyMaterialFormModel
    {
        public Guid? SM_Id { get; set; }
        public Guid SM_BatchId { get; set; }
        public Guid SM_SubjectId { get; set; }
        public Guid? SM_SyllabusId { get; set; }
        public string SM_Title { get; set; } = string.Empty;
        public string? SM_Description { get; set; }
        public string SM_MaterialType { get; set; } = "Document";
        public string? SM_FileUrl { get; set; }
        public IFormFile? UploadFile { get; set; }
        public bool SM_IsPublished { get; set; } = true;
    }

    public class OnlineClassSession
    {
        public Guid OC_Id { get; set; }
        public Guid OC_TenantId { get; set; }
        public Guid? OC_AcademicYearId { get; set; }
        public Guid OC_BatchId { get; set; }
        public Guid OC_SubjectId { get; set; }
        public Guid OC_TeacherId { get; set; }
        public string OC_Title { get; set; } = string.Empty;
        public string? OC_Description { get; set; }
        public DateTime OC_ScheduledDate { get; set; } = DateTime.Today;
        public TimeSpan OC_StartTime { get; set; }
        public TimeSpan OC_EndTime { get; set; }
        public string OC_MeetingUrl { get; set; } = string.Empty;
        public string? OC_Platform { get; set; } = "Google Meet";
        public string OC_Status { get; set; } = "Scheduled";
        public bool OC_IsPublished { get; set; } = true;

        public string BatchName { get; set; } = "-";
        public string SubjectName { get; set; } = "-";
        public string TeacherName { get; set; } = "-";
    }

    public class OnlineClassFormModel
    {
        public Guid? OC_Id { get; set; }
        public Guid OC_BatchId { get; set; }
        public Guid OC_SubjectId { get; set; }
        public string OC_Title { get; set; } = string.Empty;
        public string? OC_Description { get; set; }
        public DateTime OC_ScheduledDate { get; set; } = DateTime.Today;
        public string OC_StartTime { get; set; } = "10:00";
        public string OC_EndTime { get; set; } = "10:45";
        public string OC_MeetingUrl { get; set; } = string.Empty;
        public string OC_Platform { get; set; } = "Google Meet";
        public string OC_Status { get; set; } = "Scheduled";
        public bool OC_IsPublished { get; set; } = true;
    }

    public class StudentDiaryEntry
    {
        public Guid SD_Id { get; set; }
        public Guid SD_TenantId { get; set; }
        public Guid SD_BatchId { get; set; }
        public Guid? SD_StudentId { get; set; }
        public Guid? SD_SubjectId { get; set; }
        public Guid SD_TeacherId { get; set; }
        public DateTime SD_EntryDate { get; set; } = DateTime.Today;
        public string SD_Category { get; set; } = "General";
        public string SD_Title { get; set; } = string.Empty;
        public string SD_Note { get; set; } = string.Empty;
        public bool SD_IsPublished { get; set; } = true;
        public DateTime SD_CreatedAt { get; set; }

        public string BatchName { get; set; } = "-";
        public string? StudentName { get; set; }
        public string? SubjectName { get; set; }
        public string TeacherName { get; set; } = "-";
    }

    public class AcademicReportRow
    {
        public string PrimaryLabel { get; set; } = string.Empty;
        public string SecondaryLabel { get; set; } = string.Empty;
        public string DetailLabel { get; set; } = string.Empty;
        public int CountValue { get; set; }
    }

    public class MappingImpactSummary
    {
        public int TimetableCount { get; set; }
        public int HomeTaskCount { get; set; }
        public int AllocationCount { get; set; }
        public int StudentCount { get; set; }
        public bool HasImpact => TimetableCount > 0 || HomeTaskCount > 0 || AllocationCount > 0 || StudentCount > 0;
    }

    public class AcademicDeliveryReportsViewModel
    {
        public Guid? AcademicYearFilter { get; set; }
        public List<SelectListItem> AcademicYearOptions { get; set; } = new();
        public List<AcademicReportRow> UnassignedSubjects { get; set; } = new();
        public List<AcademicReportRow> TeachersWithNoLoad { get; set; } = new();
        public List<AcademicReportRow> OverloadedTeachers { get; set; } = new();
        public List<AcademicReportRow> BatchesWithoutClassTeacher { get; set; } = new();
        public List<AcademicReportRow> SubjectsWithoutSyllabus { get; set; } = new();
    }

    public class TeacherWorkspaceViewModel
    {
        public bool IsAdmin { get; set; }
        public string TeacherName { get; set; } = string.Empty;
        public List<TeacherSubjectAllocation> MyAllocations { get; set; } = new();
        public List<IMS.Models.Entities.Timetable> TodayPeriods { get; set; } = new();
        public List<TeacherSubstitution> TodaySubstitutions { get; set; } = new();
        public int PendingSubmissionsToReview { get; set; }
        public int UpcomingDeadlinesCount { get; set; }
        public List<IMS.Models.HomeTask.HomeTaskListItemViewModel> UpcomingTasks { get; set; } = new();
        public List<OnlineClassSession> UpcomingOnlineClasses { get; set; } = new();
        public string? TodayHolidayName { get; set; }
    }

    public class TeacherAllocationIndexViewModel
    {
        public Guid? AcademicYearFilter { get; set; }
        public Guid? BatchFilter { get; set; }
        public Guid? TeacherFilter { get; set; }
        public List<SelectListItem> AcademicYearOptions { get; set; } = new();
        public List<SelectListItem> BatchOptions { get; set; } = new();
        public List<SelectListItem> SubjectOptions { get; set; } = new();
        public List<SelectListItem> TeacherOptions { get; set; } = new();
        public List<TeacherSubjectAllocation> Allocations { get; set; } = new();
        public List<TeacherSubstitution> Substitutions { get; set; } = new();
    }

    public class StudentElectivePageViewModel
    {
        public Guid? AcademicYearId { get; set; }
        public Guid? BatchId { get; set; }
        public List<SelectListItem> AcademicYearOptions { get; set; } = new();
        public List<SelectListItem> BatchOptions { get; set; } = new();
        public List<SelectListItem> StudentOptions { get; set; } = new();
        public List<SelectListItem> ElectiveSubjectOptions { get; set; } = new();
        public List<StudentSubjectEnrollment> Enrollments { get; set; } = new();
    }

    public class LearningHubAdminViewModel
    {
        public Guid? BatchFilter { get; set; }
        public Guid? SubjectFilter { get; set; }
        public bool IsAdmin { get; set; }
        public List<SelectListItem> BatchOptions { get; set; } = new();
        public List<SelectListItem> SubjectOptions { get; set; } = new();
        public List<SelectListItem> StudentOptions { get; set; } = new();
        public List<SelectListItem> SyllabusOptions { get; set; } = new();
        public List<LessonPlan> LessonPlans { get; set; } = new();
        public List<StudyMaterial> StudyMaterials { get; set; } = new();
        public List<OnlineClassSession> OnlineClasses { get; set; } = new();
        public List<StudentDiaryEntry> DiaryEntries { get; set; } = new();
    }
}
