using System;

namespace IMS.Models.Entities
{
    public class Exam
    {
        public Guid EX_Id { get; set; }
        public Guid EX_TenantId { get; set; }
        public Guid EX_AcademicYearId { get; set; }
        public Guid EX_CourseId { get; set; }
        public Guid EX_BatchId { get; set; }
        public Guid EX_ExamTypeId { get; set; }
        public string EX_Name { get; set; }
        public string EX_Code { get; set; }
        public DateTime EX_StartDate { get; set; }
        public DateTime EX_EndDate { get; set; }
        public string EX_Status { get; set; }
        public DateTime EX_CreatedAt { get; set; }
        public DateTime EX_UpdatedAt { get; set; }

        public string AcademicYearName { get; set; }
        public string CourseName { get; set; }
        public string BatchName { get; set; }
        public string ExamTypeName { get; set; }
    }

    public class ExamSubject
    {
        public Guid ES_Id { get; set; }
        public Guid ES_ExamId { get; set; }
        public Guid ES_SubjectId { get; set; }
        public decimal ES_MaxMarks { get; set; }
        public decimal ES_PassMarks { get; set; }
        public decimal? ES_Weightage { get; set; }
        public int? ES_SequenceNo { get; set; }
        public string? ES_GroupCode { get; set; }
        public bool ES_IsMandatory { get; set; } = true;

        public string SubjectName { get; set; }
        public string? SubjectCode { get; set; }
        public string SubjectType { get; set; } = "Compulsory";
        public decimal? TheoryMax { get; set; }
        public decimal? PracticalMax { get; set; }
        public decimal? InternalMax { get; set; }
        public decimal? ProjectMax { get; set; }
        public string? AssignedTeachers { get; set; }
    }

    public class ExamSchedule
    {
        public Guid ESC_Id { get; set; }
        public Guid ESC_ExamSubjectId { get; set; }
        public DateTime ESC_ExamDate { get; set; }
        public TimeSpan ESC_StartTime { get; set; }
        public TimeSpan ESC_EndTime { get; set; }
        public Guid? ESC_ClassroomId { get; set; }

        public string ClassroomName { get; set; }
    }

    public class Mark
    {
        public Guid M_Id { get; set; }
        public Guid M_ExamSubjectId { get; set; }
        public Guid M_StudentId { get; set; }
        public decimal M_MarksObtained { get; set; }
        public decimal? M_Percentage { get; set; }
        public Guid? M_GradeScaleItemId { get; set; }
        public string M_Remarks { get; set; }
        public DateTime M_CreatedAt { get; set; }
        public DateTime M_UpdatedAt { get; set; }

        public string StudentName { get; set; }
        public string StudentCode { get; set; }
        public string Grade { get; set; }
        public decimal? TheoryMarks { get; set; }
        public decimal? PracticalMarks { get; set; }
        public decimal? InternalMarks { get; set; }
        public decimal? ProjectMarks { get; set; }
        public bool IsAbsent { get; set; }
        public bool IsExempt { get; set; }
        public string SubmissionStatus { get; set; } = "Draft";
        public string? UpdatedByName { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }

    public class Result
    {
        public Guid R_Id { get; set; }
        public Guid R_ExamId { get; set; }
        public Guid R_StudentId { get; set; }
        public decimal R_TotalMarks { get; set; }
        public decimal R_MarksObtained { get; set; }
        public decimal R_Percentage { get; set; }
        public string R_Grade { get; set; }
        public decimal? R_GradePoint { get; set; }
        public string? R_Division { get; set; }
        public int? R_Rank { get; set; }
        public bool R_IsPass { get; set; }
        public string R_ResultStatus { get; set; }
        public string R_Remarks { get; set; }
        public DateTime? R_PublishedAt { get; set; }
        public DateTime R_CreatedAt { get; set; }
        public DateTime R_UpdatedAt { get; set; }

        public string StudentName { get; set; }
        public string StudentCode { get; set; }
        public string? RollNumber { get; set; }
        public string? ExamName { get; set; }
        public string? CourseName { get; set; }
        public string? BatchName { get; set; }
    }

    public class ExamType
    {
        public Guid ET_Id { get; set; }
        public Guid ET_TenantId { get; set; }
        public string ET_Name { get; set; }
        public string ET_Code { get; set; }
        public string ET_Description { get; set; }
        public decimal? ET_WeightagePercentage { get; set; }
        public bool ET_IsActive { get; set; } = true;
    }

    public class ExamRollNumber
    {
        public Guid ERN_Id { get; set; }
        public Guid ERN_TenantId { get; set; }
        public Guid ERN_ExamId { get; set; }
        public Guid ERN_StudentId { get; set; }
        public string ERN_RollNumber { get; set; } = string.Empty;
        public bool ERN_IsEligible { get; set; } = true;
        public string? ERN_EligibilityRemarks { get; set; }
        public DateTime ERN_CreatedAt { get; set; }
        public DateTime ERN_UpdatedAt { get; set; }

        public string? StudentName { get; set; }
        public string? StudentCode { get; set; }
        public string? ExamName { get; set; }
        public string? ExamCode { get; set; }
        public DateTime? ExamStartDate { get; set; }
        public DateTime? ExamEndDate { get; set; }
    }

    public class ExamAttendanceRecord
    {
        public Guid EA_Id { get; set; }
        public Guid EA_TenantId { get; set; }
        public Guid EA_ExamId { get; set; }
        public Guid EA_ExamSubjectId { get; set; }
        public Guid EA_StudentId { get; set; }
        public string EA_AttendanceStatus { get; set; } = "Present";
        public string? EA_Remarks { get; set; }
        public Guid? EA_MarkedById { get; set; }
        public DateTime EA_CreatedAt { get; set; }
        public DateTime EA_UpdatedAt { get; set; }

        public string? StudentName { get; set; }
        public string? StudentCode { get; set; }
        public string? SubjectName { get; set; }
        public DateTime? ExamDate { get; set; }
    }

    public class ExamMarksExtension
    {
        public Guid EMX_Id { get; set; }
        public Guid EMX_MarkId { get; set; }
        public decimal? EMX_TheoryMarks { get; set; }
        public decimal? EMX_PracticalMarks { get; set; }
        public decimal? EMX_InternalMarks { get; set; }
        public decimal? EMX_ProjectMarks { get; set; }
        public string EMX_SubmissionStatus { get; set; } = "Draft";
        public DateTime EMX_CreatedAt { get; set; }
        public DateTime EMX_UpdatedAt { get; set; }
    }

    public class MarksVerificationLogEntry
    {
        public Guid MVL_Id { get; set; }
        public Guid MVL_TenantId { get; set; }
        public Guid MVL_ExamSubjectId { get; set; }
        public string? MVL_FromStatus { get; set; }
        public string MVL_ToStatus { get; set; } = string.Empty;
        public string MVL_ActionBy { get; set; } = string.Empty;
        public Guid? MVL_ActionById { get; set; }
        public DateTime MVL_ActionAt { get; set; }
        public string? MVL_Remarks { get; set; }
    }

    public class ExamSubjectSubmission
    {
        public Guid ESS_Id { get; set; }
        public Guid ESS_TenantId { get; set; }
        public Guid ESS_ExamSubjectId { get; set; }
        public Guid? ESS_TeacherId { get; set; }
        public string ESS_CurrentStatus { get; set; } = "Draft";
        public DateTime? ESS_SubmittedAt { get; set; }
        public DateTime? ESS_VerifiedAt { get; set; }
        public DateTime? ESS_ApprovedAt { get; set; }
        public DateTime? ESS_LockedAt { get; set; }
        public DateTime ESS_UpdatedAt { get; set; }
    }

    public class ResultPublicationHistory
    {
        public Guid RPH_Id { get; set; }
        public Guid RPH_TenantId { get; set; }
        public Guid RPH_ExamId { get; set; }
        public Guid RPH_StudentId { get; set; }
        public int RPH_Version { get; set; } = 1;
        public decimal RPH_TotalMarks { get; set; }
        public decimal RPH_MarksObtained { get; set; }
        public decimal RPH_Percentage { get; set; }
        public string? RPH_Grade { get; set; }
        public decimal? RPH_GradePoint { get; set; }
        public string? RPH_Division { get; set; }
        public string RPH_ResultStatus { get; set; } = string.Empty;
        public bool RPH_IsPass { get; set; }
        public DateTime RPH_PublishedAt { get; set; }
        public string? RPH_PublishedBy { get; set; }
        public string? RPH_Remarks { get; set; }

        public string? StudentName { get; set; }
        public string? ExamName { get; set; }
    }

    public class ExamSubjectScheduleExtended
    {
        public Guid ESSE_Id { get; set; }
        public Guid ESSE_TenantId { get; set; }
        public Guid ESSE_ExamSubjectId { get; set; }
        public string ESSE_SubjectType { get; set; } = "Compulsory";
        public decimal? ESSE_TheoryMaxMarks { get; set; }
        public decimal? ESSE_PracticalMaxMarks { get; set; }
        public decimal? ESSE_InternalMaxMarks { get; set; }
        public decimal? ESSE_ProjectMaxMarks { get; set; }
        public Guid? ESSE_InvigilatorId { get; set; }
        public string? ESSE_InvigilatorName { get; set; }
        public int? ESSE_Duration { get; set; }
        public DateTime ESSE_CreatedAt { get; set; }
        public DateTime ESSE_UpdatedAt { get; set; }
    }
}
