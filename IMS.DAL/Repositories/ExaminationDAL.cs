using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.DAL.Interfaces;
using IMS.Models.Entities;
using IMS.Models.ViewModels;

namespace IMS.DAL.Repositories
{
    internal static class ReaderExtensions
    {
        public static bool HasColumn(this IDataRecord reader, string columnName)
        {
            for (int i = 0; i < reader.FieldCount; i++)
            {
                if (reader.GetName(i).Equals(columnName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static T? GetNullable<T>(this SqlDataReader reader, string columnName) where T : struct
        {
            if (!reader.HasColumn(columnName)) return null;
            var ord = reader.GetOrdinal(columnName);
            return reader.IsDBNull(ord) ? null : (T)Convert.ChangeType(reader.GetValue(ord), typeof(T));
        }

        public static string? GetStringOrNull(this SqlDataReader reader, string columnName)
        {
            if (!reader.HasColumn(columnName)) return null;
            var ord = reader.GetOrdinal(columnName);
            return reader.IsDBNull(ord) ? null : reader.GetValue(ord)?.ToString();
        }
    }

    public class ExamRollNumberDAL : IExamRollNumberDAL
    {
        private readonly DBHelper _dbHelper;

        public ExamRollNumberDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<List<ExamRollNumber>> GetByExamAsync(Guid examId, Guid tenantId)
        {
            var list = new List<ExamRollNumber>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Eligibility_Get", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var studentId = reader.GetGuid(reader.GetOrdinal("StudentId"));
                list.Add(new ExamRollNumber
                {
                    ERN_Id = studentId,
                    ERN_TenantId = tenantId,
                    ERN_ExamId = examId,
                    ERN_StudentId = studentId,
                    ERN_RollNumber = reader.GetStringOrNull("RollNumber") ?? reader.GetStringOrNull("EnrollmentRollNumber") ?? string.Empty,
                    ERN_IsEligible = reader["IsEligible"] is bool b ? b : true,
                    ERN_EligibilityRemarks = reader.GetStringOrNull("Remarks"),
                    ERN_UpdatedAt = reader["EvaluatedAt"] as DateTime? ?? DateTime.UtcNow,
                    StudentName = reader.GetStringOrNull("StudentName"),
                    StudentCode = reader.GetStringOrNull("StudentCode")
                });
            }
            return list;
        }

        public async Task<AdmitCardViewModel?> GetAdmitCardAsync(Guid studentId, Guid tenantId, Guid? examId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Portal_Examination", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetAdmitCard";
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = (object?)examId ?? DBNull.Value;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return new AdmitCardViewModel
                {
                    RollNumber = reader.GetStringOrNull("RollNumber"),
                    IsEligible = !reader.HasColumn("IsEligible") || (reader["IsEligible"] is bool b ? b : true),
                    StudentId = reader.GetGuid(reader.GetOrdinal("StudentId")),
                    StudentCode = reader.GetStringOrNull("StudentCode") ?? string.Empty,
                    StudentName = reader.GetStringOrNull("StudentName") ?? string.Empty,
                    AdmissionNumber = reader.GetStringOrNull("AdmissionNumber"),
                    DateOfBirth = reader.HasColumn("DateOfBirth") ? reader["DateOfBirth"] as DateTime? : null,
                    Gender = reader.GetStringOrNull("Gender"),
                    ExamId = reader.GetGuid(reader.GetOrdinal("ExamId")),
                    ExamName = reader.GetStringOrNull("ExamName") ?? string.Empty,
                    ExamCode = reader.GetStringOrNull("ExamCode") ?? string.Empty,
                    ExamStartDate = reader.GetDateTime(reader.GetOrdinal("ExamStartDate")),
                    ExamEndDate = reader.GetDateTime(reader.GetOrdinal("ExamEndDate")),
                    CourseName = reader.GetStringOrNull("CourseName"),
                    BatchName = reader.GetStringOrNull("BatchName"),
                    AcademicYearName = reader.GetStringOrNull("AcademicYearName"),
                    PhotoUrl = reader.GetStringOrNull("PhotoUrl"),
                    EligibilityRemarks = reader.GetStringOrNull("EligibilityRemarks"),
                    OrganisationName = reader.GetStringOrNull("OrganisationName"),
                    OrganisationLogoUrl = reader.GetStringOrNull("OrganisationLogoUrl"),
                    BranchName = reader.GetStringOrNull("BranchName")
                };
            }
            return null;
        }

        public async Task<(bool Success, string Message)> EvaluateEligibilityAsync(Guid examId, Guid tenantId, string? actionBy = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Eligibility_Evaluate", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@ActionBy", SqlDbType.NVarChar, 200).Value = (object?)actionBy ?? DBNull.Value;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return (Convert.ToInt32(reader["Success"]) == 1, reader["Message"] as string ?? string.Empty);
            return (false, "Eligibility evaluation failed.");
        }

        public async Task<(bool Success, string Message)> GenerateBatchRollNumbersWithMessageAsync(Guid examId, Guid tenantId, string? prefix = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_RollNumbers_Generate", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@Prefix", SqlDbType.NVarChar, 20).Value = (object?)prefix ?? DBNull.Value;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return (Convert.ToInt32(reader["Success"]) == 1, reader["Message"] as string ?? string.Empty);
            return (false, "Roll number generation failed.");
        }

        public async Task<bool> GenerateBatchRollNumbersAsync(Guid examId, Guid tenantId)
        {
            var res = await GenerateBatchRollNumbersWithMessageAsync(examId, tenantId);
            return res.Success;
        }

        public async Task<bool> UpdateEligibilityAsync(Guid examId, Guid studentId, Guid tenantId, bool isEligible, string remarks)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Eligibility_Update", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@IsEligible", SqlDbType.Bit).Value = isEligible;
            cmd.Parameters.Add("@Remarks", SqlDbType.NVarChar, 500).Value = (object?)remarks ?? DBNull.Value;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return Convert.ToInt32(reader["Success"]) == 1;
            return false;
        }
    }

    public class ExamAttendanceDAL : IExamAttendanceDAL
    {
        private readonly DBHelper _dbHelper;

        public ExamAttendanceDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<List<ExamAttendanceRecord>> GetByExamSubjectAsync(Guid examSubjectId, Guid tenantId)
        {
            Guid examId = Guid.Empty;
            using (var connLookup = _dbHelper.GetConnection())
            using (var cmdLookup = new SqlCommand("SELECT TOP 1 ES_ExamId FROM dbo.ExamSubjects_ES WHERE ES_Id = @EsId", connLookup))
            {
                cmdLookup.Parameters.Add("@EsId", SqlDbType.UniqueIdentifier).Value = examSubjectId;
                await connLookup.OpenAsync();
                var obj = await cmdLookup.ExecuteScalarAsync();
                if (obj != null && Guid.TryParse(obj.ToString(), out var parsed))
                    examId = parsed;
            }
            return await GetByExamAndSubjectAsync(examId, examSubjectId, tenantId);
        }

        public async Task<List<ExamAttendanceRecord>> GetByExamAndSubjectAsync(Guid examId, Guid examSubjectId, Guid tenantId)
        {
            var list = new List<ExamAttendanceRecord>();
            if (examId == Guid.Empty) return list;

            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Attendance_GetByExamSubject", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@ExamSubjectId", SqlDbType.UniqueIdentifier).Value = examSubjectId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var studentId = reader.GetGuid(reader.GetOrdinal("StudentId"));
                list.Add(new ExamAttendanceRecord
                {
                    EA_Id = studentId,
                    EA_TenantId = tenantId,
                    EA_ExamId = examId,
                    EA_ExamSubjectId = examSubjectId,
                    EA_StudentId = studentId,
                    EA_AttendanceStatus = reader.GetStringOrNull("AttendanceStatus") ?? "Present",
                    EA_Remarks = reader.GetStringOrNull("Remarks"),
                    StudentName = reader.GetStringOrNull("StudentName"),
                    StudentCode = reader.GetStringOrNull("StudentCode")
                });
            }
            return list;
        }

        public async Task<(bool Success, string Message)> SaveBulkAttendanceWithMessageAsync(Guid examId, Guid examSubjectId, Guid tenantId, Guid markedById, string? markedByName, List<(Guid StudentId, string Status, string Remarks)> entries)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Attendance_Save", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@ExamSubjectId", SqlDbType.UniqueIdentifier).Value = examSubjectId;
            cmd.Parameters.Add("@MarkedById", SqlDbType.UniqueIdentifier).Value = markedById == Guid.Empty ? DBNull.Value : markedById;
            cmd.Parameters.Add("@MarkedByName", SqlDbType.NVarChar, 200).Value = (object?)markedByName ?? DBNull.Value;

            var table = new DataTable();
            table.Columns.Add("StudentId", typeof(Guid));
            table.Columns.Add("AttendanceStatus", typeof(string));
            table.Columns.Add("Remarks", typeof(string));

            foreach (var item in entries)
                table.Rows.Add(item.StudentId, string.IsNullOrWhiteSpace(item.Status) ? "Present" : item.Status, item.Remarks ?? string.Empty);

            var tvp = cmd.Parameters.AddWithValue("@Entries", table);
            tvp.SqlDbType = SqlDbType.Structured;
            tvp.TypeName = "dbo.TVP_AttendanceEntry";

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return (Convert.ToInt32(reader["Success"]) == 1, reader["Message"] as string ?? string.Empty);
            return (false, "Failed to save attendance.");
        }

        public async Task<bool> SaveBulkAttendanceAsync(Guid examId, Guid examSubjectId, Guid tenantId, Guid markedById, List<(Guid StudentId, string Status, string Remarks)> entries)
        {
            var res = await SaveBulkAttendanceWithMessageAsync(examId, examSubjectId, tenantId, markedById, null, entries);
            return res.Success;
        }
    }

    public class ExamMarksDAL : IExamMarksDAL
    {
        private readonly DBHelper _dbHelper;

        public ExamMarksDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<List<Mark>> GetByExamAsync(Guid examId, Guid tenantId)
        {
            var list = new List<Mark>();
            using var conn = _dbHelper.GetConnection();
            const string sql = @"
                SELECT m.M_Id, m.M_ExamSubjectId, m.M_StudentId, m.M_MarksObtained, m.M_Percentage, m.M_Remarks,
                       m.M_CreatedAt, m.M_UpdatedAt,
                       LTRIM(RTRIM(CONCAT(s.S_FirstName, ' ', s.S_LastName))) AS StudentName,
                       s.S_StudentCode AS StudentCode,
                       emx.EMX_TheoryMarks, emx.EMX_PracticalMarks, emx.EMX_InternalMarks, emx.EMX_ProjectMarks,
                       ISNULL(emx.EMX_IsAbsent, 0) AS IsAbsent,
                       ISNULL(emx.EMX_IsExempt, 0) AS IsExempt,
                       ISNULL(emx.EMX_SubmissionStatus, 'Draft') AS SubmissionStatus,
                       emx.EMX_UpdatedByName AS UpdatedByName,
                       emx.EMX_UpdatedAt AS UpdatedAt
                FROM dbo.Marks_M m
                INNER JOIN dbo.ExamSubjects_ES es ON es.ES_Id = m.M_ExamSubjectId
                INNER JOIN dbo.Exams_EX e ON e.EX_Id = es.ES_ExamId AND e.EX_TenantId = @TenantId
                INNER JOIN dbo.Students_S s ON s.S_Id = m.M_StudentId
                LEFT JOIN dbo.ExamMarksExtension_EMX emx ON emx.EMX_MarkId = m.M_Id
                WHERE es.ES_ExamId = @ExamId
                ORDER BY es.ES_SequenceNo, s.S_FirstName, s.S_LastName";

            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                list.Add(MapMark(reader));
            return list;
        }

        public async Task<List<Mark>> GetByExamSubjectAsync(Guid examSubjectId, Guid tenantId)
        {
            var list = new List<Mark>();
            using var conn = _dbHelper.GetConnection();
            const string sql = @"
                SELECT m.M_Id, m.M_ExamSubjectId, m.M_StudentId, m.M_MarksObtained, m.M_Percentage, m.M_Remarks,
                       m.M_CreatedAt, m.M_UpdatedAt,
                       LTRIM(RTRIM(CONCAT(s.S_FirstName, ' ', s.S_LastName))) AS StudentName,
                       s.S_StudentCode AS StudentCode,
                       emx.EMX_TheoryMarks, emx.EMX_PracticalMarks, emx.EMX_InternalMarks, emx.EMX_ProjectMarks,
                       ISNULL(emx.EMX_IsAbsent, 0) AS IsAbsent,
                       ISNULL(emx.EMX_IsExempt, 0) AS IsExempt,
                       ISNULL(emx.EMX_SubmissionStatus, 'Draft') AS SubmissionStatus,
                       emx.EMX_UpdatedByName AS UpdatedByName,
                       emx.EMX_UpdatedAt AS UpdatedAt
                FROM dbo.Marks_M m
                INNER JOIN dbo.ExamSubjects_ES es ON es.ES_Id = m.M_ExamSubjectId
                INNER JOIN dbo.Exams_EX e ON e.EX_Id = es.ES_ExamId AND e.EX_TenantId = @TenantId
                INNER JOIN dbo.Students_S s ON s.S_Id = m.M_StudentId
                LEFT JOIN dbo.ExamMarksExtension_EMX emx ON emx.EMX_MarkId = m.M_Id
                WHERE m.M_ExamSubjectId = @ExamSubjectId
                ORDER BY s.S_FirstName, s.S_LastName";

            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@ExamSubjectId", SqlDbType.UniqueIdentifier).Value = examSubjectId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                list.Add(MapMark(reader));
            return list;
        }

        public async Task<BulkMarksEntryViewModel?> GetBulkMarksEntryAsync(Guid examId, Guid examSubjectId, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Marks_GetForEntry", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@ExamSubjectId", SqlDbType.UniqueIdentifier).Value = examSubjectId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
                return null;

            var thMax = reader.GetNullable<decimal>("TheoryMax");
            var prMax = reader.GetNullable<decimal>("PracticalMax");
            var inMax = reader.GetNullable<decimal>("InternalMax");
            var poMax = reader.GetNullable<decimal>("ProjectMax");

            var vm = new BulkMarksEntryViewModel
            {
                ExamId = examId,
                ExamSubjectId = examSubjectId,
                SubjectName = reader.GetStringOrNull("SubjectName") ?? string.Empty,
                MaxMarks = reader.GetDecimal(reader.GetOrdinal("MaxMarks")),
                PassMarks = reader.GetDecimal(reader.GetOrdinal("PassMarks")),
                TheoryMaxMarks = thMax,
                PracticalMaxMarks = prMax,
                InternalMaxMarks = inMax,
                ProjectMaxMarks = poMax,
                HasTheory = !thMax.HasValue || thMax.Value > 0,
                HasPractical = prMax.HasValue && prMax.Value > 0,
                HasInternal = inMax.HasValue && inMax.Value > 0,
                HasProject = poMax.HasValue && poMax.Value > 0,
                CurrentStatus = reader.GetStringOrNull("SubmissionStatus") ?? "Draft"
            };

            if (await reader.NextResultAsync())
            {
                while (await reader.ReadAsync())
                {
                    vm.Students.Add(new StudentBulkMarkEntryViewModel
                    {
                        StudentId = reader.GetGuid(reader.GetOrdinal("StudentId")),
                        RollNumber = reader.GetStringOrNull("RollNumber"),
                        StudentCode = reader.GetStringOrNull("StudentCode") ?? string.Empty,
                        StudentName = reader.GetStringOrNull("StudentName") ?? string.Empty,
                        MarksObtained = reader.GetNullable<decimal>("MarksObtained"),
                        TheoryMarks = reader.GetNullable<decimal>("TheoryMarks"),
                        PracticalMarks = reader.GetNullable<decimal>("PracticalMarks"),
                        InternalMarks = reader.GetNullable<decimal>("InternalMarks"),
                        ProjectMarks = reader.GetNullable<decimal>("ProjectMarks"),
                        IsAbsent = reader.HasColumn("IsAbsent") && reader["IsAbsent"] != DBNull.Value && Convert.ToBoolean(reader["IsAbsent"]),
                        IsExempt = reader.HasColumn("IsExempt") && reader["IsExempt"] != DBNull.Value && Convert.ToBoolean(reader["IsExempt"]),
                        Remarks = reader.GetStringOrNull("Remarks"),
                        SubmissionStatus = reader.GetStringOrNull("SubmissionStatus") ?? vm.CurrentStatus,
                        UpdatedByName = reader.GetStringOrNull("UpdatedByName"),
                        UpdatedAt = reader.HasColumn("UpdatedAt") ? reader["UpdatedAt"] as DateTime? : null
                    });
                }
            }

            return vm;
        }

        public async Task<(bool Success, string Message)> SaveBulkMarksWithMessageAsync(Guid examId, Guid examSubjectId, Guid tenantId, Guid? updatedById, string? updatedByName, List<StudentBulkMarkEntryViewModel> entries)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Marks_BulkSave", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@UpdatedById", SqlDbType.UniqueIdentifier).Value = (object?)updatedById ?? DBNull.Value;
            cmd.Parameters.Add("@UpdatedByName", SqlDbType.NVarChar, 200).Value = (object?)updatedByName ?? DBNull.Value;

            var table = new DataTable();
            table.Columns.Add("StudentId", typeof(Guid));
            table.Columns.Add("ExamSubjectId", typeof(Guid));
            table.Columns.Add("MarksObtained", typeof(decimal));
            table.Columns.Add("TheoryMarks", typeof(decimal));
            table.Columns.Add("PracticalMarks", typeof(decimal));
            table.Columns.Add("InternalMarks", typeof(decimal));
            table.Columns.Add("ProjectMarks", typeof(decimal));
            table.Columns.Add("IsAbsent", typeof(bool));
            table.Columns.Add("IsExempt", typeof(bool));
            table.Columns.Add("Remarks", typeof(string));

            foreach (var item in entries)
            {
                bool hasComponents = item.TheoryMarks.HasValue || item.PracticalMarks.HasValue || item.InternalMarks.HasValue || item.ProjectMarks.HasValue;
                decimal total = (item.IsAbsent || item.IsExempt)
                    ? 0m
                    : (item.MarksObtained ?? (hasComponents
                        ? (item.TheoryMarks ?? 0m) + (item.PracticalMarks ?? 0m) + (item.InternalMarks ?? 0m) + (item.ProjectMarks ?? 0m)
                        : 0m));

                table.Rows.Add(
                    item.StudentId,
                    examSubjectId,
                    total,
                    (object?)item.TheoryMarks ?? DBNull.Value,
                    (object?)item.PracticalMarks ?? DBNull.Value,
                    (object?)item.InternalMarks ?? DBNull.Value,
                    (object?)item.ProjectMarks ?? DBNull.Value,
                    item.IsAbsent,
                    item.IsExempt,
                    (object?)item.Remarks ?? DBNull.Value
                );
            }

            var tvp = cmd.Parameters.AddWithValue("@Marks", table);
            tvp.SqlDbType = SqlDbType.Structured;
            tvp.TypeName = "dbo.TVP_MarksEntry";

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return (Convert.ToInt32(reader["Success"]) == 1, reader["Message"] as string ?? string.Empty);

            return (false, "No response returned from marks save procedure.");
        }

        public async Task<bool> SaveBulkMarksAsync(Guid examId, Guid examSubjectId, Guid tenantId, List<StudentBulkMarkEntryViewModel> entries)
        {
            var res = await SaveBulkMarksWithMessageAsync(examId, examSubjectId, tenantId, null, null, entries);
            return res.Success;
        }

        public async Task<(bool Success, string Message)> UpdateVerificationStatusAsync(Guid examId, Guid examSubjectId, Guid tenantId, string action, string? remarks, Guid actionById, string actionBy)
        {
            Guid resolvedExamId = examId;
            if (resolvedExamId == Guid.Empty)
            {
                using var connLookup = _dbHelper.GetConnection();
                using var cmdLookup = new SqlCommand("SELECT TOP 1 ES_ExamId FROM dbo.ExamSubjects_ES WHERE ES_Id = @EsId", connLookup);
                cmdLookup.Parameters.Add("@EsId", SqlDbType.UniqueIdentifier).Value = examSubjectId;
                await connLookup.OpenAsync();
                var obj = await cmdLookup.ExecuteScalarAsync();
                if (obj != null && Guid.TryParse(obj.ToString(), out var parsed))
                    resolvedExamId = parsed;
            }

            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Verification_UpdateStatus", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = resolvedExamId;
            cmd.Parameters.Add("@ExamSubjectId", SqlDbType.UniqueIdentifier).Value = examSubjectId;
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = action;
            cmd.Parameters.Add("@Remarks", SqlDbType.NVarChar, 1000).Value = (object?)remarks ?? DBNull.Value;
            cmd.Parameters.Add("@PerformedById", SqlDbType.UniqueIdentifier).Value = actionById == Guid.Empty ? DBNull.Value : actionById;
            cmd.Parameters.Add("@PerformedByName", SqlDbType.NVarChar, 200).Value = (object?)actionBy ?? DBNull.Value;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return (Convert.ToInt32(reader["Success"]) == 1, reader["Message"] as string ?? string.Empty);

            return (false, "Verification status update failed.");
        }

        public async Task<bool> SubmitMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById)
            => (await UpdateVerificationStatusAsync(Guid.Empty, examSubjectId, tenantId, "Submit", null, actionById, actionBy)).Success;

        public async Task<bool> VerifyMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById)
            => (await UpdateVerificationStatusAsync(Guid.Empty, examSubjectId, tenantId, "Verify", null, actionById, actionBy)).Success;

        public async Task<bool> ApproveMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById)
            => (await UpdateVerificationStatusAsync(Guid.Empty, examSubjectId, tenantId, "Approve", null, actionById, actionBy)).Success;

        public async Task<bool> LockMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById)
            => (await UpdateVerificationStatusAsync(Guid.Empty, examSubjectId, tenantId, "Lock", null, actionById, actionBy)).Success;

        public async Task<ExamSubjectSubmission?> GetSubmissionStatusAsync(Guid examSubjectId)
        {
            using var conn = _dbHelper.GetConnection();
            const string sql = @"
                SELECT TOP 1 ESS_Id, ESS_TenantId, ESS_ExamSubjectId, ESS_CurrentStatus,
                             ESS_SubmittedAt, ESS_VerifiedAt, ESS_ApprovedAt, ESS_LockedAt, ESS_UpdatedAt
                FROM dbo.ExamSubjectSubmission_ESS
                WHERE ESS_ExamSubjectId = @EsId";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@EsId", SqlDbType.UniqueIdentifier).Value = examSubjectId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return new ExamSubjectSubmission
                {
                    ESS_Id = reader.GetGuid(reader.GetOrdinal("ESS_Id")),
                    ESS_TenantId = reader.GetGuid(reader.GetOrdinal("ESS_TenantId")),
                    ESS_ExamSubjectId = examSubjectId,
                    ESS_CurrentStatus = reader["ESS_CurrentStatus"] as string ?? "Draft",
                    ESS_SubmittedAt = reader["ESS_SubmittedAt"] as DateTime?,
                    ESS_VerifiedAt = reader["ESS_VerifiedAt"] as DateTime?,
                    ESS_ApprovedAt = reader["ESS_ApprovedAt"] as DateTime?,
                    ESS_LockedAt = reader["ESS_LockedAt"] as DateTime?,
                    ESS_UpdatedAt = reader.GetDateTime(reader.GetOrdinal("ESS_UpdatedAt"))
                };
            }
            return null;
        }

        public async Task<(List<SubjectVerificationStatusViewModel> Subjects, List<MarksAuditLogRowViewModel> AuditLog)> GetVerificationStatusAndLogAsync(Guid examId, Guid tenantId)
        {
            var subjects = new List<SubjectVerificationStatusViewModel>();
            var logs = new List<MarksAuditLogRowViewModel>();

            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Verification_GetStatus", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                subjects.Add(new SubjectVerificationStatusViewModel
                {
                    ExamSubjectId = reader.GetGuid(reader.GetOrdinal("ExamSubjectId")),
                    SubjectName = reader.GetStringOrNull("SubjectName") ?? string.Empty,
                    CurrentStatus = reader.GetStringOrNull("CurrentStatus") ?? "Draft",
                    SubmittedAt = reader["ESS_SubmittedAt"] as DateTime?,
                    VerifiedAt = reader["ESS_VerifiedAt"] as DateTime?,
                    ApprovedAt = reader["ESS_ApprovedAt"] as DateTime?,
                    LockedAt = reader["ESS_LockedAt"] as DateTime?,
                    TotalStudents = Convert.ToInt32(reader["EligibleCount"] ?? 0),
                    MarksEntered = Convert.ToInt32(reader["EnteredCount"] ?? 0)
                });
            }

            if (await reader.NextResultAsync())
            {
                while (await reader.ReadAsync())
                {
                    logs.Add(new MarksAuditLogRowViewModel
                    {
                        ExamSubjectId = reader.GetGuid(reader.GetOrdinal("ExamSubjectId")),
                        SubjectName = reader.GetStringOrNull("SubjectName"),
                        FromStatus = reader.GetStringOrNull("FromStatus"),
                        ToStatus = reader.GetStringOrNull("ToStatus") ?? string.Empty,
                        ActionBy = reader.GetStringOrNull("PerformedBy") ?? "System",
                        ActionAt = reader.GetDateTime(reader.GetOrdinal("PerformedAt")),
                        Remarks = reader.GetStringOrNull("Remarks")
                    });
                }
            }

            return (subjects, logs);
        }

        private static Mark MapMark(SqlDataReader reader) => new()
        {
            M_Id = reader.GetGuid(reader.GetOrdinal("M_Id")),
            M_ExamSubjectId = reader.GetGuid(reader.GetOrdinal("M_ExamSubjectId")),
            M_StudentId = reader.GetGuid(reader.GetOrdinal("M_StudentId")),
            M_MarksObtained = reader.GetDecimal(reader.GetOrdinal("M_MarksObtained")),
            M_Percentage = reader.GetNullable<decimal>("M_Percentage"),
            M_Remarks = reader.GetStringOrNull("M_Remarks") ?? string.Empty,
            M_CreatedAt = reader.GetDateTime(reader.GetOrdinal("M_CreatedAt")),
            M_UpdatedAt = reader.GetDateTime(reader.GetOrdinal("M_UpdatedAt")),
            StudentName = reader.GetStringOrNull("StudentName") ?? string.Empty,
            StudentCode = reader.GetStringOrNull("StudentCode") ?? string.Empty,
            TheoryMarks = reader.GetNullable<decimal>("EMX_TheoryMarks"),
            PracticalMarks = reader.GetNullable<decimal>("EMX_PracticalMarks"),
            InternalMarks = reader.GetNullable<decimal>("EMX_InternalMarks"),
            ProjectMarks = reader.GetNullable<decimal>("EMX_ProjectMarks"),
            IsAbsent = reader.HasColumn("IsAbsent") && reader["IsAbsent"] != DBNull.Value && Convert.ToBoolean(reader["IsAbsent"]),
            IsExempt = reader.HasColumn("IsExempt") && reader["IsExempt"] != DBNull.Value && Convert.ToBoolean(reader["IsExempt"]),
            SubmissionStatus = reader.GetStringOrNull("SubmissionStatus") ?? "Draft",
            UpdatedByName = reader.GetStringOrNull("UpdatedByName"),
            UpdatedAt = reader.HasColumn("UpdatedAt") ? reader["UpdatedAt"] as DateTime? : null
        };
    }

    public class ExamResultsDAL : IExamResultsDAL
    {
        private readonly DBHelper _dbHelper;

        public ExamResultsDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<List<Result>> GetByExamAdminAsync(Guid examId, Guid tenantId)
            => await GetFilteredAsync(tenantId, examId, null, null, null, null, null);

        public async Task<List<Result>> GetFilteredAsync(Guid tenantId, Guid? examId, Guid? courseId, Guid? batchId, Guid? subjectId, string? resultStatus, string? searchTerm)
        {
            var list = new List<Result>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Results_R", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = examId.HasValue && !courseId.HasValue && !batchId.HasValue && !subjectId.HasValue && string.IsNullOrWhiteSpace(resultStatus) && string.IsNullOrWhiteSpace(searchTerm) ? "GetByExamAdmin" : "GetFiltered";
            cmd.Parameters.Add("@R_ExamId", SqlDbType.UniqueIdentifier).Value = (object?)examId ?? DBNull.Value;
            cmd.Parameters.Add("@R_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@CourseId", SqlDbType.UniqueIdentifier).Value = (object?)courseId ?? DBNull.Value;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = (object?)batchId ?? DBNull.Value;
            cmd.Parameters.Add("@SubjectId", SqlDbType.UniqueIdentifier).Value = (object?)subjectId ?? DBNull.Value;
            cmd.Parameters.Add("@ResultStatus", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(resultStatus) ? DBNull.Value : resultStatus;
            cmd.Parameters.Add("@SearchTerm", SqlDbType.NVarChar, 150).Value = string.IsNullOrWhiteSpace(searchTerm) ? DBNull.Value : searchTerm;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new Result
                {
                    R_Id = reader.GetGuid(reader.GetOrdinal("R_Id")),
                    R_ExamId = reader.GetGuid(reader.GetOrdinal("R_ExamId")),
                    R_StudentId = reader.GetGuid(reader.GetOrdinal("R_StudentId")),
                    R_TotalMarks = reader.GetDecimal(reader.GetOrdinal("R_TotalMarks")),
                    R_MarksObtained = reader.GetDecimal(reader.GetOrdinal("R_MarksObtained")),
                    R_Percentage = reader.GetDecimal(reader.GetOrdinal("R_Percentage")),
                    R_Grade = reader.GetStringOrNull("R_Grade"),
                    R_GradePoint = reader.GetNullable<decimal>("R_GradePoint"),
                    R_Division = reader.GetStringOrNull("R_Division"),
                    R_Rank = reader.GetNullable<int>("R_Rank"),
                    R_IsPass = reader.HasColumn("R_IsPass") && reader["R_IsPass"] != DBNull.Value && Convert.ToBoolean(reader["R_IsPass"]),
                    R_ResultStatus = reader.GetStringOrNull("R_ResultStatus") ?? "Pending",
                    R_Remarks = reader.GetStringOrNull("R_Remarks"),
                    R_PublishedAt = reader.HasColumn("R_PublishedAt") ? reader["R_PublishedAt"] as DateTime? : null,
                    R_CreatedAt = reader.GetDateTime(reader.GetOrdinal("R_CreatedAt")),
                    R_UpdatedAt = reader.GetDateTime(reader.GetOrdinal("R_UpdatedAt")),
                    StudentName = reader.GetStringOrNull("StudentName"),
                    StudentCode = reader.GetStringOrNull("StudentCode"),
                    RollNumber = reader.GetStringOrNull("RollNumber"),
                    ExamName = reader.GetStringOrNull("ExamName"),
                    CourseName = reader.GetStringOrNull("CourseName"),
                    BatchName = reader.GetStringOrNull("BatchName")
                });
            }
            return list;
        }

        public async Task<List<Result>> GetPublishedByStudentAsync(Guid studentId, Guid tenantId)
        {
            var list = new List<Result>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Results_R", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetPublishedByStudent";
            cmd.Parameters.Add("@R_StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@R_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new Result
                {
                    R_Id = reader.GetGuid(reader.GetOrdinal("R_Id")),
                    R_ExamId = reader.GetGuid(reader.GetOrdinal("R_ExamId")),
                    R_StudentId = reader.GetGuid(reader.GetOrdinal("R_StudentId")),
                    R_TotalMarks = reader.GetDecimal(reader.GetOrdinal("R_TotalMarks")),
                    R_MarksObtained = reader.GetDecimal(reader.GetOrdinal("R_MarksObtained")),
                    R_Percentage = reader.GetDecimal(reader.GetOrdinal("R_Percentage")),
                    R_Grade = reader.GetStringOrNull("R_Grade"),
                    R_ResultStatus = reader.GetStringOrNull("R_ResultStatus") ?? "Pending",
                    R_PublishedAt = reader["R_PublishedAt"] as DateTime?,
                    ExamName = reader.GetStringOrNull("ExamName")
                });
            }
            return list;
        }

        public async Task<(bool Success, string Message)> CalculateResultsWithMessageAsync(Guid examId, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Results_R", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Calculate";
            cmd.Parameters.Add("@R_ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@R_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return (Convert.ToInt32(reader["Success"]) == 1, reader["Message"] as string ?? string.Empty);
            return (false, "Result calculation returned no response.");
        }

        public async Task<bool> CalculateResultsAsync(Guid examId, Guid tenantId)
            => (await CalculateResultsWithMessageAsync(examId, tenantId)).Success;

        public async Task<(bool Success, string Message)> PublishResultsWithMessageAsync(Guid examId, Guid tenantId, string publishedBy)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Results_R", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Publish";
            cmd.Parameters.Add("@R_ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@R_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@PublishedBy", SqlDbType.NVarChar, 200).Value = publishedBy;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return (Convert.ToInt32(reader["Success"]) == 1, reader["Message"] as string ?? string.Empty);
            return (false, "Publish failed.");
        }

        public async Task<bool> PublishResultsAsync(Guid examId, Guid tenantId, string publishedBy)
            => (await PublishResultsWithMessageAsync(examId, tenantId, publishedBy)).Success;

        public async Task<(bool Success, string Message)> UnpublishResultsAsync(Guid examId, Guid tenantId, string actionBy)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Results_R", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Unpublish";
            cmd.Parameters.Add("@R_ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@R_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@PublishedBy", SqlDbType.NVarChar, 200).Value = actionBy;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return (Convert.ToInt32(reader["Success"]) == 1, reader["Message"] as string ?? string.Empty);
            return (false, "Unpublish failed.");
        }

        public async Task<MarksheetViewModel?> GetMarksheetFromSpAsync(Guid examId, Guid studentId, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Marksheet_Get", conn);
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return null;

            var vm = new MarksheetViewModel
            {
                ExamId = examId,
                StudentId = reader.GetGuid(reader.GetOrdinal("StudentId")),
                StudentCode = reader.GetStringOrNull("StudentCode") ?? string.Empty,
                StudentName = reader.GetStringOrNull("StudentName") ?? string.Empty,
                RollNumber = reader.GetStringOrNull("RollNumber"),
                CourseName = reader.GetStringOrNull("CourseName") ?? string.Empty,
                BatchName = reader.GetStringOrNull("BatchName") ?? string.Empty,
                AcademicYear = reader.GetStringOrNull("AcademicYear"),
                ExamName = reader.GetStringOrNull("ExamName") ?? string.Empty,
                OverallGrade = reader.GetStringOrNull("OverallGrade"),
                GradePoint = reader.GetNullable<decimal>("R_GradePoint"),
                Division = reader.GetStringOrNull("R_Division"),
                Rank = reader.GetNullable<int>("R_Rank"),
                ResultStatus = reader.GetStringOrNull("R_ResultStatus") ?? "Pending",
                Remarks = reader.GetStringOrNull("R_Remarks")
            };

            if (await reader.NextResultAsync())
            {
                while (await reader.ReadAsync())
                {
                    vm.Subjects.Add(new SubjectMarksheetRowViewModel
                    {
                        SubjectName = reader.GetStringOrNull("SubjectName") ?? string.Empty,
                        SubjectCode = reader.GetStringOrNull("SubjectCode"),
                        MaxMarks = reader.GetDecimal(reader.GetOrdinal("MaxMarks")),
                        PassMarks = reader.GetDecimal(reader.GetOrdinal("PassMarks")),
                        MarksObtained = reader.GetNullable<decimal>("MarksObtained"),
                        TheoryMarks = reader.GetNullable<decimal>("TheoryMarks"),
                        PracticalMarks = reader.GetNullable<decimal>("PracticalMarks"),
                        InternalMarks = reader.GetNullable<decimal>("InternalMarks"),
                        ProjectMarks = reader.GetNullable<decimal>("ProjectMarks"),
                        IsAbsent = reader.HasColumn("IsAbsent") && reader["IsAbsent"] != DBNull.Value && Convert.ToBoolean(reader["IsAbsent"]),
                        IsExempt = reader.HasColumn("IsExempt") && reader["IsExempt"] != DBNull.Value && Convert.ToBoolean(reader["IsExempt"]),
                        Percentage = reader.GetNullable<decimal>("Percentage"),
                        Grade = reader.GetStringOrNull("Grade"),
                        SubjectStatus = reader.GetStringOrNull("SubjectStatus") ?? "Pass"
                    });
                }
            }

            return vm;
        }

        public async Task<List<ResultPublicationHistory>> GetHistoryAsync(Guid examId, Guid tenantId)
        {
            var list = new List<ResultPublicationHistory>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Results_R", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetHistory";
            cmd.Parameters.Add("@R_ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@R_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new ResultPublicationHistory
                {
                    RPH_Id = reader.GetGuid(reader.GetOrdinal("RPH_Id")),
                    RPH_TenantId = reader.GetGuid(reader.GetOrdinal("RPH_TenantId")),
                    RPH_ExamId = reader.GetGuid(reader.GetOrdinal("RPH_ExamId")),
                    RPH_StudentId = reader.GetGuid(reader.GetOrdinal("RPH_StudentId")),
                    RPH_Version = reader.GetInt32(reader.GetOrdinal("RPH_Version")),
                    RPH_TotalMarks = reader.GetDecimal(reader.GetOrdinal("RPH_TotalMarks")),
                    RPH_MarksObtained = reader.GetDecimal(reader.GetOrdinal("RPH_MarksObtained")),
                    RPH_Percentage = reader.GetDecimal(reader.GetOrdinal("RPH_Percentage")),
                    RPH_Grade = reader.GetStringOrNull("RPH_Grade"),
                    RPH_ResultStatus = reader.GetStringOrNull("RPH_ResultStatus") ?? string.Empty,
                    RPH_PublishedAt = reader.GetDateTime(reader.GetOrdinal("RPH_PublishedAt")),
                    RPH_PublishedBy = reader.GetStringOrNull("RPH_PublishedBy"),
                    StudentName = reader.GetStringOrNull("StudentName"),
                    ExamName = reader.GetStringOrNull("ExamName")
                });
            }
            return list;
        }
    }

    public class ExamAnalyticsDAL : IExamAnalyticsDAL
    {
        private readonly DBHelper _dbHelper;

        public ExamAnalyticsDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<ExamAnalyticsViewModel> GetAnalyticsAsync(Guid examId, Guid tenantId)
        {
            var vm = new ExamAnalyticsViewModel { ExamId = examId };

            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();

            using (var cmd = _dbHelper.CreateCommand("USP_Examination_Analytics", conn))
            {
                cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "ClassPerformance";
                cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
                cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    vm.ExamName = reader.GetStringOrNull("ExamName") ?? string.Empty;
                    vm.TotalStudents = Convert.ToInt32(reader["TotalStudents"]);
                    vm.PassCount = Convert.ToInt32(reader["PassCount"]);
                    vm.FailCount = Convert.ToInt32(reader["FailCount"]);
                    vm.AvgPercentage = Convert.ToDecimal(reader["AvgPercentage"]);
                    vm.HighestPercentage = Convert.ToDecimal(reader["HighestPct"]);
                    vm.LowestPercentage = Convert.ToDecimal(reader["LowestPct"]);
                }
            }

            using (var cmd = _dbHelper.CreateCommand("USP_Examination_Analytics", conn))
            {
                cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "SubjectPerformance";
                cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
                cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    vm.SubjectStats.Add(new SubjectAnalyticsViewModel
                    {
                        SubjectName = reader.GetStringOrNull("SubjectName") ?? string.Empty,
                        MaxMarks = Convert.ToDecimal(reader["MaxMarks"]),
                        AvgMarks = Convert.ToDecimal(reader["AvgMarks"]),
                        MaxObtained = Convert.ToDecimal(reader["MaxObtained"]),
                        MinObtained = Convert.ToDecimal(reader["MinObtained"]),
                        StudentCount = Convert.ToInt32(reader["StudentCount"]),
                        PassCount = Convert.ToInt32(reader["PassCount"])
                    });
                }
            }

            using (var cmd = _dbHelper.CreateCommand("USP_Examination_Analytics", conn))
            {
                cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GradeDistribution";
                cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
                cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var count = Convert.ToInt32(reader["StudentCount"]);
                    vm.GradeDistribution.Add(new GradeDistributionViewModel
                    {
                        Grade = reader.GetStringOrNull("Grade") ?? "N/A",
                        StudentCount = count,
                        Percentage = vm.TotalStudents > 0 ? Math.Round((decimal)count / vm.TotalStudents * 100, 2) : 0
                    });
                }
            }

            return vm;
        }
    }

    public class PortalExaminationDAL : IPortalExaminationDAL
    {
        private readonly DBHelper _dbHelper;

        public PortalExaminationDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<List<PortalExamRoutineViewModel>> GetUpcomingExamsAsync(Guid studentId, Guid tenantId)
        {
            var list = new List<PortalExamRoutineViewModel>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Portal_Examination", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetUpcomingExams";
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new PortalExamRoutineViewModel
                {
                    ExamId = reader.GetGuid(reader.GetOrdinal("ExamId")),
                    ExamName = reader.GetStringOrNull("ExamName") ?? string.Empty,
                    ExamCode = reader.GetStringOrNull("ExamCode") ?? string.Empty,
                    ExamStatus = reader.GetStringOrNull("ExamStatus") ?? string.Empty,
                    ExamTypeName = reader.GetStringOrNull("ExamTypeName"),
                    StartDate = reader.GetDateTime(reader.GetOrdinal("StartDate")),
                    EndDate = reader.GetDateTime(reader.GetOrdinal("EndDate")),
                    RollNumber = reader.GetStringOrNull("RollNumber")
                });
            }
            return list;
        }

        public async Task<PortalExamRoutineViewModel?> GetExamRoutineAsync(Guid examId, Guid studentId, Guid tenantId)
        {
            var vm = new PortalExamRoutineViewModel { ExamId = examId };
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Portal_Examination", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetExamRoutine";
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                vm.Schedule.Add(new ExamSubjectScheduleViewModel
                {
                    ES_Id = reader.GetGuid(reader.GetOrdinal("ES_Id")),
                    ES_SubjectId = reader.GetGuid(reader.GetOrdinal("ES_SubjectId")),
                    SubjectName = reader.GetStringOrNull("SubjectName") ?? string.Empty,
                    SubjectCode = reader.GetStringOrNull("SubjectCode"),
                    ES_MaxMarks = reader.GetDecimal(reader.GetOrdinal("ES_MaxMarks")),
                    ES_PassMarks = reader.GetDecimal(reader.GetOrdinal("ES_PassMarks")),
                    SubjectType = reader.GetStringOrNull("SubjectType") ?? "Compulsory",
                    TheoryMaxMarks = reader.GetNullable<decimal>("TheoryMaxMarks"),
                    PracticalMaxMarks = reader.GetNullable<decimal>("PracticalMaxMarks"),
                    InternalMaxMarks = reader.GetNullable<decimal>("InternalMaxMarks"),
                    ProjectMaxMarks = reader.GetNullable<decimal>("ProjectMaxMarks"),
                    ExamDate = reader.HasColumn("ExamDate") ? reader["ExamDate"] as DateTime? : null,
                    StartTime = reader.HasColumn("StartTime") ? reader["StartTime"] as TimeSpan? : null,
                    EndTime = reader.HasColumn("EndTime") ? reader["EndTime"] as TimeSpan? : null,
                    Duration = reader.GetNullable<int>("Duration"),
                    ClassroomName = reader.GetStringOrNull("ClassroomName"),
                    InvigilatorName = reader.GetStringOrNull("InvigilatorName")
                });
            }
            return vm;
        }

        public async Task<AdmitCardViewModel?> GetAdmitCardAsync(Guid studentId, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Portal_Examination", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetAdmitCard";
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return new AdmitCardViewModel
                {
                    RollNumber = reader.GetStringOrNull("RollNumber"),
                    IsEligible = !reader.HasColumn("IsEligible") || (reader["IsEligible"] is bool b ? b : true),
                    StudentId = reader.GetGuid(reader.GetOrdinal("StudentId")),
                    StudentCode = reader.GetStringOrNull("StudentCode") ?? string.Empty,
                    StudentName = reader.GetStringOrNull("StudentName") ?? string.Empty,
                    AdmissionNumber = reader.GetStringOrNull("AdmissionNumber"),
                    DateOfBirth = reader.HasColumn("DateOfBirth") ? reader["DateOfBirth"] as DateTime? : null,
                    Gender = reader.GetStringOrNull("Gender"),
                    ExamId = reader.GetGuid(reader.GetOrdinal("ExamId")),
                    ExamName = reader.GetStringOrNull("ExamName") ?? string.Empty,
                    ExamCode = reader.GetStringOrNull("ExamCode") ?? string.Empty,
                    ExamStartDate = reader.GetDateTime(reader.GetOrdinal("ExamStartDate")),
                    ExamEndDate = reader.GetDateTime(reader.GetOrdinal("ExamEndDate")),
                    CourseName = reader.GetStringOrNull("CourseName"),
                    BatchName = reader.GetStringOrNull("BatchName"),
                    AcademicYearName = reader.GetStringOrNull("AcademicYearName"),
                    PhotoUrl = reader.GetStringOrNull("PhotoUrl"),
                    EligibilityRemarks = reader.GetStringOrNull("EligibilityRemarks"),
                    OrganisationName = reader.GetStringOrNull("OrganisationName"),
                    OrganisationLogoUrl = reader.GetStringOrNull("OrganisationLogoUrl"),
                    BranchName = reader.GetStringOrNull("BranchName")
                };
            }
            return null;
        }

        public async Task<List<PortalExamResultViewModel>> GetPublishedResultsAsync(Guid studentId, Guid tenantId)
        {
            var list = new List<PortalExamResultViewModel>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Portal_Examination", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetPublishedResults";
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new PortalExamResultViewModel
                {
                    ExamId = reader.GetGuid(reader.GetOrdinal("ExamId")),
                    ExamName = reader.GetStringOrNull("ExamName") ?? string.Empty,
                    ExamCode = reader.GetStringOrNull("ExamCode") ?? string.Empty,
                    ExamTypeName = reader.GetStringOrNull("ExamTypeName"),
                    PublishedAt = reader.HasColumn("PublishedAt") ? reader["PublishedAt"] as DateTime? : null,
                    TotalMarks = reader.GetDecimal(reader.GetOrdinal("TotalMarks")),
                    MarksObtained = reader.GetDecimal(reader.GetOrdinal("MarksObtained")),
                    Percentage = reader.GetDecimal(reader.GetOrdinal("Percentage")),
                    Grade = reader.GetStringOrNull("Grade"),
                    ResultStatus = reader.GetStringOrNull("ResultStatus") ?? "Pending"
                });
            }
            return list;
        }

        public async Task<PortalMarksheetViewModel?> GetMarksheetAsync(Guid examId, Guid studentId, Guid tenantId)
        {
            var vm = new PortalMarksheetViewModel();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Portal_Examination", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetMarkSheet";
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                vm.Subjects.Add(new SubjectMarksheetRowViewModel
                {
                    SubjectName = reader.GetStringOrNull("SubjectName") ?? string.Empty,
                    MaxMarks = reader.GetDecimal(reader.GetOrdinal("MaxMarks")),
                    PassMarks = reader.GetDecimal(reader.GetOrdinal("PassMarks")),
                    MarksObtained = reader.GetNullable<decimal>("MarksObtained"),
                    TheoryMarks = reader.GetNullable<decimal>("TheoryMarks"),
                    PracticalMarks = reader.GetNullable<decimal>("PracticalMarks"),
                    InternalMarks = reader.GetNullable<decimal>("InternalMarks"),
                    ProjectMarks = reader.GetNullable<decimal>("ProjectMarks"),
                    Percentage = reader.GetNullable<decimal>("Percentage"),
                    Grade = reader.GetStringOrNull("Grade"),
                    SubjectStatus = reader.GetStringOrNull("SubjectStatus") ?? "Pass"
                });
            }
            return vm;
        }

        public async Task<List<ExamAttendanceRecord>> GetExamAttendanceAsync(Guid examId, Guid studentId, Guid tenantId)
        {
            var list = new List<ExamAttendanceRecord>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Portal_Examination", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetExamAttendance";
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new ExamAttendanceRecord
                {
                    EA_Id = reader.GetGuid(reader.GetOrdinal("EA_Id")),
                    EA_TenantId = reader.GetGuid(reader.GetOrdinal("EA_TenantId")),
                    EA_ExamId = reader.GetGuid(reader.GetOrdinal("EA_ExamId")),
                    EA_ExamSubjectId = reader.GetGuid(reader.GetOrdinal("EA_ExamSubjectId")),
                    EA_StudentId = reader.GetGuid(reader.GetOrdinal("EA_StudentId")),
                    EA_AttendanceStatus = reader.GetStringOrNull("EA_AttendanceStatus") ?? "Present",
                    EA_Remarks = reader.GetStringOrNull("EA_Remarks"),
                    StudentName = reader.GetStringOrNull("StudentName"),
                    StudentCode = reader.GetStringOrNull("StudentCode"),
                    SubjectName = reader.GetStringOrNull("SubjectName"),
                    ExamDate = reader.HasColumn("ExamDate") ? reader["ExamDate"] as DateTime? : null
                });
            }
            return list;
        }
    }

    public class ExamPromotionDAL : IExamPromotionDAL
    {
        private readonly DBHelper _dbHelper;

        public ExamPromotionDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<List<StudentPromotionRowViewModel>> GetEligibleStudentsAsync(Guid examId, Guid tenantId)
        {
            var list = new List<StudentPromotionRowViewModel>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Promotion_Process", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetEligibleStudents";
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new StudentPromotionRowViewModel
                {
                    StudentId = reader.GetGuid(reader.GetOrdinal("StudentId")),
                    StudentCode = reader.GetStringOrNull("StudentCode") ?? string.Empty,
                    StudentName = reader.GetStringOrNull("StudentName") ?? string.Empty,
                    Percentage = reader.GetDecimal(reader.GetOrdinal("Percentage")),
                    ResultStatus = reader.GetStringOrNull("ResultStatus") ?? string.Empty,
                    PromotionDecision = reader.GetStringOrNull("PromotionDecision") ?? "Promoted",
                    Remarks = reader.GetStringOrNull("Remarks")
                });
            }
            return list;
        }

        public async Task<bool> SaveDecisionAsync(Guid examId, Guid studentId, Guid tenantId, Guid? targetBatchId, string decision, string remarks)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Promotion_Process", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "SaveDecision";
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@TargetBatchId", SqlDbType.UniqueIdentifier).Value = (object?)targetBatchId ?? DBNull.Value;
            cmd.Parameters.Add("@Decision", SqlDbType.NVarChar, 30).Value = decision;
            cmd.Parameters.Add("@Remarks", SqlDbType.NVarChar, 500).Value = (object?)remarks ?? DBNull.Value;

            await conn.OpenAsync();
            return await cmd.ExecuteNonQueryAsync() > 0;
        }

        public async Task<bool> ConfirmBatchPromotionAsync(Guid examId, Guid tenantId, Guid confirmedById)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Promotion_Process", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "ConfirmBatchPromotion";
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ConfirmedById", SqlDbType.UniqueIdentifier).Value = confirmedById;

            await conn.OpenAsync();
            return await cmd.ExecuteNonQueryAsync() > 0;
        }
    }

    public class ExamManagementDAL : IExamManagementDAL
    {
        private readonly DBHelper _dbHelper;

        public ExamManagementDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<List<ExamType>> GetExamTypesAsync(Guid tenantId)
        {
            var list = new List<ExamType>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_ExamTypes_ET", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "GetAll";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new ExamType
                {
                    ET_Id = reader.GetGuid(reader.GetOrdinal("ET_Id")),
                    ET_TenantId = reader.GetGuid(reader.GetOrdinal("ET_TenantId")),
                    ET_Name = reader.GetStringOrNull("ET_Name") ?? string.Empty,
                    ET_Code = reader.GetStringOrNull("ET_Code") ?? string.Empty,
                    ET_Description = reader.GetStringOrNull("ET_Description") ?? string.Empty,
                    ET_WeightagePercentage = reader.GetNullable<decimal>("ET_WeightagePercentage"),
                    ET_IsActive = !reader.HasColumn("ET_IsActive") || Convert.ToBoolean(reader["ET_IsActive"])
                });
            }
            return list;
        }

        public async Task<ExamType?> GetExamTypeByIdAsync(Guid id, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_ExamTypes_ET", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "GetById";
            cmd.Parameters.Add("@ET_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return new ExamType
                {
                    ET_Id = reader.GetGuid(reader.GetOrdinal("ET_Id")),
                    ET_TenantId = reader.GetGuid(reader.GetOrdinal("ET_TenantId")),
                    ET_Name = reader.GetStringOrNull("ET_Name") ?? string.Empty,
                    ET_Code = reader.GetStringOrNull("ET_Code") ?? string.Empty,
                    ET_Description = reader.GetStringOrNull("ET_Description") ?? string.Empty,
                    ET_WeightagePercentage = reader.GetNullable<decimal>("ET_WeightagePercentage"),
                    ET_IsActive = !reader.HasColumn("ET_IsActive") || Convert.ToBoolean(reader["ET_IsActive"])
                };
            }
            return null;
        }

        public async Task<(bool Success, string Message, Guid Id)> SaveExamTypeAsync(ExamType examType, Guid tenantId)
        {
            bool isInsert = examType.ET_Id == Guid.Empty;
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_ExamTypes_ET", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = isInsert ? "Insert" : "Update";
            cmd.Parameters.Add("@ET_Id", SqlDbType.UniqueIdentifier).Value = isInsert ? DBNull.Value : examType.ET_Id;
            cmd.Parameters.Add("@ET_Name", SqlDbType.NVarChar, 100).Value = examType.ET_Name;
            cmd.Parameters.Add("@ET_Code", SqlDbType.NVarChar, 50).Value = examType.ET_Code;
            cmd.Parameters.Add("@ET_WeightagePercentage", SqlDbType.Decimal).Value = (object?)examType.ET_WeightagePercentage ?? 0m;
            cmd.Parameters.Add("@ET_Description", SqlDbType.NVarChar, -1).Value = (object?)examType.ET_Description ?? DBNull.Value;
            cmd.Parameters.Add("@ET_IsActive", SqlDbType.Bit).Value = examType.ET_IsActive;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            var outParam = cmd.Parameters.Add("@NewId", SqlDbType.UniqueIdentifier);
            outParam.Direction = ParameterDirection.Output;

            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
            var id = isInsert && outParam.Value is Guid newGuid ? newGuid : examType.ET_Id;
            return (true, isInsert ? "Exam type created." : "Exam type updated.", id);
        }

        public async Task<bool> ToggleExamTypeActiveAsync(Guid id, Guid tenantId, bool? isActive = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_ExamTypes_ET", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "ToggleActive";
            cmd.Parameters.Add("@ET_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ET_IsActive", SqlDbType.Bit).Value = (object?)isActive ?? DBNull.Value;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            return await reader.ReadAsync() && Convert.ToInt32(reader["Success"]) == 1;
        }

        public async Task<bool> DeleteExamTypeAsync(Guid id, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_ExamTypes_ET", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "Delete";
            cmd.Parameters.Add("@ET_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
            return true;
        }

        public async Task<List<GradeScaleViewModel>> GetGradeScalesWithItemsAsync(Guid tenantId, Guid? gradeScaleId = null)
        {
            var scales = new List<GradeScaleViewModel>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_GradeScale_GetWithItems", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@GradeScaleId", SqlDbType.UniqueIdentifier).Value = (object?)gradeScaleId ?? DBNull.Value;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                scales.Add(new GradeScaleViewModel
                {
                    GradeScaleId = reader.GetGuid(reader.GetOrdinal("GradeScaleId")),
                    Name = reader.GetStringOrNull("GradeScaleName") ?? string.Empty,
                    Code = reader.GetStringOrNull("GradeScaleCode") ?? string.Empty,
                    Description = reader.GetStringOrNull("Description"),
                    MinPercent = reader.GetNullable<decimal>("MinPercent"),
                    MaxPercent = reader.GetNullable<decimal>("MaxPercent"),
                    IsDefault = reader["IsDefault"] != DBNull.Value && Convert.ToBoolean(reader["IsDefault"]),
                    IsActive = reader["IsActive"] == DBNull.Value || Convert.ToBoolean(reader["IsActive"])
                });
            }

            if (await reader.NextResultAsync())
            {
                var map = scales.ToDictionary(s => s.GradeScaleId);
                while (await reader.ReadAsync())
                {
                    var gsId = reader.GetGuid(reader.GetOrdinal("GradeScaleId"));
                    if (map.TryGetValue(gsId, out var scale))
                    {
                        scale.Items.Add(new GradeScaleItemViewModel
                        {
                            GradeScaleItemId = reader.GetGuid(reader.GetOrdinal("GradeScaleItemId")),
                            GradeScaleId = gsId,
                            Grade = reader.GetStringOrNull("Grade") ?? string.Empty,
                            MinPercent = reader.GetDecimal(reader.GetOrdinal("MinPercent")),
                            MaxPercent = reader.GetDecimal(reader.GetOrdinal("MaxPercent")),
                            GradePoint = reader.GetDecimal(reader.GetOrdinal("GradePoint")),
                            Remarks = reader.GetStringOrNull("Remarks"),
                            IsPass = reader["IsPass"] == DBNull.Value || Convert.ToBoolean(reader["IsPass"]),
                            SequenceNo = reader.GetNullable<int>("SequenceNo") ?? 1
                        });
                    }
                }
            }

            return scales;
        }

        public async Task<(bool Success, string Message, Guid? Id)> SaveGradeScaleAsync(Guid tenantId, GradeScaleViewModel model)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_GradeScale_Save", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@GS_Id", SqlDbType.UniqueIdentifier).Value = model.GradeScaleId == Guid.Empty ? DBNull.Value : model.GradeScaleId;
            cmd.Parameters.Add("@GS_Name", SqlDbType.NVarChar, 100).Value = model.Name;
            cmd.Parameters.Add("@GS_Code", SqlDbType.NVarChar, 50).Value = model.Code;
            cmd.Parameters.Add("@GS_Description", SqlDbType.NVarChar, -1).Value = (object?)model.Description ?? DBNull.Value;
            cmd.Parameters.Add("@GS_IsDefault", SqlDbType.Bit).Value = model.IsDefault;
            cmd.Parameters.Add("@GS_IsActive", SqlDbType.Bit).Value = model.IsActive;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                var ok = Convert.ToInt32(reader["Success"]) == 1;
                var msg = reader["Message"] as string ?? string.Empty;
                var id = reader.HasColumn("Id") && reader["Id"] != DBNull.Value ? (Guid?)reader.GetGuid(reader.GetOrdinal("Id")) : model.GradeScaleId;
                return (ok, msg, id);
            }
            return (false, "Unable to save grade scale.", null);
        }

        public async Task<(bool Success, string Message)> SaveGradeScaleItemsAsync(Guid tenantId, Guid gradeScaleId, List<GradeScaleItemViewModel> items)
        {
            var payload = JsonSerializer.Serialize(items.Select((i, idx) => new
            {
                i.Grade,
                i.MinPercent,
                i.MaxPercent,
                i.GradePoint,
                i.Remarks,
                i.IsPass,
                SequenceNo = i.SequenceNo > 0 ? i.SequenceNo : idx + 1
            }));

            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_GradeScale_SaveItems", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@GradeScaleId", SqlDbType.UniqueIdentifier).Value = gradeScaleId;
            cmd.Parameters.Add("@Items", SqlDbType.NVarChar, -1).Value = payload;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return (Convert.ToInt32(reader["Success"]) == 1, reader["Message"] as string ?? string.Empty);

            return (false, "Unable to save grade scale items.");
        }

        public async Task<List<TeacherAssignedPaperViewModel>> GetTeacherAssignedPapersAsync(Guid tenantId, Guid teacherId)
        {
            var list = new List<TeacherAssignedPaperViewModel>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Teacher_GetAssignedPapers", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@TeacherId", SqlDbType.UniqueIdentifier).Value = teacherId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new TeacherAssignedPaperViewModel
                {
                    ExamId = reader.GetGuid(reader.GetOrdinal("ExamId")),
                    ExamName = reader.GetStringOrNull("ExamName") ?? string.Empty,
                    ExamCode = reader.GetStringOrNull("ExamCode") ?? string.Empty,
                    ExamStatus = reader.GetStringOrNull("ExamStatus") ?? string.Empty,
                    StartDate = reader.GetDateTime(reader.GetOrdinal("StartDate")),
                    EndDate = reader.GetDateTime(reader.GetOrdinal("EndDate")),
                    CourseName = reader.GetStringOrNull("CourseName"),
                    BatchName = reader.GetStringOrNull("BatchName"),
                    ExamSubjectId = reader.GetGuid(reader.GetOrdinal("ExamSubjectId")),
                    SubjectId = reader.GetGuid(reader.GetOrdinal("SubjectId")),
                    SubjectName = reader.GetStringOrNull("SubjectName") ?? string.Empty,
                    SubjectCode = reader.GetStringOrNull("SubjectCode"),
                    MaxMarks = reader.GetDecimal(reader.GetOrdinal("MaxMarks")),
                    PassMarks = reader.GetDecimal(reader.GetOrdinal("PassMarks")),
                    ExamDate = reader.HasColumn("ExamDate") ? reader["ExamDate"] as DateTime? : null,
                    StartTime = reader.HasColumn("StartTime") ? reader["StartTime"] as TimeSpan? : null,
                    EndTime = reader.HasColumn("EndTime") ? reader["EndTime"] as TimeSpan? : null,
                    ClassroomName = reader.GetStringOrNull("ClassroomName"),
                    SubmissionStatus = reader.GetStringOrNull("SubmissionStatus") ?? "Draft",
                    MarksEntered = Convert.ToInt32(reader["MarksEntered"] ?? 0),
                    EligibleStudents = Convert.ToInt32(reader["EligibleStudents"] ?? 0)
                });
            }
            return list;
        }

        public async Task<bool> CheckTeacherPaperAccessAsync(Guid tenantId, Guid teacherId, Guid examSubjectId)
        {
            if (teacherId == Guid.Empty || examSubjectId == Guid.Empty) return false;
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Teacher_CheckPaperAccess", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@TeacherId", SqlDbType.UniqueIdentifier).Value = teacherId;
            cmd.Parameters.Add("@ExamSubjectId", SqlDbType.UniqueIdentifier).Value = examSubjectId;

            await conn.OpenAsync();
            var scalar = await cmd.ExecuteScalarAsync();
            return scalar != null && Convert.ToInt32(scalar) == 1;
        }

        public async Task<List<TeacherInvigilationDutyViewModel>> GetTeacherInvigilationDutiesAsync(Guid tenantId, Guid teacherId)
        {
            var list = new List<TeacherInvigilationDutyViewModel>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Teacher_GetInvigilationDuties", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@TeacherId", SqlDbType.UniqueIdentifier).Value = teacherId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new TeacherInvigilationDutyViewModel
                {
                    ExamId = reader.GetGuid(reader.GetOrdinal("ExamId")),
                    ExamName = reader.GetStringOrNull("ExamName") ?? string.Empty,
                    ExamCode = reader.GetStringOrNull("ExamCode") ?? string.Empty,
                    ExamStatus = reader.GetStringOrNull("ExamStatus") ?? string.Empty,
                    CourseName = reader.GetStringOrNull("CourseName"),
                    BatchName = reader.GetStringOrNull("BatchName"),
                    ExamSubjectId = reader.GetGuid(reader.GetOrdinal("ExamSubjectId")),
                    SubjectName = reader.GetStringOrNull("SubjectName") ?? string.Empty,
                    SubjectCode = reader.GetStringOrNull("SubjectCode"),
                    ExamDate = reader.HasColumn("ExamDate") ? reader["ExamDate"] as DateTime? : null,
                    StartTime = reader.HasColumn("StartTime") ? reader["StartTime"] as TimeSpan? : null,
                    EndTime = reader.HasColumn("EndTime") ? reader["EndTime"] as TimeSpan? : null,
                    DurationMins = reader.GetNullable<int>("DurationMins"),
                    ClassroomName = reader.GetStringOrNull("ClassroomName"),
                    RoomLocation = reader.GetStringOrNull("RoomLocation"),
                    IsHeadInvigilator = reader["IsHeadInvigilator"] != DBNull.Value && Convert.ToBoolean(reader["IsHeadInvigilator"])
                });
            }
            return list;
        }

        public async Task<SubjectResultSummaryViewModel?> GetSubjectResultSummaryAsync(Guid tenantId, Guid examSubjectId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_SubjectResultSummary", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamSubjectId", SqlDbType.UniqueIdentifier).Value = examSubjectId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return null;

            return new SubjectResultSummaryViewModel
            {
                ExamId = reader.GetGuid(reader.GetOrdinal("ExamId")),
                ExamName = reader.GetStringOrNull("ExamName") ?? string.Empty,
                ExamCode = reader.GetStringOrNull("ExamCode") ?? string.Empty,
                CourseName = reader.GetStringOrNull("CourseName"),
                BatchName = reader.GetStringOrNull("BatchName"),
                ExamSubjectId = reader.GetGuid(reader.GetOrdinal("ExamSubjectId")),
                SubjectName = reader.GetStringOrNull("SubjectName") ?? string.Empty,
                SubjectCode = reader.GetStringOrNull("SubjectCode"),
                MaxMarks = reader.GetDecimal(reader.GetOrdinal("MaxMarks")),
                PassMarks = reader.GetDecimal(reader.GetOrdinal("PassMarks")),
                SubmissionStatus = reader.GetStringOrNull("SubmissionStatus") ?? "Draft",
                TotalEvaluated = Convert.ToInt32(reader["TotalEvaluated"] ?? 0),
                AbsentCount = Convert.ToInt32(reader["AbsentCount"] ?? 0),
                PassCount = Convert.ToInt32(reader["PassCount"] ?? 0),
                FailCount = Convert.ToInt32(reader["FailCount"] ?? 0),
                AvgMarks = Convert.ToDecimal(reader["AvgMarks"] ?? 0),
                HighestMarks = Convert.ToDecimal(reader["HighestMarks"] ?? 0),
                LowestMarks = Convert.ToDecimal(reader["LowestMarks"] ?? 0)
            };
        }

        public async Task<ExamDashboardSummaryViewModel> GetDashboardSummaryAsync(Guid tenantId, Guid? teacherId = null)
        {
            var vm = new ExamDashboardSummaryViewModel();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Dashboard_Summary", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@TeacherId", SqlDbType.UniqueIdentifier).Value = teacherId.HasValue && teacherId.Value != Guid.Empty ? teacherId.Value : DBNull.Value;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                vm.TotalExams = Convert.ToInt32(reader["TotalExams"] ?? 0);
                vm.UpcomingExamsCount = Convert.ToInt32(reader["UpcomingExamsCount"] ?? 0);
                vm.PendingMarkEntriesCount = Convert.ToInt32(reader["PendingMarkEntriesCount"] ?? 0);
                vm.OverallPassPercentage = Convert.ToDecimal(reader["OverallPassPercentage"] ?? 0);
            }

            if (await reader.NextResultAsync())
            {
                while (await reader.ReadAsync())
                {
                    vm.UpcomingExams.Add(new UpcomingExamWidgetRowViewModel
                    {
                        ExamId = reader.GetGuid(reader.GetOrdinal("ExamId")),
                        ExamName = reader.GetStringOrNull("ExamName") ?? string.Empty,
                        ExamCode = reader.GetStringOrNull("ExamCode") ?? string.Empty,
                        ExamStatus = reader.GetStringOrNull("ExamStatus") ?? string.Empty,
                        StartDate = reader.GetDateTime(reader.GetOrdinal("StartDate")),
                        EndDate = reader.GetDateTime(reader.GetOrdinal("EndDate")),
                        CourseName = reader.GetStringOrNull("CourseName"),
                        BatchName = reader.GetStringOrNull("BatchName"),
                        SubjectCount = Convert.ToInt32(reader["SubjectCount"] ?? 0)
                    });
                }
            }

            return vm;
        }
    }
}
