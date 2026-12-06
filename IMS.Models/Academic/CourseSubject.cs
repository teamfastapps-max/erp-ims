using System;

namespace IMS.Models.Entities
{
    public class CourseSubject
    {
        public Guid CS_Id { get; set; }
        public Guid CS_CourseId { get; set; }
        public Guid CS_SubjectId { get; set; }
        public Guid? CS_AcademicYearId { get; set; }
        public int CS_SequenceNo { get; set; }
        public bool CS_IsMandatory { get; set; } = true;
        public string CS_SubjectType { get; set; } = "Core";
        public string? CS_Stream { get; set; }
        public int? CS_WeeklyPeriods { get; set; }
        public decimal? CS_MaxMarks { get; set; }
        public decimal? CS_PassMarks { get; set; }
        public bool CS_IsActive { get; set; } = true;

        public string CourseName { get; set; } = "-";
        public string SubjectName { get; set; } = "-";
        public string? SubjectCode { get; set; }
        public string AcademicYearName { get; set; } = "All Years";
    }
}
