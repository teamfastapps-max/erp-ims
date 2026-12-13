using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Text.Json;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.DAL.Interfaces;
using IMS.Models.Academic;

namespace IMS.DAL.Repositories
{
    public class AdmissionWindowDAL : IAdmissionWindowDAL
    {
        private readonly DBHelper _dbHelper;
        public AdmissionWindowDAL(DBHelper dbHelper) { _dbHelper = dbHelper; }

        public async Task<List<AdmissionWindow>> GetAllAsync(Guid tenantId, Guid? academicYearId = null, string? admissionType = null)
        {
            var list = new List<AdmissionWindow>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(@"
SELECT
    w.*,
    ay.AY_Name AS AcademicYearName,
    ay.AY_StartDate AS SessionStartDate,
    ay.AY_EndDate AS SessionEndDate,
    (SELECT COUNT(1) FROM dbo.AdmissionApplications_AA a WHERE a.AA_AdmissionWindowId = w.AW_Id AND ISNULL(a.AA_IsDraft, 0) = 0) AS LinkedAdmissionsCount
FROM dbo.AdmissionWindows_AW w
INNER JOIN dbo.AcademicYears_AY ay ON w.AW_AcademicYearId = ay.AY_Id
WHERE w.AW_TenantId = @TenantId
  AND w.AW_DeletedAt IS NULL
  AND (@YearId IS NULL OR w.AW_AcademicYearId = @YearId)
  AND (@Type IS NULL OR w.AW_AdmissionType = UPPER(@Type))
ORDER BY ay.AY_StartDate DESC, w.AW_AdmissionType, w.AW_StartDate;", conn);

            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@YearId", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;
            cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 20).Value = string.IsNullOrWhiteSpace(admissionType) ? DBNull.Value : admissionType.Trim();

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(MapWindow(r));
            return list;
        }

        public async Task<AdmissionWindow?> GetByIdAsync(Guid id, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(@"
SELECT
    w.*,
    ay.AY_Name AS AcademicYearName,
    ay.AY_StartDate AS SessionStartDate,
    ay.AY_EndDate AS SessionEndDate,
    (SELECT COUNT(1) FROM dbo.AdmissionApplications_AA a WHERE a.AA_AdmissionWindowId = w.AW_Id AND ISNULL(a.AA_IsDraft, 0) = 0) AS LinkedAdmissionsCount
FROM dbo.AdmissionWindows_AW w
INNER JOIN dbo.AcademicYears_AY ay ON w.AW_AcademicYearId = ay.AY_Id
WHERE w.AW_Id = @Id AND w.AW_TenantId = @TenantId AND w.AW_DeletedAt IS NULL;", conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? MapWindow(r) : null;
        }

        public async Task<AdmissionWindow?> FindOverlapAsync(
            Guid tenantId, Guid academicYearId, string admissionType, DateTime startDate, DateTime endDate, Guid? excludeId = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionWindows_CheckOverlap", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AcademicYearId", SqlDbType.UniqueIdentifier).Value = academicYearId;
            cmd.Parameters.Add("@AdmissionType", SqlDbType.NVarChar, 20).Value = admissionType;
            cmd.Parameters.Add("@StartDate", SqlDbType.Date).Value = startDate.Date;
            cmd.Parameters.Add("@EndDate", SqlDbType.Date).Value = endDate.Date;
            cmd.Parameters.Add("@ExcludeId", SqlDbType.UniqueIdentifier).Value = (object?)excludeId ?? DBNull.Value;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;
            return new AdmissionWindow
            {
                AW_Id = r.GetGuid(r.GetOrdinal("AW_Id")),
                AW_WindowName = r["AW_WindowName"] as string ?? "Window",
                AW_StartDate = Convert.ToDateTime(r["AW_StartDate"]),
                AW_EndDate = Convert.ToDateTime(r["AW_EndDate"]),
                AW_IsActive = Convert.ToBoolean(r["AW_IsActive"]),
                AW_IsPaused = Convert.ToBoolean(r["AW_IsPaused"])
            };
        }

        public async Task<(DateTime? StartDate, DateTime? EndDate, string Name, bool IsActive)?> GetAcademicSessionBoundsAsync(Guid academicYearId, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(
                "SELECT TOP 1 AY_StartDate, AY_EndDate, AY_Name, ISNULL(AY_IsActive, 1) AS IsActive FROM dbo.AcademicYears_AY WHERE AY_Id = @Id AND (@TenantId = '00000000-0000-0000-0000-000000000000' OR AY_TenantId = @TenantId);",
                conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = academicYearId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;
            return (
                r["AY_StartDate"] != DBNull.Value ? Convert.ToDateTime(r["AY_StartDate"]) : null,
                r["AY_EndDate"] != DBNull.Value ? Convert.ToDateTime(r["AY_EndDate"]) : null,
                r["AY_Name"] as string ?? "-",
                Convert.ToBoolean(r["IsActive"])
            );
        }

        public async Task<Guid?> GetCurrentAcademicSessionIdAsync(Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(
                "SELECT TOP 1 AY_Id FROM dbo.AcademicYears_AY WHERE AY_TenantId = @TenantId AND ISNULL(AY_IsActive, 1) = 1 ORDER BY ISNULL(AY_IsCurrent, 0) DESC, AY_StartDate DESC;",
                conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && res != DBNull.Value ? (Guid)res : null;
        }

        public async Task<Guid> CreateAsync(AdmissionWindow entity)
        {
            entity.AW_Id = entity.AW_Id == Guid.Empty ? Guid.NewGuid() : entity.AW_Id;
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(@"
INSERT INTO dbo.AdmissionWindows_AW
    (AW_Id, AW_TenantId, AW_AcademicYearId, AW_AdmissionType, AW_WindowName, AW_StartDate, AW_EndDate, AW_IsActive, AW_IsPaused, AW_ClosedMessage, AW_CreatedBy, AW_UpdatedBy, AW_CreatedAt, AW_UpdatedAt)
VALUES
    (@Id, @TenantId, @YearId, @Type, @Name, @Start, @End, @IsActive, @IsPaused, @Msg, @CreatedBy, @UpdatedBy, SYSUTCDATETIME(), SYSUTCDATETIME());", conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = entity.AW_Id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = entity.AW_TenantId;
            cmd.Parameters.Add("@YearId", SqlDbType.UniqueIdentifier).Value = entity.AW_AcademicYearId;
            cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 20).Value = entity.AW_AdmissionType;
            cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 120).Value = entity.AW_WindowName;
            cmd.Parameters.Add("@Start", SqlDbType.Date).Value = entity.AW_StartDate.Date;
            cmd.Parameters.Add("@End", SqlDbType.Date).Value = entity.AW_EndDate.Date;
            cmd.Parameters.Add("@IsActive", SqlDbType.Bit).Value = entity.AW_IsActive;
            cmd.Parameters.Add("@IsPaused", SqlDbType.Bit).Value = entity.AW_IsPaused;
            cmd.Parameters.Add("@Msg", SqlDbType.NVarChar, 500).Value = (object?)entity.AW_ClosedMessage ?? DBNull.Value;
            cmd.Parameters.Add("@CreatedBy", SqlDbType.UniqueIdentifier).Value = (object?)entity.AW_CreatedBy ?? DBNull.Value;
            cmd.Parameters.Add("@UpdatedBy", SqlDbType.UniqueIdentifier).Value = (object?)entity.AW_UpdatedBy ?? DBNull.Value;
            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
            return entity.AW_Id;
        }

        public async Task<bool> UpdateAsync(AdmissionWindow entity)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(@"
UPDATE dbo.AdmissionWindows_AW
SET AW_AcademicYearId = @YearId,
    AW_AdmissionType  = @Type,
    AW_WindowName     = @Name,
    AW_StartDate      = @Start,
    AW_EndDate        = @End,
    AW_IsActive       = @IsActive,
    AW_IsPaused       = @IsPaused,
    AW_ClosedMessage  = @Msg,
    AW_UpdatedBy      = @UpdatedBy,
    AW_UpdatedAt      = SYSUTCDATETIME()
WHERE AW_Id = @Id AND AW_TenantId = @TenantId AND AW_DeletedAt IS NULL;", conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = entity.AW_Id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = entity.AW_TenantId;
            cmd.Parameters.Add("@YearId", SqlDbType.UniqueIdentifier).Value = entity.AW_AcademicYearId;
            cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 20).Value = entity.AW_AdmissionType;
            cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 120).Value = entity.AW_WindowName;
            cmd.Parameters.Add("@Start", SqlDbType.Date).Value = entity.AW_StartDate.Date;
            cmd.Parameters.Add("@End", SqlDbType.Date).Value = entity.AW_EndDate.Date;
            cmd.Parameters.Add("@IsActive", SqlDbType.Bit).Value = entity.AW_IsActive;
            cmd.Parameters.Add("@IsPaused", SqlDbType.Bit).Value = entity.AW_IsPaused;
            cmd.Parameters.Add("@Msg", SqlDbType.NVarChar, 500).Value = (object?)entity.AW_ClosedMessage ?? DBNull.Value;
            cmd.Parameters.Add("@UpdatedBy", SqlDbType.UniqueIdentifier).Value = (object?)entity.AW_UpdatedBy ?? DBNull.Value;
            await conn.OpenAsync();
            return await cmd.ExecuteNonQueryAsync() > 0;
        }

        public async Task<bool> SoftDeleteAsync(Guid id, Guid tenantId, Guid? updatedBy)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(
                "UPDATE dbo.AdmissionWindows_AW SET AW_DeletedAt = SYSUTCDATETIME(), AW_IsActive = 0, AW_UpdatedBy = @U, AW_UpdatedAt = SYSUTCDATETIME() WHERE AW_Id = @Id AND AW_TenantId = @T AND AW_DeletedAt IS NULL;",
                conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@U", SqlDbType.UniqueIdentifier).Value = (object?)updatedBy ?? DBNull.Value;
            await conn.OpenAsync();
            return await cmd.ExecuteNonQueryAsync() > 0;
        }

        public async Task<bool> SetPausedAsync(Guid id, Guid tenantId, bool isPaused, Guid? updatedBy)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(
                "UPDATE dbo.AdmissionWindows_AW SET AW_IsPaused = @P, AW_UpdatedBy = @U, AW_UpdatedAt = SYSUTCDATETIME() WHERE AW_Id = @Id AND AW_TenantId = @T AND AW_DeletedAt IS NULL;",
                conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@P", SqlDbType.Bit).Value = isPaused;
            cmd.Parameters.Add("@U", SqlDbType.UniqueIdentifier).Value = (object?)updatedBy ?? DBNull.Value;
            await conn.OpenAsync();
            return await cmd.ExecuteNonQueryAsync() > 0;
        }

        public async Task<bool> SetActiveAsync(Guid id, Guid tenantId, bool isActive, Guid? updatedBy)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(
                "UPDATE dbo.AdmissionWindows_AW SET AW_IsActive = @A, AW_UpdatedBy = @U, AW_UpdatedAt = SYSUTCDATETIME() WHERE AW_Id = @Id AND AW_TenantId = @T AND AW_DeletedAt IS NULL;",
                conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@A", SqlDbType.Bit).Value = isActive;
            cmd.Parameters.Add("@U", SqlDbType.UniqueIdentifier).Value = (object?)updatedBy ?? DBNull.Value;
            await conn.OpenAsync();
            return await cmd.ExecuteNonQueryAsync() > 0;
        }

        public async Task<int> CopyFromSessionAsync(Guid tenantId, Guid sourceYearId, Guid targetYearId, Guid? userId)
        {
            var sourceWindows = await GetAllAsync(tenantId, sourceYearId, null);
            if (sourceWindows.Count == 0) return 0;

            var targetBounds = await GetAcademicSessionBoundsAsync(targetYearId, tenantId);
            var srcBounds = await GetAcademicSessionBoundsAsync(sourceYearId, tenantId);
            int yearShift = 0;
            if (targetBounds?.StartDate != null && srcBounds?.StartDate != null)
                yearShift = targetBounds.Value.StartDate.Value.Year - srcBounds.Value.StartDate.Value.Year;

            int copied = 0;
            foreach (var src in sourceWindows)
            {
                var newStart = src.AW_StartDate.AddYears(yearShift);
                var newEnd = src.AW_EndDate.AddYears(yearShift);
                var overlap = await FindOverlapAsync(tenantId, targetYearId, src.AW_AdmissionType, newStart, newEnd, null);
                if (overlap != null) continue;

                await CreateAsync(new AdmissionWindow
                {
                    AW_Id = Guid.NewGuid(),
                    AW_TenantId = tenantId,
                    AW_AcademicYearId = targetYearId,
                    AW_AdmissionType = src.AW_AdmissionType,
                    AW_WindowName = src.AW_WindowName,
                    AW_StartDate = newStart,
                    AW_EndDate = newEnd,
                    AW_IsActive = src.AW_IsActive,
                    AW_IsPaused = false,
                    AW_ClosedMessage = src.AW_ClosedMessage,
                    AW_CreatedBy = userId,
                    AW_UpdatedBy = userId
                });
                copied++;
            }
            return copied;
        }

        public async Task<AdmissionWindowPolicySettings> GetPolicySettingsAsync(Guid tenantId)
        {
            var settings = new AdmissionWindowPolicySettings();
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(
                "SELECT OS_SettingKey, OS_SettingValue FROM dbo.OrganizationSettings_OS WHERE OS_TenantId = @T AND OS_SettingKey IN (N'ADMISSION_WINDOW_TIMEZONE', N'ADMISSION_ADMIN_OVERRIDE_ENABLED', N'ADMISSION_DRAFT_GRACE_DAYS');",
                conn);
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var key = r["OS_SettingKey"] as string ?? "";
                var raw = r["OS_SettingValue"] as string ?? "";
                var val = UnwrapJsonValue(raw);
                if (key == "ADMISSION_WINDOW_TIMEZONE" && !string.IsNullOrWhiteSpace(val))
                    settings.TimeZoneId = val;
                else if (key == "ADMISSION_ADMIN_OVERRIDE_ENABLED" && bool.TryParse(val, out var ov))
                    settings.AdminOverrideEnabled = ov;
                else if (key == "ADMISSION_DRAFT_GRACE_DAYS" && int.TryParse(val, out var gd))
                    settings.DraftGraceDays = Math.Max(0, gd);
            }
            return settings;
        }

        public async Task SavePolicySettingsAsync(Guid tenantId, AdmissionWindowPolicySettings settings)
        {
            var pairs = new Dictionary<string, string>
            {
                ["ADMISSION_WINDOW_TIMEZONE"] = JsonSerializer.Serialize(new { value = string.IsNullOrWhiteSpace(settings.TimeZoneId) ? "Asia/Kolkata" : settings.TimeZoneId.Trim() }),
                ["ADMISSION_ADMIN_OVERRIDE_ENABLED"] = JsonSerializer.Serialize(new { value = settings.AdminOverrideEnabled }),
                ["ADMISSION_DRAFT_GRACE_DAYS"] = JsonSerializer.Serialize(new { value = Math.Max(0, settings.DraftGraceDays) })
            };

            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            foreach (var kv in pairs)
            {
                using var cmd = new SqlCommand(@"
IF EXISTS (SELECT 1 FROM dbo.OrganizationSettings_OS WHERE OS_TenantId = @T AND OS_SettingKey = @K)
    UPDATE dbo.OrganizationSettings_OS SET OS_SettingValue = @V, OS_UpdatedAt = SYSUTCDATETIME() WHERE OS_TenantId = @T AND OS_SettingKey = @K;
ELSE
    INSERT INTO dbo.OrganizationSettings_OS (OS_Id, OS_TenantId, OS_SettingKey, OS_SettingValue, OS_CreatedAt, OS_UpdatedAt) VALUES (NEWID(), @T, @K, @V, SYSUTCDATETIME(), SYSUTCDATETIME());", conn);
                cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                cmd.Parameters.Add("@K", SqlDbType.NVarChar, 100).Value = kv.Key;
                cmd.Parameters.Add("@V", SqlDbType.NVarChar, -1).Value = kv.Value;
                await cmd.ExecuteNonQueryAsync();
            }
        }

        public async Task<Guid> InsertOverrideLogAsync(AdmissionWindowOverrideLog log)
        {
            log.AWO_Id = log.AWO_Id == Guid.Empty ? Guid.NewGuid() : log.AWO_Id;
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(@"
INSERT INTO dbo.AdmissionWindowOverrides_AWO
    (AWO_Id, AWO_TenantId, AWO_AcademicYearId, AWO_WindowId, AWO_AdmissionType, AWO_ApplicationId, AWO_EnrollmentId, AWO_StudentId, AWO_ApplicantName, AWO_ActionSource, AWO_OverrideReason, AWO_OverriddenBy, AWO_OverriddenByName, AWO_OverriddenAtUtc, AWO_TimeZoneId)
VALUES
    (@Id, @TenantId, @YearId, @WinId, @Type, @AppId, @EnrId, @StuId, @AppName, @Source, @Reason, @By, @ByName, @AtUtc, @Tz);", conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = log.AWO_Id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = log.AWO_TenantId;
            cmd.Parameters.Add("@YearId", SqlDbType.UniqueIdentifier).Value = log.AWO_AcademicYearId;
            cmd.Parameters.Add("@WinId", SqlDbType.UniqueIdentifier).Value = (object?)log.AWO_WindowId ?? DBNull.Value;
            cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 20).Value = log.AWO_AdmissionType;
            cmd.Parameters.Add("@AppId", SqlDbType.UniqueIdentifier).Value = (object?)log.AWO_ApplicationId ?? DBNull.Value;
            cmd.Parameters.Add("@EnrId", SqlDbType.UniqueIdentifier).Value = (object?)log.AWO_EnrollmentId ?? DBNull.Value;
            cmd.Parameters.Add("@StuId", SqlDbType.UniqueIdentifier).Value = (object?)log.AWO_StudentId ?? DBNull.Value;
            cmd.Parameters.Add("@AppName", SqlDbType.NVarChar, 200).Value = (object?)log.AWO_ApplicantName ?? DBNull.Value;
            cmd.Parameters.Add("@Source", SqlDbType.NVarChar, 100).Value = log.AWO_ActionSource;
            cmd.Parameters.Add("@Reason", SqlDbType.NVarChar, 500).Value = log.AWO_OverrideReason;
            cmd.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = (object?)log.AWO_OverriddenBy ?? DBNull.Value;
            cmd.Parameters.Add("@ByName", SqlDbType.NVarChar, 150).Value = (object?)log.AWO_OverriddenByName ?? DBNull.Value;
            cmd.Parameters.Add("@AtUtc", SqlDbType.DateTime2).Value = log.AWO_OverriddenAtUtc;
            cmd.Parameters.Add("@Tz", SqlDbType.NVarChar, 80).Value = log.AWO_TimeZoneId;
            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
            return log.AWO_Id;
        }

        public async Task<List<AdmissionWindowOverrideLog>> GetOverrideLogsAsync(
            Guid tenantId, Guid? academicYearId = null, string? admissionType = null, DateTime? fromUtc = null, DateTime? toUtc = null)
        {
            var list = new List<AdmissionWindowOverrideLog>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(@"
SELECT
    l.*,
    ay.AY_Name AS AcademicYearName,
    aa.AA_ApplicationNumber AS ApplicationNumber,
    w.AW_WindowName AS WindowName
FROM dbo.AdmissionWindowOverrides_AWO l
LEFT JOIN dbo.AcademicYears_AY ay ON l.AWO_AcademicYearId = ay.AY_Id
LEFT JOIN dbo.AdmissionApplications_AA aa ON l.AWO_ApplicationId = aa.AA_Id
LEFT JOIN dbo.AdmissionWindows_AW w ON l.AWO_WindowId = w.AW_Id
WHERE l.AWO_TenantId = @T
  AND (@Y IS NULL OR l.AWO_AcademicYearId = @Y)
  AND (@Type IS NULL OR l.AWO_AdmissionType = UPPER(@Type))
  AND (@From IS NULL OR l.AWO_OverriddenAtUtc >= @From)
  AND (@To IS NULL OR l.AWO_OverriddenAtUtc <= @To)
ORDER BY l.AWO_OverriddenAtUtc DESC;", conn);
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Y", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;
            cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 20).Value = string.IsNullOrWhiteSpace(admissionType) ? DBNull.Value : admissionType.Trim();
            cmd.Parameters.Add("@From", SqlDbType.DateTime2).Value = (object?)fromUtc ?? DBNull.Value;
            cmd.Parameters.Add("@To", SqlDbType.DateTime2).Value = (object?)toUtc ?? DBNull.Value;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new AdmissionWindowOverrideLog
                {
                    AWO_Id = r.GetGuid(r.GetOrdinal("AWO_Id")),
                    AWO_TenantId = r.GetGuid(r.GetOrdinal("AWO_TenantId")),
                    AWO_AcademicYearId = r.GetGuid(r.GetOrdinal("AWO_AcademicYearId")),
                    AWO_WindowId = r["AWO_WindowId"] as Guid?,
                    AWO_AdmissionType = r["AWO_AdmissionType"] as string ?? "NEW",
                    AWO_ApplicationId = r["AWO_ApplicationId"] as Guid?,
                    AWO_EnrollmentId = r["AWO_EnrollmentId"] as Guid?,
                    AWO_StudentId = r["AWO_StudentId"] as Guid?,
                    AWO_ApplicantName = r["AWO_ApplicantName"] as string,
                    AWO_ActionSource = r["AWO_ActionSource"] as string ?? "",
                    AWO_OverrideReason = r["AWO_OverrideReason"] as string ?? "",
                    AWO_OverriddenBy = r["AWO_OverriddenBy"] as Guid?,
                    AWO_OverriddenByName = r["AWO_OverriddenByName"] as string,
                    AWO_OverriddenAtUtc = Convert.ToDateTime(r["AWO_OverriddenAtUtc"]),
                    AWO_TimeZoneId = r["AWO_TimeZoneId"] as string ?? "Asia/Kolkata",
                    AcademicYearName = r["AcademicYearName"] as string ?? "-",
                    ApplicationNumber = r["ApplicationNumber"] as string,
                    WindowName = r["WindowName"] as string
                });
            }
            return list;
        }

        public async Task LinkApplicationWindowAsync(
            Guid applicationId, Guid? windowId, bool overrideUsed, string? reason, Guid? overrideBy, DateTime? overrideAtUtc)
        {
            if (!windowId.HasValue) return;
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(@"
UPDATE dbo.AdmissionApplications_AA
SET AA_AdmissionWindowId = COALESCE(@WinId, AA_AdmissionWindowId),
    AA_UpdatedAt         = SYSUTCDATETIME()
WHERE AA_Id = @AppId;", conn);
            cmd.Parameters.Add("@AppId", SqlDbType.UniqueIdentifier).Value = applicationId;
            cmd.Parameters.Add("@WinId", SqlDbType.UniqueIdentifier).Value = windowId.Value;
            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
        }

        public Task LinkEnrollmentWindowAsync(Guid enrollmentId, Guid? windowId, bool overrideUsed, string? reason)
            => Task.CompletedTask;

        public async Task<bool> CheckExistingStudentIdentityAsync(
            Guid tenantId, string? firstName, string? lastName, DateTime? dob, string? phone, string? aadhaarNumber)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(@"
SELECT TOP 1 1
FROM dbo.Students_S
WHERE S_TenantId = @T
  AND ISNULL(S_IsDeleted, 0) = 0
  AND (
      (@Phone IS NOT NULL AND LTRIM(RTRIM(ISNULL(S_Phone, ''))) = @Phone)
      OR (
          @First IS NOT NULL AND @Last IS NOT NULL AND @Dob IS NOT NULL
          AND LOWER(LTRIM(RTRIM(S_FirstName))) = LOWER(@First)
          AND LOWER(LTRIM(RTRIM(S_LastName))) = LOWER(@Last)
          AND S_DateOfBirth = @Dob
      )
  );", conn);
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Phone", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(phone) ? DBNull.Value : phone.Trim();
            cmd.Parameters.Add("@First", SqlDbType.NVarChar, 100).Value = string.IsNullOrWhiteSpace(firstName) ? DBNull.Value : firstName.Trim();
            cmd.Parameters.Add("@Last", SqlDbType.NVarChar, 100).Value = string.IsNullOrWhiteSpace(lastName) ? DBNull.Value : lastName.Trim();
            cmd.Parameters.Add("@Dob", SqlDbType.Date).Value = (object?)dob?.Date ?? DBNull.Value;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && res != DBNull.Value;
        }

        private static string? UnwrapJsonValue(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            try
            {
                using var doc = JsonDocument.Parse(raw);
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("value", out var v))
                    return v.ToString();
                return doc.RootElement.ToString();
            }
            catch
            {
                return raw.Trim();
            }
        }

        private static AdmissionWindow MapWindow(SqlDataReader r) => new()
        {
            AW_Id = r.GetGuid(r.GetOrdinal("AW_Id")),
            AW_TenantId = r.GetGuid(r.GetOrdinal("AW_TenantId")),
            AW_AcademicYearId = r.GetGuid(r.GetOrdinal("AW_AcademicYearId")),
            AW_AdmissionType = r["AW_AdmissionType"] as string ?? "NEW",
            AW_WindowName = r["AW_WindowName"] as string ?? "Regular Window",
            AW_StartDate = Convert.ToDateTime(r["AW_StartDate"]),
            AW_EndDate = Convert.ToDateTime(r["AW_EndDate"]),
            AW_IsActive = Convert.ToBoolean(r["AW_IsActive"]),
            AW_IsPaused = Convert.ToBoolean(r["AW_IsPaused"]),
            AW_ClosedMessage = r["AW_ClosedMessage"] as string,
            AW_CreatedBy = r["AW_CreatedBy"] as Guid?,
            AW_UpdatedBy = r["AW_UpdatedBy"] as Guid?,
            AW_CreatedAt = Convert.ToDateTime(r["AW_CreatedAt"]),
            AW_UpdatedAt = Convert.ToDateTime(r["AW_UpdatedAt"]),
            AW_DeletedAt = r["AW_DeletedAt"] as DateTime?,
            AcademicYearName = r["AcademicYearName"] as string ?? "-",
            SessionStartDate = r["SessionStartDate"] as DateTime?,
            SessionEndDate = r["SessionEndDate"] as DateTime?,
            LinkedAdmissionsCount = HasCol(r, "LinkedAdmissionsCount") && r["LinkedAdmissionsCount"] != DBNull.Value
                ? Convert.ToInt32(r["LinkedAdmissionsCount"])
                : 0
        };

        private static bool HasCol(SqlDataReader r, string name)
        {
            for (int i = 0; i < r.FieldCount; i++)
                if (string.Equals(r.GetName(i), name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
