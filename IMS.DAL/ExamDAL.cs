using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.DAL.Interfaces;
using IMS.Models.Entities;
using IMS.Models.ViewModels;

namespace IMS.DAL.Repositories
{
    public class ExamDAL : IExamDAL
    {
        private readonly DBHelper _dbHelper;

        public ExamDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<Exam> GetByIdAsync(Guid id, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Exams_EX", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "GetById";
            cmd.Parameters.Add("@EX_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@EX_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            return await reader.ReadAsync() ? MapExam(reader) : null;
        }

        public async Task<(List<Exam> Items, int TotalCount)> GetPagedAsync(
            Guid tenantId, string searchTerm, Guid? courseId, Guid? batchId,
            string status, int pageNumber, int pageSize)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Exams_EX", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "GetPaged";
            cmd.Parameters.Add("@EX_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@SearchTerm", SqlDbType.NVarChar, 255).Value = (object)searchTerm ?? DBNull.Value;
            cmd.Parameters.Add("@CourseId", SqlDbType.UniqueIdentifier).Value = (object)courseId ?? DBNull.Value;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = (object)batchId ?? DBNull.Value;
            cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = (object)status ?? DBNull.Value;
            cmd.Parameters.Add("@PageNumber", SqlDbType.Int).Value = pageNumber;
            cmd.Parameters.Add("@PageSize", SqlDbType.Int).Value = pageSize;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();

            int totalCount = 0;
            if (await reader.ReadAsync())
                totalCount = reader.GetInt32(reader.GetOrdinal("TotalCount"));

            var items = new List<Exam>();
            await reader.NextResultAsync();
            while (await reader.ReadAsync())
                items.Add(MapExam(reader));

            return (items, totalCount);
        }

        public async Task<bool> IsCodeTakenAsync(Guid tenantId, string code, Guid? excludeId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Exams_EX", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "ExistsByCode";
            cmd.Parameters.Add("@EX_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@EX_Code", SqlDbType.NVarChar, 50).Value = code;
            cmd.Parameters.Add("@ExcludeId", SqlDbType.UniqueIdentifier).Value = (object)excludeId ?? DBNull.Value;

            await conn.OpenAsync();
            return (int)await cmd.ExecuteScalarAsync() == 1;
        }

        public async Task<Guid> CreateAsync(Exam exam)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Exams_EX", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "Insert";
            AddParameters(cmd, exam);

            await conn.OpenAsync();
            var result = await cmd.ExecuteScalarAsync();
            return Guid.TryParse(result?.ToString(), out var id) ? id : exam.EX_Id;
        }

        public async Task<bool> UpdateAsync(Exam exam)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Exams_EX", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "Update";
            AddParameters(cmd, exam);

            await conn.OpenAsync();
            return (int)await cmd.ExecuteScalarAsync() > 0;
        }

        public async Task<bool> DeleteAsync(Guid id, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Exams_EX", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "Delete";
            cmd.Parameters.Add("@EX_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@EX_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            return (int)await cmd.ExecuteScalarAsync() > 0;
        }

        public Task<bool> PublishExamAsync(Guid id, Guid tenantId, string? actionBy = null)
            => UpdateExamStatusAsync(id, tenantId, "Published", actionBy);

        public Task<bool> UnpublishExamAsync(Guid id, Guid tenantId, string? actionBy = null)
            => UpdateExamStatusAsync(id, tenantId, "Draft", actionBy);

        public Task<bool> CancelExamAsync(Guid id, Guid tenantId, string? actionBy = null)
            => UpdateExamStatusAsync(id, tenantId, "Cancelled", actionBy);

        private async Task<bool> UpdateExamStatusAsync(Guid id, Guid tenantId, string status, string? actionBy)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Exams_UpdateStatus", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@EX_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 30).Value = status;
            cmd.Parameters.Add("@ActionBy", SqlDbType.NVarChar, 200).Value = (object?)actionBy ?? DBNull.Value;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return Convert.ToInt32(reader["Success"]) == 1;
            return false;
        }

        private static void AddParameters(SqlCommand cmd, Exam e)
        {
            cmd.Parameters.Add("@EX_Id", SqlDbType.UniqueIdentifier).Value = e.EX_Id;
            cmd.Parameters.Add("@EX_TenantId", SqlDbType.UniqueIdentifier).Value = e.EX_TenantId;
            cmd.Parameters.Add("@EX_AcademicYearId", SqlDbType.UniqueIdentifier).Value = e.EX_AcademicYearId;
            cmd.Parameters.Add("@EX_CourseId", SqlDbType.UniqueIdentifier).Value = e.EX_CourseId;
            cmd.Parameters.Add("@EX_BatchId", SqlDbType.UniqueIdentifier).Value = e.EX_BatchId;
            cmd.Parameters.Add("@EX_ExamTypeId", SqlDbType.UniqueIdentifier).Value = e.EX_ExamTypeId;
            cmd.Parameters.Add("@EX_Name", SqlDbType.NVarChar, 150).Value = e.EX_Name;
            cmd.Parameters.Add("@EX_Code", SqlDbType.NVarChar, 50).Value = e.EX_Code;
            cmd.Parameters.Add("@EX_StartDate", SqlDbType.Date).Value = e.EX_StartDate;
            cmd.Parameters.Add("@EX_EndDate", SqlDbType.Date).Value = e.EX_EndDate;
            cmd.Parameters.Add("@EX_Status", SqlDbType.NVarChar, 20).Value = e.EX_Status;
        }

        private static Exam MapExam(SqlDataReader r) => new()
        {
            EX_Id = r.GetGuid(r.GetOrdinal("EX_Id")),
            EX_TenantId = r.GetGuid(r.GetOrdinal("EX_TenantId")),
            EX_AcademicYearId = r.GetGuid(r.GetOrdinal("EX_AcademicYearId")),
            EX_CourseId = r.GetGuid(r.GetOrdinal("EX_CourseId")),
            EX_BatchId = r.GetGuid(r.GetOrdinal("EX_BatchId")),
            EX_ExamTypeId = r.GetGuid(r.GetOrdinal("EX_ExamTypeId")),
            EX_Name = r["EX_Name"] as string,
            EX_Code = r["EX_Code"] as string,
            EX_StartDate = r.GetDateTime(r.GetOrdinal("EX_StartDate")),
            EX_EndDate = r.GetDateTime(r.GetOrdinal("EX_EndDate")),
            EX_Status = r["EX_Status"] as string,
            EX_CreatedAt = r.GetDateTime(r.GetOrdinal("EX_CreatedAt")),
            EX_UpdatedAt = r.GetDateTime(r.GetOrdinal("EX_UpdatedAt")),
            AcademicYearName = r["AcademicYearName"] as string,
            CourseName = r["CourseName"] as string,
            BatchName = r["BatchName"] as string,
            ExamTypeName = r["ExamTypeName"] as string
        };
    }

    public class ExamSubjectDAL : IExamSubjectDAL
    {
        private readonly DBHelper _dbHelper;

        public ExamSubjectDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<List<ExamSubject>> GetByExamIdAsync(Guid examId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_ExamSubjects_ES", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "GetByExam";
            cmd.Parameters.Add("@ES_ExamId", SqlDbType.UniqueIdentifier).Value = examId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            var items = new List<ExamSubject>();
            while (await reader.ReadAsync())
            {
                items.Add(new ExamSubject
                {
                    ES_Id = reader.GetGuid(reader.GetOrdinal("ES_Id")),
                    ES_ExamId = reader.GetGuid(reader.GetOrdinal("ES_ExamId")),
                    ES_SubjectId = reader.GetGuid(reader.GetOrdinal("ES_SubjectId")),
                    ES_MaxMarks = reader.GetDecimal(reader.GetOrdinal("ES_MaxMarks")),
                    ES_PassMarks = reader.GetDecimal(reader.GetOrdinal("ES_PassMarks")),
                    ES_Weightage = reader["ES_Weightage"] as decimal?,
                    SubjectName = reader["SubjectName"] as string
                });
            }
            return items;
        }

        public async Task<List<ExamSubject>> GetConfiguredByExamAsync(Guid examId, Guid tenantId)
        {
            var items = new List<ExamSubject>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_SubjectConfig_GetByExam", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                items.Add(new ExamSubject
                {
                    ES_Id = reader.GetGuid(reader.GetOrdinal("ES_Id")),
                    ES_ExamId = reader.GetGuid(reader.GetOrdinal("ES_ExamId")),
                    ES_SubjectId = reader.GetGuid(reader.GetOrdinal("ES_SubjectId")),
                    ES_MaxMarks = reader.GetDecimal(reader.GetOrdinal("ES_MaxMarks")),
                    ES_PassMarks = reader.GetDecimal(reader.GetOrdinal("ES_PassMarks")),
                    ES_Weightage = reader["ES_Weightage"] as decimal?,
                    ES_SequenceNo = reader["ES_SequenceNo"] as int?,
                    ES_GroupCode = reader["ES_GroupCode"] as string,
                    ES_IsMandatory = reader["ES_IsMandatory"] is bool b ? b : true,
                    SubjectName = reader["SubjectName"] as string ?? string.Empty,
                    SubjectCode = reader["SubjectCode"] as string,
                    SubjectType = reader["ESSE_SubjectType"] as string ?? "Compulsory",
                    TheoryMax = reader["ESSE_TheoryMaxMarks"] as decimal?,
                    PracticalMax = reader["ESSE_PracticalMaxMarks"] as decimal?,
                    InternalMax = reader["ESSE_InternalMaxMarks"] as decimal?,
                    ProjectMax = reader["ESSE_ProjectMaxMarks"] as decimal?
                });
            }
            return items;
        }

        public async Task<List<AvailableCourseSubjectViewModel>> GetAvailableSubjectsAsync(Guid examId, Guid tenantId)
        {
            var items = new List<AvailableCourseSubjectViewModel>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_SubjectConfig_AvailableSubjects", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                decimal? defMax = reader["DefaultMaxMarks"] as decimal? ?? reader["SubjectMaxMarks"] as decimal?;
                decimal? defPass = reader["DefaultPassMarks"] as decimal? ?? reader["SubjectPassMarks"] as decimal?;
                items.Add(new AvailableCourseSubjectViewModel
                {
                    SubjectId = reader.GetGuid(reader.GetOrdinal("SubjectId")),
                    SubjectName = reader["SubjectName"] as string ?? string.Empty,
                    SubjectCode = reader["SubjectCode"] as string,
                    IsMandatory = reader["IsMandatory"] is bool b ? b : true,
                    DefaultMaxMarks = defMax ?? 100m,
                    DefaultPassMarks = defPass ?? 35m
                });
            }
            return items;
        }

        public async Task<(bool Success, string Message)> SaveSubjectConfigAsync(Guid examId, Guid tenantId, List<ExamSubjectConfigRowViewModel> subjects)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_SubjectConfig_Save", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;

            var table = new DataTable();
            table.Columns.Add("SubjectId", typeof(Guid));
            table.Columns.Add("SubjectType", typeof(string));
            table.Columns.Add("SequenceNo", typeof(int));
            table.Columns.Add("GroupCode", typeof(string));
            table.Columns.Add("MaxMarks", typeof(decimal));
            table.Columns.Add("PassMarks", typeof(decimal));
            table.Columns.Add("Weightage", typeof(decimal));
            table.Columns.Add("TheoryMax", typeof(decimal));
            table.Columns.Add("PracticalMax", typeof(decimal));
            table.Columns.Add("InternalMax", typeof(decimal));
            table.Columns.Add("ProjectMax", typeof(decimal));
            table.Columns.Add("IsMandatory", typeof(bool));

            int seq = 1;
            foreach (var s in subjects)
            {
                table.Rows.Add(
                    s.SubjectId,
                    string.IsNullOrWhiteSpace(s.SubjectType) ? "Compulsory" : s.SubjectType,
                    s.SequenceNo ?? seq++,
                    (object?)s.GroupCode ?? DBNull.Value,
                    s.MaxMarks,
                    s.PassMarks,
                    (object?)s.Weightage ?? DBNull.Value,
                    (object?)s.TheoryMax ?? DBNull.Value,
                    (object?)s.PracticalMax ?? DBNull.Value,
                    (object?)s.InternalMax ?? DBNull.Value,
                    (object?)s.ProjectMax ?? DBNull.Value,
                    s.IsMandatory
                );
            }

            var tvp = cmd.Parameters.AddWithValue("@Subjects", table);
            tvp.SqlDbType = SqlDbType.Structured;
            tvp.TypeName = "dbo.TVP_SubjectConfig";

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return (Convert.ToInt32(reader["Success"]) == 1, reader["Message"] as string ?? string.Empty);

            return (false, "No response returned from database.");
        }

        public async Task<bool> SaveSubjectsAsync(Guid examId, List<ExamSubject> subjects)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();

            using var deleteCmd = _dbHelper.CreateCommand("USP_ExamSubjects_ES", conn);
            deleteCmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "DeleteByExam";
            deleteCmd.Parameters.Add("@ES_ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            await deleteCmd.ExecuteNonQueryAsync();

            foreach (var subject in subjects)
            {
                using var cmd = _dbHelper.CreateCommand("USP_ExamSubjects_ES", conn);
                cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "Insert";
                cmd.Parameters.Add("@ES_Id", SqlDbType.UniqueIdentifier).Value = subject.ES_Id;
                cmd.Parameters.Add("@ES_ExamId", SqlDbType.UniqueIdentifier).Value = examId;
                cmd.Parameters.Add("@ES_SubjectId", SqlDbType.UniqueIdentifier).Value = subject.ES_SubjectId;
                cmd.Parameters.Add("@ES_MaxMarks", SqlDbType.Decimal).Value = subject.ES_MaxMarks;
                cmd.Parameters.Add("@ES_PassMarks", SqlDbType.Decimal).Value = subject.ES_PassMarks;
                cmd.Parameters.Add("@ES_Weightage", SqlDbType.Decimal).Value = (object)subject.ES_Weightage ?? DBNull.Value;
                await cmd.ExecuteNonQueryAsync();
            }

            return true;
        }

        public async Task<List<ExamSubjectScheduleViewModel>> GetScheduleByExamIdAsync(Guid examId, Guid tenantId)
        {
            var list = new List<ExamSubjectScheduleViewModel>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Routine_GetByExam", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new ExamSubjectScheduleViewModel
                {
                    ES_Id = reader.GetGuid(reader.GetOrdinal("ExamSubjectId")),
                    ES_SubjectId = reader.GetGuid(reader.GetOrdinal("SubjectId")),
                    SubjectName = reader["SubjectName"] as string ?? string.Empty,
                    SubjectCode = reader["SubjectCode"] as string,
                    ES_MaxMarks = reader.GetDecimal(reader.GetOrdinal("MaxMarks")),
                    ES_PassMarks = reader.GetDecimal(reader.GetOrdinal("PassMarks")),
                    SubjectType = reader["SubjectType"] as string ?? "Compulsory",
                    TheoryMaxMarks = reader["TheoryMax"] as decimal?,
                    PracticalMaxMarks = reader["PracticalMax"] as decimal?,
                    InternalMaxMarks = reader["InternalMax"] as decimal?,
                    ProjectMaxMarks = reader["ProjectMax"] as decimal?,
                    ExamDate = reader["ExamDate"] as DateTime?,
                    StartTime = reader["StartTime"] as TimeSpan?,
                    EndTime = reader["EndTime"] as TimeSpan?,
                    Duration = reader["DurationMins"] as int?,
                    ClassroomId = reader["ClassroomId"] as Guid?,
                    ClassroomName = reader["ClassroomName"] as string,
                    CentreName = reader["CentreName"] as string,
                    SequenceNo = reader["SequenceNo"] as int?,
                    InvigilatorId = reader["InvigilatorId"] as Guid?,
                    InvigilatorName = reader["InvigilatorName"] as string
                });
            }
            return list;
        }

        public async Task<(bool Success, string Message)> SaveScheduleWithResultAsync(Guid examId, Guid tenantId, string? actionBy, List<ExamSubjectScheduleViewModel> schedule)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Routine_Save", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@ActionBy", SqlDbType.NVarChar, 200).Value = (object?)actionBy ?? DBNull.Value;

            var table = new DataTable();
            table.Columns.Add("ExamSubjectId", typeof(Guid));
            table.Columns.Add("SubjectType", typeof(string));
            table.Columns.Add("TheoryMax", typeof(decimal));
            table.Columns.Add("PracticalMax", typeof(decimal));
            table.Columns.Add("InternalMax", typeof(decimal));
            table.Columns.Add("ProjectMax", typeof(decimal));
            table.Columns.Add("ExamDate", typeof(DateTime));
            table.Columns.Add("StartTime", typeof(TimeSpan));
            table.Columns.Add("EndTime", typeof(TimeSpan));
            table.Columns.Add("DurationMins", typeof(int));
            table.Columns.Add("ClassroomId", typeof(Guid));
            table.Columns.Add("CentreName", typeof(string));
            table.Columns.Add("InvigilatorId", typeof(Guid));
            table.Columns.Add("InvigilatorName", typeof(string));
            table.Columns.Add("SequenceNo", typeof(int));

            int seq = 1;
            foreach (var item in schedule)
            {
                table.Rows.Add(
                    item.ES_Id,
                    string.IsNullOrWhiteSpace(item.SubjectType) ? "Compulsory" : item.SubjectType,
                    (object?)item.TheoryMaxMarks ?? DBNull.Value,
                    (object?)item.PracticalMaxMarks ?? DBNull.Value,
                    (object?)item.InternalMaxMarks ?? DBNull.Value,
                    (object?)item.ProjectMaxMarks ?? DBNull.Value,
                    (object?)item.ExamDate?.Date ?? DBNull.Value,
                    (object?)item.StartTime ?? DBNull.Value,
                    (object?)item.EndTime ?? DBNull.Value,
                    (object?)item.Duration ?? DBNull.Value,
                    (object?)item.ClassroomId ?? DBNull.Value,
                    (object?)item.CentreName ?? DBNull.Value,
                    (object?)item.InvigilatorId ?? DBNull.Value,
                    (object?)item.InvigilatorName ?? DBNull.Value,
                    item.SequenceNo ?? seq++
                );
            }

            var tvp = cmd.Parameters.AddWithValue("@Rows", table);
            tvp.SqlDbType = SqlDbType.Structured;
            tvp.TypeName = "dbo.TVP_RoutineEntry";

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return (Convert.ToInt32(reader["Success"]) == 1, reader["Message"] as string ?? string.Empty);

            return (false, "No response returned from routine procedure.");
        }

        public async Task<bool> SaveScheduleAsync(Guid examId, Guid tenantId, List<ExamSubjectScheduleViewModel> schedule)
        {
            var res = await SaveScheduleWithResultAsync(examId, tenantId, null, schedule);
            return res.Success;
        }

        public async Task<(bool Success, string Message)> PublishRoutineAsync(Guid examId, Guid tenantId, string? actionBy)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Routine_Publish", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            cmd.Parameters.Add("@ActionBy", SqlDbType.NVarChar, 200).Value = (object?)actionBy ?? DBNull.Value;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return (Convert.ToInt32(reader["Success"]) == 1, reader["Message"] as string ?? string.Empty);
            return (false, "No response returned.");
        }

        public async Task<List<(Guid ExamSubjectId, Guid StaffId, string StaffName, string EmployeeCode)>> GetAssignedTeachersAsync(Guid examId)
        {
            var list = new List<(Guid, Guid, string, string)>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_TeacherAssign_GetByExam", conn);
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add((
                    reader.GetGuid(reader.GetOrdinal("ExamSubjectId")),
                    reader.GetGuid(reader.GetOrdinal("StaffId")),
                    reader["StaffName"] as string ?? string.Empty,
                    reader["ST_EmployeeCode"] as string ?? string.Empty
                ));
            }
            return list;
        }

        public async Task<(bool Success, string Message)> SaveTeacherAssignmentsAsync(Guid examId, Guid tenantId, List<(Guid ExamSubjectId, Guid StaffId)> assignments)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_TeacherAssign_Save", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;

            var table = new DataTable();
            table.Columns.Add("ExamSubjectId", typeof(Guid));
            table.Columns.Add("StaffId", typeof(Guid));
            foreach (var a in assignments)
                table.Rows.Add(a.ExamSubjectId, a.StaffId);

            var tvp = cmd.Parameters.AddWithValue("@Assignments", table);
            tvp.SqlDbType = SqlDbType.Structured;
            tvp.TypeName = "dbo.TVP_TeacherAssign";

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return (Convert.ToInt32(reader["Success"]) == 1, reader["Message"] as string ?? string.Empty);
            return (false, "No response returned.");
        }

        public async Task<List<(Guid StaffId, string StaffName, string StaffCode, string RoleType)>> GetStaffLookupAsync(Guid tenantId)
        {
            var list = new List<(Guid, string, string, string)>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Staff_GetLookup", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add((
                    reader.GetGuid(reader.GetOrdinal("StaffId")),
                    reader["StaffName"] as string ?? string.Empty,
                    reader["StaffCode"] as string ?? string.Empty,
                    reader["RoleType"] as string ?? "Staff"
                ));
            }
            return list;
        }

        public async Task<List<(Guid ClassroomId, string Name, int Capacity)>> GetClassroomsLookupAsync(Guid tenantId)
        {
            var list = new List<(Guid, string, int)>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Rooms_GetLookup", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add((
                    reader.GetGuid(reader.GetOrdinal("Value")),
                    reader["Text"] as string ?? string.Empty,
                    reader["Capacity"] is int c ? c : Convert.ToInt32(reader["Capacity"] ?? 0)
                ));
            }
            return list;
        }

        public async Task<List<(Guid ExamSubjectId, Guid StaffId, string StaffName, bool IsHead)>> GetInvigilatorsByExamAsync(Guid examId, Guid tenantId)
        {
            var list = new List<(Guid, Guid, string, bool)>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Invigilators_GetByExam", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add((
                    reader.GetGuid(reader.GetOrdinal("ExamSubjectId")),
                    reader.GetGuid(reader.GetOrdinal("StaffId")),
                    reader["StaffName"] as string ?? string.Empty,
                    reader["IsHead"] is bool b && b
                ));
            }
            return list;
        }

        public async Task<(bool Success, string Message)> SaveInvigilatorsAsync(Guid examId, Guid tenantId, List<(Guid ExamSubjectId, Guid StaffId, bool IsHead)> allocations)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Examination_Invigilators_Save", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;

            var table = new DataTable();
            table.Columns.Add("ExamSubjectId", typeof(Guid));
            table.Columns.Add("StaffId", typeof(Guid));
            table.Columns.Add("IsHead", typeof(bool));
            foreach (var item in allocations)
                table.Rows.Add(item.ExamSubjectId, item.StaffId, item.IsHead);

            var tvp = cmd.Parameters.AddWithValue("@Allocations", table);
            tvp.SqlDbType = SqlDbType.Structured;
            tvp.TypeName = "dbo.TVP_InvigilatorAlloc";

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return (Convert.ToInt32(reader["Success"]) == 1, reader["Message"] as string ?? string.Empty);
            return (false, "No response returned.");
        }
    }

    public class MarkDAL : IMarkDAL
    {
        private readonly DBHelper _dbHelper;

        public MarkDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<List<Mark>> GetByExamIdAsync(Guid examId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Marks_M", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "GetByExam";
            cmd.Parameters.Add("@ExamId", SqlDbType.UniqueIdentifier).Value = examId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            var items = new List<Mark>();
            while (await reader.ReadAsync())
            {
                items.Add(new Mark
                {
                    M_Id = reader.GetGuid(reader.GetOrdinal("M_Id")),
                    M_ExamSubjectId = reader.GetGuid(reader.GetOrdinal("M_ExamSubjectId")),
                    M_StudentId = reader.GetGuid(reader.GetOrdinal("M_StudentId")),
                    M_MarksObtained = reader.GetDecimal(reader.GetOrdinal("M_MarksObtained")),
                    M_Percentage = reader["M_Percentage"] as decimal?,
                    M_Remarks = reader["M_Remarks"] as string,
                    M_CreatedAt = reader.GetDateTime(reader.GetOrdinal("M_CreatedAt")),
                    M_UpdatedAt = reader.GetDateTime(reader.GetOrdinal("M_UpdatedAt")),
                    StudentName = reader["StudentName"] as string,
                    StudentCode = reader["StudentCode"] as string,
                    Grade = reader["Grade"] as string
                });
            }
            return items;
        }

        public async Task<bool> SaveMarksAsync(Guid examId, List<Mark> marks)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();

            foreach (var mark in marks)
            {
                using var cmd = _dbHelper.CreateCommand("USP_Marks_M", conn);
                cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "Upsert";
                cmd.Parameters.Add("@M_Id", SqlDbType.UniqueIdentifier).Value = mark.M_Id;
                cmd.Parameters.Add("@M_ExamSubjectId", SqlDbType.UniqueIdentifier).Value = mark.M_ExamSubjectId;
                cmd.Parameters.Add("@M_StudentId", SqlDbType.UniqueIdentifier).Value = mark.M_StudentId;
                cmd.Parameters.Add("@M_MarksObtained", SqlDbType.Decimal).Value = mark.M_MarksObtained;
                cmd.Parameters.Add("@M_Remarks", SqlDbType.NVarChar, -1).Value = (object)mark.M_Remarks ?? DBNull.Value;
                await cmd.ExecuteNonQueryAsync();
            }

            return true;
        }
    }

    public class ResultDAL : IResultDAL
    {
        private readonly DBHelper _dbHelper;

        public ResultDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<List<Result>> GetByExamIdAsync(Guid examId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Results_R", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "GetByExam";
            cmd.Parameters.Add("@R_ExamId", SqlDbType.UniqueIdentifier).Value = examId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            var items = new List<Result>();
            while (await reader.ReadAsync())
            {
                items.Add(new Result
                {
                    R_Id = reader.GetGuid(reader.GetOrdinal("R_Id")),
                    R_ExamId = reader.GetGuid(reader.GetOrdinal("R_ExamId")),
                    R_StudentId = reader.GetGuid(reader.GetOrdinal("R_StudentId")),
                    R_TotalMarks = reader.GetDecimal(reader.GetOrdinal("R_TotalMarks")),
                    R_MarksObtained = reader.GetDecimal(reader.GetOrdinal("R_MarksObtained")),
                    R_Percentage = reader.GetDecimal(reader.GetOrdinal("R_Percentage")),
                    R_Grade = reader["R_Grade"] as string,
                    R_ResultStatus = reader["R_ResultStatus"] as string,
                    R_Remarks = reader["R_Remarks"] as string,
                    R_PublishedAt = reader["R_PublishedAt"] as DateTime?,
                    R_CreatedAt = reader.GetDateTime(reader.GetOrdinal("R_CreatedAt")),
                    R_UpdatedAt = reader.GetDateTime(reader.GetOrdinal("R_UpdatedAt")),
                    StudentName = reader["StudentName"] as string,
                    StudentCode = reader["StudentCode"] as string
                });
            }
            return items;
        }

        public async Task<bool> PublishResultsAsync(Guid examId, List<Result> results)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();

            using var deleteCmd = _dbHelper.CreateCommand("USP_Results_R", conn);
            deleteCmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "DeleteByExam";
            deleteCmd.Parameters.Add("@R_ExamId", SqlDbType.UniqueIdentifier).Value = examId;
            await deleteCmd.ExecuteNonQueryAsync();

            foreach (var result in results)
            {
                using var cmd = _dbHelper.CreateCommand("USP_Results_R", conn);
                cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "Insert";
                cmd.Parameters.Add("@R_Id", SqlDbType.UniqueIdentifier).Value = result.R_Id;
                cmd.Parameters.Add("@R_ExamId", SqlDbType.UniqueIdentifier).Value = examId;
                cmd.Parameters.Add("@R_StudentId", SqlDbType.UniqueIdentifier).Value = result.R_StudentId;
                cmd.Parameters.Add("@R_TotalMarks", SqlDbType.Decimal).Value = result.R_TotalMarks;
                cmd.Parameters.Add("@R_MarksObtained", SqlDbType.Decimal).Value = result.R_MarksObtained;
                cmd.Parameters.Add("@R_Percentage", SqlDbType.Decimal).Value = result.R_Percentage;
                cmd.Parameters.Add("@R_Grade", SqlDbType.NVarChar, 20).Value = (object)result.R_Grade ?? DBNull.Value;
                cmd.Parameters.Add("@R_ResultStatus", SqlDbType.NVarChar, 30).Value = result.R_ResultStatus;
                cmd.Parameters.Add("@R_Remarks", SqlDbType.NVarChar, -1).Value = (object)result.R_Remarks ?? DBNull.Value;
                await cmd.ExecuteNonQueryAsync();
            }

            return true;
        }
    }
}
