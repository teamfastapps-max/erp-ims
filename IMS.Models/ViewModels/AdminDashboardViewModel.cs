using System;
using System.Collections.Generic;

namespace IMS.Models.ViewModels
{
    public class AdminDashboardViewModel
    {
        // KPI Cards
        public int TotalStudents { get; set; }
        public int ActiveStudents { get; set; }
        public int ActiveStudentBatches { get; set; }

        public int ActiveTeachers { get; set; }
        public int ActiveStaff { get; set; }
        public int TotalFacultyStaff => ActiveTeachers + ActiveStaff;

        public int ActiveBatches { get; set; }
        public int ActiveCourses { get; set; }
        public int ActiveSubjects { get; set; }

        public int TodayAttendanceTotal { get; set; }
        public int TodayPresentCount { get; set; }
        public int TodayAbsentCount { get; set; }
        public decimal TodayAttendancePercent =>
            TodayAttendanceTotal > 0
                ? Math.Round(100m * TodayPresentCount / TodayAttendanceTotal, 1)
                : 0m;

        public decimal FeesTotalBilled { get; set; }
        public decimal FeesCollected { get; set; }
        public decimal FeesPending { get; set; }

        // Needs Attention Counts
        public int PendingAdmissionsCount { get; set; }
        public int PendingTeacherLeavesCount { get; set; }
        public int OverdueFeeStudentsCount { get; set; }
        public int PendingStudentLeavesCount { get; set; }

        public int AttentionActiveItemsCount =>
            (PendingAdmissionsCount > 0 ? 1 : 0)
            + (PendingTeacherLeavesCount > 0 ? 1 : 0)
            + (OverdueFeeStudentsCount > 0 ? 1 : 0)
            + (PendingStudentLeavesCount > 0 ? 1 : 0);

        public string? TodayHolidayName { get; set; }

        public string DistributionType { get; set; } = "Stream";

        public List<MonthlyTrendPoint> MonthlyTrends { get; set; } = new();
        public List<TodayClassWidgetItem> TodayClasses { get; set; } = new();
        public List<StudentDistributionItem> StudentDistribution { get; set; } = new();
        public List<DashboardNoticeItem> Notices { get; set; } = new();
        public List<DashboardActivityItem> RecentActivities { get; set; } = new();
    }

    public class MonthlyTrendPoint
    {
        public int MonthNum { get; set; }
        public decimal FeesCollected { get; set; }
        public int NewAdmissions { get; set; }
        public decimal AttendancePercent { get; set; }
    }

    public class TodayClassWidgetItem
    {
        public string StartTimeText { get; set; } = string.Empty;
        public string EndTimeText { get; set; } = string.Empty;
        public string SubjectName { get; set; } = string.Empty;
        public string BatchName { get; set; } = string.Empty;
        public string TeacherName { get; set; } = string.Empty;
        public string ClassroomName { get; set; } = string.Empty;
        public string ClassStatus { get; set; } = string.Empty;
    }

    public class StudentDistributionItem
    {
        public string Label { get; set; } = string.Empty;
        public int StudentCount { get; set; }
        public int Percentage { get; set; }
    }

    public class DashboardNoticeItem
    {
        public Guid NoticeId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public DateTime? PublishedAt { get; set; }
        public string? TargetRole { get; set; }
    }

    public class DashboardActivityItem
    {
        public string Title { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
        public DateTime EventAt { get; set; }
    }
}
