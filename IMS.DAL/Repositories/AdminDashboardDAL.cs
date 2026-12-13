using System;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.DAL.Interfaces;
using IMS.Models.ViewModels;

namespace IMS.DAL.Repositories
{
    public class AdminDashboardDAL : IAdminDashboardDAL
    {
        private readonly DBHelper _dbHelper;

        public AdminDashboardDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<AdminDashboardViewModel> GetSummaryAsync(Guid tenantId, DateTime localNow)
        {
            var vm = new AdminDashboardViewModel();

            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdminDashboard_GetSummary", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Today", SqlDbType.Date).Value = localNow.Date;
            cmd.Parameters.Add("@NowTime", SqlDbType.Time).Value = localNow.TimeOfDay;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();

            // 1. KPI & Attention Summary
            if (await reader.ReadAsync())
            {
                vm.TotalStudents = GetInt(reader, "TotalStudents");
                vm.ActiveStudents = GetInt(reader, "ActiveStudents");
                vm.ActiveStudentBatches = GetInt(reader, "ActiveStudentBatches");

                vm.ActiveTeachers = GetInt(reader, "ActiveTeachers");
                vm.ActiveStaff = GetInt(reader, "ActiveStaff");

                vm.ActiveBatches = GetInt(reader, "ActiveBatches");
                vm.ActiveCourses = GetInt(reader, "ActiveCourses");
                vm.ActiveSubjects = GetInt(reader, "ActiveSubjects");

                vm.TodayAttendanceTotal = GetInt(reader, "TodayAttendanceTotal");
                vm.TodayPresentCount = GetInt(reader, "TodayPresentCount");
                vm.TodayAbsentCount = GetInt(reader, "TodayAbsentCount");

                vm.FeesTotalBilled = GetDecimal(reader, "FeesTotalBilled");
                vm.FeesCollected = GetDecimal(reader, "FeesCollected");
                vm.FeesPending = GetDecimal(reader, "FeesPending");

                vm.PendingAdmissionsCount = GetInt(reader, "PendingAdmissionsCount");
                vm.PendingTeacherLeavesCount = GetInt(reader, "PendingTeacherLeavesCount");
                vm.OverdueFeeStudentsCount = GetInt(reader, "OverdueFeeStudentsCount");
                vm.PendingStudentLeavesCount = GetInt(reader, "PendingStudentLeavesCount");
                vm.TodayHolidayName = GetStr(reader, "TodayHolidayName");
            }

            // 2. Monthly Trends (Months 1..12)
            if (await reader.NextResultAsync())
            {
                while (await reader.ReadAsync())
                {
                    vm.MonthlyTrends.Add(new MonthlyTrendPoint
                    {
                        MonthNum = GetInt(reader, "MonthNum"),
                        FeesCollected = GetDecimal(reader, "FeesCollected"),
                        NewAdmissions = GetInt(reader, "NewAdmissions"),
                        AttendancePercent = GetDecimal(reader, "AttendancePercent")
                    });
                }
            }

            // 3. Today's Classes
            if (await reader.NextResultAsync())
            {
                while (await reader.ReadAsync())
                {
                    vm.TodayClasses.Add(new TodayClassWidgetItem
                    {
                        StartTimeText = GetStr(reader, "StartTimeText") ?? string.Empty,
                        EndTimeText = GetStr(reader, "EndTimeText") ?? string.Empty,
                        SubjectName = GetStr(reader, "SubjectName") ?? string.Empty,
                        BatchName = GetStr(reader, "BatchName") ?? string.Empty,
                        TeacherName = GetStr(reader, "TeacherName") ?? string.Empty,
                        ClassroomName = GetStr(reader, "ClassroomName") ?? "-",
                        ClassStatus = GetStr(reader, "ClassStatus") ?? string.Empty
                    });
                }
            }

            // 4. Student Distribution (Stream or Course)
            if (await reader.NextResultAsync())
            {
                while (await reader.ReadAsync())
                {
                    var distType = GetStr(reader, "DistributionType");
                    if (!string.IsNullOrWhiteSpace(distType))
                        vm.DistributionType = distType;

                    vm.StudentDistribution.Add(new StudentDistributionItem
                    {
                        Label = GetStr(reader, "Label") ?? "General",
                        StudentCount = GetInt(reader, "StudentCount"),
                        Percentage = GetInt(reader, "Percentage")
                    });
                }
            }

            // 5. Notices
            if (await reader.NextResultAsync())
            {
                while (await reader.ReadAsync())
                {
                    vm.Notices.Add(new DashboardNoticeItem
                    {
                        NoticeId = reader["NoticeId"] != DBNull.Value ? (Guid)reader["NoticeId"] : Guid.Empty,
                        Title = GetStr(reader, "Title") ?? string.Empty,
                        Content = GetStr(reader, "Content") ?? string.Empty,
                        PublishedAt = reader["PublishedAt"] != DBNull.Value ? Convert.ToDateTime(reader["PublishedAt"]) : null,
                        TargetRole = GetStr(reader, "TargetRole")
                    });
                }
            }

            // 6. Recent Activity
            if (await reader.NextResultAsync())
            {
                while (await reader.ReadAsync())
                {
                    if (reader["EventAt"] == DBNull.Value) continue;
                    vm.RecentActivities.Add(new DashboardActivityItem
                    {
                        Title = GetStr(reader, "Title") ?? string.Empty,
                        Detail = GetStr(reader, "Detail") ?? string.Empty,
                        EventAt = Convert.ToDateTime(reader["EventAt"])
                    });
                }
            }

            return vm;
        }

        private static int GetInt(SqlDataReader r, string col) =>
            r[col] == DBNull.Value ? 0 : Convert.ToInt32(r[col]);

        private static decimal GetDecimal(SqlDataReader r, string col) =>
            r[col] == DBNull.Value ? 0m : Convert.ToDecimal(r[col]);

        private static string? GetStr(SqlDataReader r, string col) =>
            r[col] == DBNull.Value ? null : r[col]?.ToString();
    }
}
