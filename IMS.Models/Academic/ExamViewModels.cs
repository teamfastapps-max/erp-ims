using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.Models.ViewModels
{
    public class ExamListItemViewModel
    {
        public Guid EX_Id { get; set; }
        public string EX_Code { get; set; }
        public string EX_Name { get; set; }
        public string ExamTypeName { get; set; }
        public string CourseName { get; set; }
        public string BatchName { get; set; }
        public string AcademicYearName { get; set; }
        public DateTime EX_StartDate { get; set; }
        public DateTime EX_EndDate { get; set; }
        public string EX_Status { get; set; }
    }

    public class ExamIndexViewModel
    {
        public List<ExamListItemViewModel> Exams { get; set; } = new();
        public string SearchTerm { get; set; }
        public Guid? CourseFilter { get; set; }
        public Guid? BatchFilter { get; set; }
        public string StatusFilter { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public int TotalCount { get; set; }
        public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
        public List<SelectListItem> CourseOptions { get; set; } = new();
        public List<SelectListItem> BatchOptions { get; set; } = new();
        public List<SelectListItem> StatusOptions { get; set; } = new();
    }

    public class ExamFormViewModel
    {
        public Guid? EX_Id { get; set; }
        public Guid EX_AcademicYearId { get; set; }
        public Guid EX_CourseId { get; set; }
        public Guid EX_BatchId { get; set; }
        public Guid EX_ExamTypeId { get; set; }
        public string EX_Name { get; set; }
        public string EX_Code { get; set; }
        public DateTime EX_StartDate { get; set; } = DateTime.Today;
        public DateTime EX_EndDate { get; set; } = DateTime.Today;
        public string EX_Status { get; set; } = "Draft";

        public List<SelectListItem> AcademicYearOptions { get; set; } = new();
        public List<SelectListItem> CourseOptions { get; set; } = new();
        public List<SelectListItem> BatchOptions { get; set; } = new();
        public List<SelectListItem> ExamTypeOptions { get; set; } = new();
        public List<SelectListItem> StatusOptions { get; set; } = new();
    }

    public class ExamDetailsViewModel
    {
        public Guid EX_Id { get; set; }
        public string EX_Code { get; set; }
        public string EX_Name { get; set; }
        public string ExamTypeName { get; set; }
        public string CourseName { get; set; }
        public string BatchName { get; set; }
        public string AcademicYearName { get; set; }
        public DateTime EX_StartDate { get; set; }
        public DateTime EX_EndDate { get; set; }
        public string EX_Status { get; set; }
        public DateTime EX_CreatedAt { get; set; }
        public DateTime EX_UpdatedAt { get; set; }
        public List<ExamSubjectViewModel> Subjects { get; set; } = new();
    }

    public class ExamSubjectViewModel
    {
        public Guid? ES_Id { get; set; }
        public Guid ES_SubjectId { get; set; }
        public string? SubjectName { get; set; }
        public string? SubjectCode { get; set; }
        public decimal ES_MaxMarks { get; set; }
        public decimal ES_PassMarks { get; set; }
        public decimal? ES_Weightage { get; set; }

        public List<SelectListItem> SubjectOptions { get; set; } = new();
    }

    public class MarksEntryViewModel
    {
        public Guid ExamId { get; set; }
        public string ExamName { get; set; }
        public string ExamCode { get; set; }
        public List<ExamSubjectEntryViewModel> Subjects { get; set; } = new();
    }

    public class ExamSubjectEntryViewModel
    {
        public Guid ExamSubjectId { get; set; }
        public string SubjectName { get; set; }
        public decimal MaxMarks { get; set; }
        public decimal PassMarks { get; set; }
        public List<StudentMarkEntryViewModel> Students { get; set; } = new();
    }

    public class StudentMarkEntryViewModel
    {
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public decimal? MarksObtained { get; set; }
        public string? Remarks { get; set; }
    }

    // ─── Routine Management ──────────────────────────────────────────────────────────
    public class ExamRoutineViewModel
    {
        public Guid ExamId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public string ExamCode { get; set; } = string.Empty;
        public string ExamStatus { get; set; } = "Draft";
        public DateTime? RoutinePublishedAt { get; set; }
        public List<ExamSubjectScheduleViewModel> Subjects { get; set; } = new();
        public List<ExamSubjectScheduleViewModel> Schedule { get => Subjects; set => Subjects = value; }
        public List<SelectListItem> ClassroomOptions { get; set; } = new();
        public List<SelectListItem> StaffOptions { get; set; } = new();
    }

    public class ExamSubjectScheduleViewModel
    {
        public Guid ES_Id { get; set; }
        public Guid ES_SubjectId { get; set; }
        public string SubjectName { get; set; } = string.Empty;
        public string? SubjectCode { get; set; }
        public decimal ES_MaxMarks { get; set; }
        public decimal ES_PassMarks { get; set; }
        public decimal? ES_Weightage { get; set; }
        public string SubjectType { get; set; } = "Compulsory";
        public decimal? TheoryMaxMarks { get; set; }
        public decimal? TheoryMax { get => TheoryMaxMarks; set => TheoryMaxMarks = value; }
        public decimal? PracticalMaxMarks { get; set; }
        public decimal? PracticalMax { get => PracticalMaxMarks; set => PracticalMaxMarks = value; }
        public decimal? InternalMaxMarks { get; set; }
        public decimal? InternalMax { get => InternalMaxMarks; set => InternalMaxMarks = value; }
        public decimal? ProjectMaxMarks { get; set; }
        public decimal? ProjectMax { get => ProjectMaxMarks; set => ProjectMaxMarks = value; }
        public DateTime? ExamDate { get; set; }
        public TimeSpan? StartTime { get; set; }
        public TimeSpan? EndTime { get; set; }
        public int? Duration { get; set; }
        public int? DurationMins { get => Duration; set => Duration = value; }
        public Guid? ClassroomId { get; set; }
        public string? Classroom { get; set; }
        public string? ClassroomName { get => Classroom; set => Classroom = value; }
        public Guid? InvigilatorId { get; set; }
        public string? Invigilator { get; set; }
        public string? InvigilatorName { get => Invigilator; set => Invigilator = value; }
        public string? CentreName { get; set; }
        public int? SequenceNo { get; set; }
        public List<SelectListItem> ClassroomOptions { get; set; } = new();
        public List<SelectListItem> InvigilatorOptions { get; set; } = new();
    }

    // ─── Eligibility & Roll Numbers ──────────────────────────────────────────────────
    public class ExamEligibilityViewModel
    {
        public Guid ExamId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public List<StudentEligibilityRowViewModel> Students { get; set; } = new();
        public int EligibleCount => Students?.Count(s => s.IsEligible) ?? 0;
        public int IneligibleCount => Students?.Count(s => !s.IsEligible) ?? 0;
    }

    public class StudentEligibilityRowViewModel
    {
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public string? RollNumber { get; set; }
        public bool IsEligible { get; set; } = true;
        public string? Remarks { get; set; }
        public string? EligibilityRemarks { get => Remarks; set => Remarks = value; }
    }

    // ─── Admit Card Management ────────────────────────────────────────────────────────
    public class AdmitCardViewModel
    {
        public Guid ExamId { get; set; }
        public Guid StudentId { get; set; }
        public string? RollNumber { get; set; }
        public bool IsEligible { get; set; } = true;
        public string StudentCode { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public string? AdmissionNumber { get; set; }
        public DateTime? DateOfBirth { get; set; }
        public string? Gender { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public string ExamCode { get; set; } = string.Empty;
        public DateTime ExamStartDate { get; set; }
        public DateTime ExamEndDate { get; set; }
        public string? CourseName { get; set; }
        public string? BatchName { get; set; }
        public string? AcademicYearName { get; set; }
        public string? PhotoUrl { get; set; }
        public string? EligibilityRemarks { get; set; }
        public string? OrganisationName { get; set; }
        public string? OrganisationLogoUrl { get; set; }
        public string? BranchName { get; set; }
        public List<ExamSubjectScheduleViewModel> SubjectSchedule { get; set; } = new();
    }

    // ─── Exam Attendance ─────────────────────────────────────────────────────────────
    public class ExamAttendanceViewModel
    {
        public Guid ExamId { get; set; }
        public Guid ExamSubjectId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public string SubjectName { get; set; } = string.Empty;
        public List<StudentAttendanceEntryViewModel> Students { get; set; } = new();
    }

    public class StudentAttendanceEntryViewModel
    {
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public string AttendanceStatus { get; set; } = "Present";
        public string? Remarks { get; set; }
    }

    // ─── Bulk Marks Entry ────────────────────────────────────────────────────────────
    public class BulkMarksEntryViewModel
    {
        public Guid ExamId { get; set; }
        public Guid ExamSubjectId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public string? ExamCode { get; set; }
        public string? CourseName { get; set; }
        public string? BatchName { get; set; }
        public string SubjectName { get; set; } = string.Empty;
        public decimal MaxMarks { get; set; }
        public decimal PassMarks { get; set; }
        public bool HasTheory { get; set; } = true;
        public bool HasPractical { get; set; }
        public bool HasInternal { get; set; }
        public bool HasProject { get; set; }
        public decimal? TheoryMaxMarks { get; set; }
        public decimal? PracticalMaxMarks { get; set; }
        public decimal? InternalMaxMarks { get; set; }
        public decimal? ProjectMaxMarks { get; set; }
        public string CurrentStatus { get; set; } = "Draft";
        public bool IsEditable => string.Equals(CurrentStatus, "Draft", StringComparison.OrdinalIgnoreCase);
        public List<StudentBulkMarkEntryViewModel> Students { get; set; } = new();
        public List<MarksAuditLogRowViewModel> AuditTrail { get; set; } = new();
    }

    public class StudentBulkMarkEntryViewModel
    {
        public Guid StudentId { get; set; }
        public string? RollNumber { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public decimal? MarksObtained { get; set; }
        public decimal? TheoryMarks { get; set; }
        public decimal? PracticalMarks { get; set; }
        public decimal? InternalMarks { get; set; }
        public decimal? ProjectMarks { get; set; }
        public bool IsAbsent { get; set; }
        public bool IsExempt { get; set; }
        public string? Remarks { get; set; }
        public string SubmissionStatus { get; set; } = "Draft";
        public string? UpdatedByName { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }

    public class MarksAuditLogRowViewModel
    {
        public Guid AuditId { get; set; }
        public Guid ExamSubjectId { get; set; }
        public string? SubjectName { get; set; }
        public string? FromStatus { get; set; }
        public string ToStatus { get; set; } = string.Empty;
        public string ActionBy { get; set; } = string.Empty;
        public DateTime ActionAt { get; set; }
        public string? Remarks { get; set; }
    }

    // ─── Marks Verification Workflow ──────────────────────────────────────────────────
    public class MarksVerificationViewModel
    {
        public Guid ExamId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public List<SubjectVerificationStatusViewModel> Subjects { get; set; } = new();
        public List<MarksAuditLogRowViewModel> AuditTrail { get; set; } = new();
    }

    public class SubjectVerificationStatusViewModel
    {
        public Guid ExamSubjectId { get; set; }
        public string SubjectName { get; set; } = string.Empty;
        public string CurrentStatus { get; set; } = "Draft";
        public DateTime? SubmittedAt { get; set; }
        public DateTime? VerifiedAt { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public DateTime? LockedAt { get; set; }
        public int TotalStudents { get; set; }
        public int MarksEntered { get; set; }
    }

    // ─── Results Processing & Publication ─────────────────────────────────────────────
    public class ExamResultViewModel
    {
        public Guid ExamId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public string ExamCode { get; set; } = string.Empty;
        public string? CourseName { get; set; }
        public string? BatchName { get; set; }
        public string? ExamStatus { get; set; }
        public DateTime? PublishedAt { get; set; }
        public Guid? CourseFilter { get; set; }
        public Guid? BatchFilter { get; set; }
        public Guid? SubjectFilter { get; set; }
        public string? StatusFilter { get; set; }
        public string? SearchTerm { get; set; }
        public List<SelectListItem> ExamOptions { get; set; } = new();
        public List<SelectListItem> CourseOptions { get; set; } = new();
        public List<SelectListItem> BatchOptions { get; set; } = new();
        public List<SelectListItem> SubjectOptions { get; set; } = new();
        public List<StudentResultRowViewModel> Results { get; set; } = new();
        public int TotalStudents => Results?.Count ?? 0;
        public int PassCount => Results?.Count(r => r.ResultStatus == "Pass") ?? 0;
        public int FailCount => Results?.Count(r => r.ResultStatus == "Fail") ?? 0;
        public decimal PassPercentage => TotalStudents > 0 ? Math.Round((decimal)PassCount / TotalStudents * 100, 2) : 0;
    }

    public class StudentResultRowViewModel
    {
        public Guid StudentId { get; set; }
        public Guid ExamId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public string? RollNumber { get; set; }
        public string? ExamName { get; set; }
        public string? CourseName { get; set; }
        public string? BatchName { get; set; }
        public decimal TotalMarks { get; set; }
        public decimal MarksObtained { get; set; }
        public decimal Percentage { get; set; }
        public string? Grade { get; set; }
        public decimal? GradePoint { get; set; }
        public string? Division { get; set; }
        public int? Rank { get; set; }
        public string ResultStatus { get; set; } = "Pending";
        public string? Remarks { get; set; }
        public DateTime? PublishedAt { get; set; }
    }

    // ─── Marksheet & Report Card ──────────────────────────────────────────────────────
    public class MarksheetViewModel
    {
        public Guid ExamId { get; set; }
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public string? RollNumber { get; set; }
        public string CourseName { get; set; } = string.Empty;
        public string BatchName { get; set; } = string.Empty;
        public string ExamName { get; set; } = string.Empty;
        public string? AcademicYear { get; set; }
        public List<SubjectMarksheetRowViewModel> Subjects { get; set; } = new();
        public decimal TotalMaxMarks => Subjects?.Sum(s => s.MaxMarks) ?? 0;
        public decimal TotalObtained => Subjects?.Sum(s => s.MarksObtained ?? 0) ?? 0;
        public decimal Percentage => TotalMaxMarks > 0 ? Math.Round(TotalObtained / TotalMaxMarks * 100, 2) : 0;
        public string? OverallGrade { get; set; }
        public decimal? GradePoint { get; set; }
        public string? Division { get; set; }
        public int? Rank { get; set; }
        public string ResultStatus { get; set; } = "Pass";
        public string? Remarks { get; set; }
        public DateTime? PublishedAt { get; set; }
    }

    public class SubjectMarksheetRowViewModel
    {
        public string SubjectName { get; set; } = string.Empty;
        public string? SubjectCode { get; set; }
        public decimal MaxMarks { get; set; }
        public decimal PassMarks { get; set; }
        public decimal? MarksObtained { get; set; }
        public decimal? TheoryMarks { get; set; }
        public decimal? PracticalMarks { get; set; }
        public decimal? InternalMarks { get; set; }
        public decimal? ProjectMarks { get; set; }
        public decimal? Percentage { get; set; }
        public string? Grade { get; set; }
        public bool IsAbsent { get; set; }
        public bool IsExempt { get; set; }
        public string SubjectStatus { get; set; } = "Pass";
    }

    // ─── Analytics ───────────────────────────────────────────────────────────────────
    public class ExamAnalyticsViewModel
    {
        public Guid ExamId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public int TotalStudents { get; set; }
        public int PassCount { get; set; }
        public int FailCount { get; set; }
        public decimal AvgPercentage { get; set; }
        public decimal HighestPercentage { get; set; }
        public decimal LowestPercentage { get; set; }
        public decimal PassPercentage => TotalStudents > 0 ? Math.Round((decimal)PassCount / TotalStudents * 100, 2) : 0;
        public List<SubjectAnalyticsViewModel> SubjectStats { get; set; } = new();
        public List<GradeDistributionViewModel> GradeDistribution { get; set; } = new();
    }

    public class SubjectAnalyticsViewModel
    {
        public string SubjectName { get; set; } = string.Empty;
        public decimal MaxMarks { get; set; }
        public decimal AvgMarks { get; set; }
        public decimal MaxObtained { get; set; }
        public decimal MinObtained { get; set; }
        public int StudentCount { get; set; }
        public int PassCount { get; set; }
        public decimal PassPercentage => StudentCount > 0 ? Math.Round((decimal)PassCount / StudentCount * 100, 2) : 0;
    }

    public class GradeDistributionViewModel
    {
        public string Grade { get; set; } = string.Empty;
        public int StudentCount { get; set; }
        public decimal Percentage { get; set; }
    }

    // ─── Student/Guardian Portal ──────────────────────────────────────────────────────
    public class PortalExamRoutineViewModel
    {
        public Guid ExamId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public string ExamCode { get; set; } = string.Empty;
        public string ExamStatus { get; set; } = string.Empty;
        public string? ExamTypeName { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string? RollNumber { get; set; }
        public List<ExamSubjectScheduleViewModel> Schedule { get; set; } = new();
    }

    public class PortalExamResultViewModel
    {
        public Guid ExamId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public string ExamCode { get; set; } = string.Empty;
        public string? ExamTypeName { get; set; }
        public DateTime? PublishedAt { get; set; }
        public decimal TotalMarks { get; set; }
        public decimal MarksObtained { get; set; }
        public decimal Percentage { get; set; }
        public string? Grade { get; set; }
        public string ResultStatus { get; set; } = string.Empty;
    }

    public class PortalMarksheetViewModel
    {
        public string? RollNumber { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public string? CourseName { get; set; }
        public string? BatchName { get; set; }
        public string? AcademicYear { get; set; }
        public List<SubjectMarksheetRowViewModel> Subjects { get; set; } = new();
        public decimal TotalMaxMarks => Subjects?.Sum(s => s.MaxMarks) ?? 0;
        public decimal TotalObtained => Subjects?.Sum(s => s.MarksObtained ?? 0) ?? 0;
        public decimal Percentage => TotalMaxMarks > 0 ? Math.Round(TotalObtained / TotalMaxMarks * 100, 2) : 0;
        public string? OverallGrade { get; set; }
        public string ResultStatus { get; set; } = "Pass";
    }

    // ─── Student Promotion ────────────────────────────────────────────────────────────
    public class PromotionProcessViewModel
    {
        public Guid ExamId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public Guid CurrentBatchId { get; set; }
        public Guid TargetBatchId { get; set; }
        public List<StudentPromotionRowViewModel> Students { get; set; } = new();
        public List<SelectListItem> TargetBatchOptions { get; set; } = new();
    }

    public class StudentPromotionRowViewModel
    {
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public decimal Percentage { get; set; }
        public string ResultStatus { get; set; } = string.Empty;
        public string PromotionDecision { get; set; } = "Promoted"; // Promoted, Detained, Compartment, Conditional
        public string? Remarks { get; set; }
    }

    // ─── Admin Subjects & Teacher Assignment ─────────────────────────────────────────
    public class ExamSubjectConfigPageViewModel
    {
        public Guid ExamId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public string ExamCode { get; set; } = string.Empty;
        public string? CourseName { get; set; }
        public string? BatchName { get; set; }
        public List<ExamSubjectConfigRowViewModel> ConfiguredSubjects { get; set; } = new();
        public List<AvailableCourseSubjectViewModel> AvailableSubjects { get; set; } = new();
        public List<SelectListItem> StaffOptions { get; set; } = new();
    }

    public class ExamSubjectConfigRowViewModel
    {
        public Guid ExamSubjectId { get; set; }
        public Guid SubjectId { get; set; }
        public string SubjectName { get; set; } = string.Empty;
        public string? SubjectCode { get; set; }
        public string SubjectType { get; set; } = "Compulsory";
        public int? SequenceNo { get; set; }
        public string? GroupCode { get; set; }
        public bool IsMandatory { get; set; } = true;
        public decimal MaxMarks { get; set; }
        public decimal PassMarks { get; set; }
        public decimal? Weightage { get; set; }
        public decimal? TheoryMax { get; set; }
        public decimal? PracticalMax { get; set; }
        public decimal? InternalMax { get; set; }
        public decimal? ProjectMax { get; set; }
        public List<Guid> AssignedTeacherIds { get; set; } = new();
        public string? AssignedTeacherNames { get; set; }
    }

    public class AvailableCourseSubjectViewModel
    {
        public Guid SubjectId { get; set; }
        public string SubjectName { get; set; } = string.Empty;
        public string? SubjectCode { get; set; }
        public bool IsMandatory { get; set; } = true;
        public decimal DefaultMaxMarks { get; set; }
        public decimal DefaultPassMarks { get; set; }
    }

    // ─── Admin Grade Scale Settings ──────────────────────────────────────────────────
    public class GradeScaleViewModel
    {
        public Guid GradeScaleId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string? Description { get; set; }
        public decimal? MinPercent { get; set; }
        public decimal? MaxPercent { get; set; }
        public bool IsDefault { get; set; }
        public bool IsActive { get; set; } = true;
        public List<GradeScaleItemViewModel> Items { get; set; } = new();
    }

    public class GradeScaleItemViewModel
    {
        public Guid GradeScaleItemId { get; set; }
        public Guid GradeScaleId { get; set; }
        public string Grade { get; set; } = string.Empty;
        public decimal MinPercent { get; set; }
        public decimal MaxPercent { get; set; }
        public decimal GradePoint { get; set; }
        public bool IsPass { get; set; } = true;
        public string? Remarks { get; set; }
        public int SequenceNo { get; set; }
    }

    // ─── Teacher Examination Workspace ───────────────────────────────────────────────
    public class TeacherAssignedPaperViewModel
    {
        public Guid ExamId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public string ExamCode { get; set; } = string.Empty;
        public string ExamStatus { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string? CourseName { get; set; }
        public string? BatchName { get; set; }
        public Guid ExamSubjectId { get; set; }
        public Guid SubjectId { get; set; }
        public string SubjectName { get; set; } = string.Empty;
        public string? SubjectCode { get; set; }
        public decimal MaxMarks { get; set; }
        public decimal PassMarks { get; set; }
        public DateTime? ExamDate { get; set; }
        public TimeSpan? StartTime { get; set; }
        public TimeSpan? EndTime { get; set; }
        public string? ClassroomName { get; set; }
        public string SubmissionStatus { get; set; } = "Draft";
        public int MarksEntered { get; set; }
        public int EligibleStudents { get; set; }
    }

    public class TeacherInvigilationDutyViewModel
    {
        public Guid ExamId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public string ExamCode { get; set; } = string.Empty;
        public string ExamStatus { get; set; } = string.Empty;
        public string? CourseName { get; set; }
        public string? BatchName { get; set; }
        public Guid ExamSubjectId { get; set; }
        public string SubjectName { get; set; } = string.Empty;
        public string? SubjectCode { get; set; }
        public DateTime? ExamDate { get; set; }
        public TimeSpan? StartTime { get; set; }
        public TimeSpan? EndTime { get; set; }
        public int? DurationMins { get; set; }
        public string? ClassroomName { get; set; }
        public string? RoomLocation { get; set; }
        public bool IsHeadInvigilator { get; set; }
    }

    public class SubjectResultSummaryViewModel
    {
        public Guid ExamId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public string ExamCode { get; set; } = string.Empty;
        public string? CourseName { get; set; }
        public string? BatchName { get; set; }
        public Guid ExamSubjectId { get; set; }
        public string SubjectName { get; set; } = string.Empty;
        public string? SubjectCode { get; set; }
        public decimal MaxMarks { get; set; }
        public decimal PassMarks { get; set; }
        public string SubmissionStatus { get; set; } = "Draft";
        public int TotalEvaluated { get; set; }
        public int AbsentCount { get; set; }
        public int PassCount { get; set; }
        public int FailCount { get; set; }
        public decimal AvgMarks { get; set; }
        public decimal HighestMarks { get; set; }
        public decimal LowestMarks { get; set; }
        public decimal PassPercentage => TotalEvaluated > 0 ? Math.Round((decimal)PassCount / TotalEvaluated * 100, 2) : 0;
        public List<StudentBulkMarkEntryViewModel> StudentMarks { get; set; } = new();
    }

    // ─── Dashboard Examination Summary ───────────────────────────────────────────────
    public class ExamDashboardSummaryViewModel
    {
        public int TotalExams { get; set; }
        public int UpcomingExamsCount { get; set; }
        public int PendingMarkEntriesCount { get; set; }
        public decimal OverallPassPercentage { get; set; }
        public List<UpcomingExamWidgetRowViewModel> UpcomingExams { get; set; } = new();
    }

    public class UpcomingExamWidgetRowViewModel
    {
        public Guid ExamId { get; set; }
        public string ExamName { get; set; } = string.Empty;
        public string ExamCode { get; set; } = string.Empty;
        public string ExamStatus { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string? CourseName { get; set; }
        public string? BatchName { get; set; }
        public int SubjectCount { get; set; }
    }
}
