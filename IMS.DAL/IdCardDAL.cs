using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.DAL.Interfaces;
using IMS.Helpers.Constants;
using IMS.Models.IdCard;

namespace IMS.DAL
{
    public class IdCardDAL : IIdCardDAL
    {
        private readonly DBHelper _dbHelper;
        private const string FallbackVerifyKey = "VMHS-IMS-IDCARD-VERIFY-SECRET-2026-K7M9P2X";

        public IdCardDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<IdCardSchoolProfile> GetSchoolProfileAsync(Guid tenantId)
        {
            var profile = new IdCardSchoolProfile { TenantId = tenantId };
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
SELECT TOP 1 O_Name, O_LegalName, O_Email, O_Phone, O_Website, O_LogoUrl
FROM dbo.Organizations_O
WHERE O_Id = @TenantId AND O_DeletedAt IS NULL;

SELECT TOP 1 B_Name, B_Phone, B_Email,
       LTRIM(RTRIM(CONCAT(
           COALESCE(B_AddressLine1, N''),
           CASE WHEN NULLIF(B_AddressLine2, N'') IS NOT NULL THEN N', ' + B_AddressLine2 ELSE N'' END,
           CASE WHEN NULLIF(B_City, N'') IS NOT NULL THEN N', ' + B_City ELSE N'' END,
           CASE WHEN NULLIF(B_State, N'') IS NOT NULL THEN N', ' + B_State ELSE N'' END,
           CASE WHEN NULLIF(B_PostalCode, N'') IS NOT NULL THEN N' - ' + B_PostalCode ELSE N'' END
       ))) AS FullAddress
FROM dbo.Branches_B
WHERE B_TenantId = @TenantId AND B_DeletedAt IS NULL
ORDER BY CASE WHEN B_Status = 'active' THEN 0 ELSE 1 END, B_CreatedAt ASC;

SELECT OS_SettingKey, OS_SettingValue
FROM dbo.OrganizationSettings_OS
WHERE OS_TenantId = @TenantId
  AND OS_SettingKey IN (N'IDCARD_SCHOOL_MOTTO', N'IDCARD_SCHOOL_SIGNATURE_URL', N'IDCARD_SCHOOL_LOGO_URL');";
                cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

                using var r = await cmd.ExecuteReaderAsync();
                if (await r.ReadAsync())
                {
                    profile.SchoolName = r["O_Name"]?.ToString() ?? profile.SchoolName;
                    profile.Email = r["O_Email"] as string;
                    profile.Phone = r["O_Phone"] as string;
                    profile.Website = r["O_Website"] as string;
                    profile.LogoUrl = r["O_LogoUrl"] as string;
                }

                if (await r.NextResultAsync() && await r.ReadAsync())
                {
                    profile.BranchName = r["B_Name"] as string;
                    if (string.IsNullOrWhiteSpace(profile.Phone)) profile.Phone = r["B_Phone"] as string;
                    if (string.IsNullOrWhiteSpace(profile.Email)) profile.Email = r["B_Email"] as string;
                    profile.Address = r["FullAddress"] as string;
                }

                if (await r.NextResultAsync())
                {
                    while (await r.ReadAsync())
                    {
                        var key = r["OS_SettingKey"]?.ToString();
                        var val = ExtractJsonStringValue(r["OS_SettingValue"]?.ToString());
                        if (string.IsNullOrWhiteSpace(val)) continue;
                        if (key == "IDCARD_SCHOOL_MOTTO") profile.Motto = val;
                        else if (key == "IDCARD_SCHOOL_SIGNATURE_URL") profile.SignatureUrl = val;
                        else if (key == "IDCARD_SCHOOL_LOGO_URL" && string.IsNullOrWhiteSpace(profile.LogoUrl)) profile.LogoUrl = val;
                    }
                }
            }

            return profile;
        }

        public async Task<(bool StudentPortalEnabled, string VerifyHmacKey)> GetSettingsAsync(Guid tenantId)
        {
            bool portalEnabled = true;
            string verifyKey = FallbackVerifyKey;

            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT OS_SettingKey, OS_SettingValue
FROM dbo.OrganizationSettings_OS
WHERE OS_TenantId = @TenantId
  AND OS_SettingKey IN (N'IDCARD_STUDENT_PORTAL_ENABLED', N'IDCARD_VERIFY_HMAC_KEY');";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var k = r["OS_SettingKey"]?.ToString();
                var raw = r["OS_SettingValue"]?.ToString();
                if (k == "IDCARD_STUDENT_PORTAL_ENABLED")
                    portalEnabled = ExtractJsonBoolValue(raw, true);
                else if (k == "IDCARD_VERIFY_HMAC_KEY")
                {
                    var v = ExtractJsonStringValue(raw);
                    if (!string.IsNullOrWhiteSpace(v)) verifyKey = v;
                }
            }

            return (portalEnabled, verifyKey);
        }

        public async Task SaveSettingAsync(Guid tenantId, string settingKey, string jsonValue)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
MERGE dbo.OrganizationSettings_OS AS target
USING (SELECT @TenantId AS TenantId, @Key AS SettingKey, @Val AS SettingValue) AS src
ON target.OS_TenantId = src.TenantId AND target.OS_SettingKey = src.SettingKey
WHEN MATCHED THEN
    UPDATE SET OS_SettingValue = src.SettingValue, OS_UpdatedAt = SYSUTCDATETIME()
WHEN NOT MATCHED THEN
    INSERT (OS_Id, OS_TenantId, OS_SettingKey, OS_SettingValue, OS_CreatedAt, OS_UpdatedAt)
    VALUES (NEWID(), src.TenantId, src.SettingKey, src.SettingValue, SYSUTCDATETIME(), SYSUTCDATETIME());";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Key", SqlDbType.NVarChar, 100).Value = settingKey;
            cmd.Parameters.Add("@Val", SqlDbType.NVarChar, -1).Value = jsonValue;

            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task<List<IdCardTemplate>> GetTemplatesAsync(Guid tenantId, string? cardType = null, bool activeOnly = false)
        {
            var list = new List<IdCardTemplate>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT ICT_Id, ICT_TenantId, ICT_Name, ICT_CardType, ICT_Orientation, ICT_WidthMm, ICT_HeightMm,
       ICT_FrontLayoutJson, ICT_BackLayoutJson, ICT_FrontBgUrl, ICT_BackBgUrl, ICT_LogoUrl, ICT_SignatureUrl,
       ICT_IsDefault, ICT_IsActive, ICT_CreatedBy, ICT_UpdatedBy, ICT_CreatedAt, ICT_UpdatedAt
FROM dbo.IdCardTemplates_ICT
WHERE ICT_TenantId = @TenantId
  AND ICT_DeletedAt IS NULL
  AND (@CardType IS NULL OR ICT_CardType = UPPER(@CardType))
  AND (@ActiveOnly = 0 OR ICT_IsActive = 1)
ORDER BY ICT_CardType ASC, ICT_IsDefault DESC, ICT_UpdatedAt DESC;";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@CardType", SqlDbType.NVarChar, 20).Value = string.IsNullOrWhiteSpace(cardType) ? DBNull.Value : cardType.Trim().ToUpperInvariant();
            cmd.Parameters.Add("@ActiveOnly", SqlDbType.Bit).Value = activeOnly;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(MapTemplate(r));
            return list;
        }

        public async Task<IdCardTemplate?> GetTemplateByIdAsync(Guid tenantId, Guid templateId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 1 ICT_Id, ICT_TenantId, ICT_Name, ICT_CardType, ICT_Orientation, ICT_WidthMm, ICT_HeightMm,
       ICT_FrontLayoutJson, ICT_BackLayoutJson, ICT_FrontBgUrl, ICT_BackBgUrl, ICT_LogoUrl, ICT_SignatureUrl,
       ICT_IsDefault, ICT_IsActive, ICT_CreatedBy, ICT_UpdatedBy, ICT_CreatedAt, ICT_UpdatedAt
FROM dbo.IdCardTemplates_ICT
WHERE ICT_TenantId = @TenantId AND ICT_Id = @Id AND ICT_DeletedAt IS NULL;";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = templateId;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? MapTemplate(r) : null;
        }

        public async Task<IdCardTemplate?> GetDefaultTemplateAsync(Guid tenantId, string cardType)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 1 ICT_Id, ICT_TenantId, ICT_Name, ICT_CardType, ICT_Orientation, ICT_WidthMm, ICT_HeightMm,
       ICT_FrontLayoutJson, ICT_BackLayoutJson, ICT_FrontBgUrl, ICT_BackBgUrl, ICT_LogoUrl, ICT_SignatureUrl,
       ICT_IsDefault, ICT_IsActive, ICT_CreatedBy, ICT_UpdatedBy, ICT_CreatedAt, ICT_UpdatedAt
FROM dbo.IdCardTemplates_ICT
WHERE ICT_TenantId = @TenantId AND ICT_CardType = UPPER(@CardType) AND ICT_DeletedAt IS NULL AND ICT_IsActive = 1
ORDER BY ICT_IsDefault DESC, ICT_CreatedAt ASC;";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@CardType", SqlDbType.NVarChar, 20).Value = cardType;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? MapTemplate(r) : null;
        }

        public async Task<Guid> SaveTemplateAsync(IdCardTemplate t, Guid userId)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                bool exists = false;
                if (t.ICT_Id != Guid.Empty)
                {
                    using var chk = conn.CreateCommand();
                    chk.Transaction = tran;
                    chk.CommandText = "SELECT COUNT(1) FROM dbo.IdCardTemplates_ICT WHERE ICT_Id = @Id AND ICT_TenantId = @TenantId AND ICT_DeletedAt IS NULL;";
                    chk.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = t.ICT_Id;
                    chk.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = t.ICT_TenantId;
                    exists = Convert.ToInt32(await chk.ExecuteScalarAsync()) > 0;
                }

                if (t.ICT_IsDefault)
                {
                    using var clr = conn.CreateCommand();
                    clr.Transaction = tran;
                    clr.CommandText = @"
UPDATE dbo.IdCardTemplates_ICT
SET ICT_IsDefault = 0, ICT_UpdatedAt = SYSUTCDATETIME(), ICT_UpdatedBy = @UserId
WHERE ICT_TenantId = @TenantId AND ICT_CardType = @CardType AND ICT_IsDefault = 1 AND ICT_DeletedAt IS NULL AND ICT_Id <> @Id;";
                    clr.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = t.ICT_TenantId;
                    clr.Parameters.Add("@CardType", SqlDbType.NVarChar, 20).Value = t.ICT_CardType;
                    clr.Parameters.Add("@UserId", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    clr.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = t.ICT_Id;
                    await clr.ExecuteNonQueryAsync();
                }

                if (!exists)
                {
                    if (t.ICT_Id == Guid.Empty) t.ICT_Id = Guid.NewGuid();
                    using var ins = conn.CreateCommand();
                    ins.Transaction = tran;
                    ins.CommandText = @"
INSERT INTO dbo.IdCardTemplates_ICT
    (ICT_Id, ICT_TenantId, ICT_Name, ICT_CardType, ICT_Orientation, ICT_WidthMm, ICT_HeightMm,
     ICT_FrontLayoutJson, ICT_BackLayoutJson, ICT_FrontBgUrl, ICT_BackBgUrl, ICT_LogoUrl, ICT_SignatureUrl,
     ICT_IsDefault, ICT_IsActive, ICT_CreatedBy, ICT_UpdatedBy, ICT_CreatedAt, ICT_UpdatedAt)
VALUES
    (@Id, @TenantId, @Name, @CardType, @Orientation, @WidthMm, @HeightMm,
     @FrontJson, @BackJson, @FrontBg, @BackBg, @Logo, @Sig,
     @IsDefault, @IsActive, @UserId, @UserId, SYSUTCDATETIME(), SYSUTCDATETIME());";
                    BindTemplateParams(ins, t, userId);
                    await ins.ExecuteNonQueryAsync();
                }
                else
                {
                    using var upd = conn.CreateCommand();
                    upd.Transaction = tran;
                    upd.CommandText = @"
UPDATE dbo.IdCardTemplates_ICT
SET ICT_Name = @Name,
    ICT_CardType = @CardType,
    ICT_Orientation = @Orientation,
    ICT_WidthMm = @WidthMm,
    ICT_HeightMm = @HeightMm,
    ICT_FrontLayoutJson = @FrontJson,
    ICT_BackLayoutJson = @BackJson,
    ICT_FrontBgUrl = @FrontBg,
    ICT_BackBgUrl = @BackBg,
    ICT_LogoUrl = @Logo,
    ICT_SignatureUrl = @Sig,
    ICT_IsDefault = @IsDefault,
    ICT_IsActive = @IsActive,
    ICT_UpdatedBy = @UserId,
    ICT_UpdatedAt = SYSUTCDATETIME()
WHERE ICT_Id = @Id AND ICT_TenantId = @TenantId AND ICT_DeletedAt IS NULL;";
                    BindTemplateParams(upd, t, userId);
                    await upd.ExecuteNonQueryAsync();
                }

                await InsertAuditLogAsync(conn, tran, t.ICT_TenantId, userId,
                    exists ? "IdCardTemplateUpdated" : "IdCardTemplateCreated",
                    "IdCardTemplate", t.ICT_Id, null,
                    JsonSerializer.Serialize(new { t.ICT_Name, t.ICT_CardType, t.ICT_Orientation, t.ICT_WidthMm, t.ICT_HeightMm, t.ICT_IsDefault, t.ICT_IsActive }));

                tran.Commit();
                return t.ICT_Id;
            }
            catch
            {
                tran.Rollback();
                throw;
            }
        }

        public async Task<bool> SetDefaultTemplateAsync(Guid tenantId, Guid templateId, Guid userId)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                string? cardType = null;
                using (var find = conn.CreateCommand())
                {
                    find.Transaction = tran;
                    find.CommandText = "SELECT ICT_CardType FROM dbo.IdCardTemplates_ICT WHERE ICT_Id = @Id AND ICT_TenantId = @TenantId AND ICT_DeletedAt IS NULL;";
                    find.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = templateId;
                    find.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    cardType = (await find.ExecuteScalarAsync())?.ToString();
                }

                if (string.IsNullOrEmpty(cardType)) { tran.Rollback(); return false; }

                using (var clr = conn.CreateCommand())
                {
                    clr.Transaction = tran;
                    clr.CommandText = @"
UPDATE dbo.IdCardTemplates_ICT
SET ICT_IsDefault = 0, ICT_UpdatedAt = SYSUTCDATETIME()
WHERE ICT_TenantId = @TenantId AND ICT_CardType = @CardType AND ICT_DeletedAt IS NULL AND ICT_Id <> @Id;";
                    clr.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    clr.Parameters.Add("@CardType", SqlDbType.NVarChar, 20).Value = cardType;
                    clr.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = templateId;
                    await clr.ExecuteNonQueryAsync();
                }

                using (var set = conn.CreateCommand())
                {
                    set.Transaction = tran;
                    set.CommandText = @"
UPDATE dbo.IdCardTemplates_ICT
SET ICT_IsDefault = 1, ICT_IsActive = 1, ICT_UpdatedBy = @UserId, ICT_UpdatedAt = SYSUTCDATETIME()
WHERE ICT_Id = @Id AND ICT_TenantId = @TenantId AND ICT_DeletedAt IS NULL;";
                    set.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = templateId;
                    set.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    set.Parameters.Add("@UserId", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    await set.ExecuteNonQueryAsync();
                }

                await InsertAuditLogAsync(conn, tran, tenantId, userId, "IdCardTemplateSetDefault", "IdCardTemplate", templateId, null,
                    JsonSerializer.Serialize(new { CardType = cardType }));

                tran.Commit();
                return true;
            }
            catch
            {
                tran.Rollback();
                throw;
            }
        }

        public async Task<bool> ToggleTemplateStatusAsync(Guid tenantId, Guid templateId, bool isActive, Guid userId)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
UPDATE dbo.IdCardTemplates_ICT
SET ICT_IsActive = @IsActive,
    ICT_IsDefault = CASE WHEN @IsActive = 0 THEN 0 ELSE ICT_IsDefault END,
    ICT_UpdatedBy = @UserId,
    ICT_UpdatedAt = SYSUTCDATETIME()
WHERE ICT_Id = @Id AND ICT_TenantId = @TenantId AND ICT_DeletedAt IS NULL;";
            cmd.Parameters.Add("@IsActive", SqlDbType.Bit).Value = isActive;
            cmd.Parameters.Add("@UserId", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = templateId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            int rows = await cmd.ExecuteNonQueryAsync();
            if (rows > 0)
                await InsertAuditLogAsync(conn, null, tenantId, userId, isActive ? "IdCardTemplateActivated" : "IdCardTemplateDeactivated", "IdCardTemplate", templateId, null, JsonSerializer.Serialize(new { isActive }));
            return rows > 0;
        }

        public async Task<bool> DeleteTemplateAsync(Guid tenantId, Guid templateId, Guid userId)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
UPDATE dbo.IdCardTemplates_ICT
SET ICT_DeletedAt = SYSUTCDATETIME(), ICT_IsDefault = 0, ICT_IsActive = 0, ICT_UpdatedBy = @UserId, ICT_UpdatedAt = SYSUTCDATETIME()
WHERE ICT_Id = @Id AND ICT_TenantId = @TenantId AND ICT_DeletedAt IS NULL;";
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = templateId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@UserId", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
            int rows = await cmd.ExecuteNonQueryAsync();
            if (rows > 0)
                await InsertAuditLogAsync(conn, null, tenantId, userId, "IdCardTemplateDeleted", "IdCardTemplate", templateId, null, JsonSerializer.Serialize(new { deleted = true }));
            return rows > 0;
        }

        public async Task<List<IdCardPersonRow>> GetPeopleForSelectionAsync(
            Guid tenantId,
            IdCardSelectionFilter filter,
            IReadOnlyCollection<Guid>? teacherAllowedBatchIds = null)
        {
            if (string.Equals(filter.CardType, IdCardCardTypes.Staff, StringComparison.OrdinalIgnoreCase))
            {
                if (teacherAllowedBatchIds != null) return new List<IdCardPersonRow>();
                return await QueryStaffAsync(tenantId, filter, null);
            }

            return await QueryStudentsAsync(tenantId, filter, null, teacherAllowedBatchIds);
        }

        public async Task<List<IdCardPersonRow>> GetPeopleByIdsAsync(
            Guid tenantId,
            string cardType,
            Guid? academicYearId,
            IReadOnlyCollection<Guid> personIds,
            IReadOnlyCollection<Guid>? teacherAllowedBatchIds = null)
        {
            if (personIds == null || personIds.Count == 0) return new List<IdCardPersonRow>();

            var filter = new IdCardSelectionFilter
            {
                CardType = cardType,
                AcademicYearId = academicYearId,
                StatusFilter = "All"
            };

            if (string.Equals(cardType, IdCardCardTypes.Staff, StringComparison.OrdinalIgnoreCase))
            {
                if (teacherAllowedBatchIds != null) return new List<IdCardPersonRow>();
                return await QueryStaffAsync(tenantId, filter, personIds);
            }

            return await QueryStudentsAsync(tenantId, filter, personIds, teacherAllowedBatchIds);
        }

        private async Task<List<IdCardPersonRow>> QueryStudentsAsync(
            Guid tenantId,
            IdCardSelectionFilter filter,
            IReadOnlyCollection<Guid>? explicitIds,
            IReadOnlyCollection<Guid>? teacherAllowedBatchIds)
        {
            if (teacherAllowedBatchIds != null && teacherAllowedBatchIds.Count == 0)
                return new List<IdCardPersonRow>();

            var sb = new StringBuilder(@"
SELECT
    s.S_Id AS PersonId,
    N'Student' AS PersonSource,
    N'STUDENT' AS CardType,
    LTRIM(RTRIM(CONCAT(s.S_FirstName, CASE WHEN NULLIF(s.S_MiddleName, N'') IS NOT NULL THEN N' ' + s.S_MiddleName ELSE N'' END, CASE WHEN NULLIF(s.S_LastName, N'') IS NOT NULL THEN N' ' + s.S_LastName ELSE N'' END))) AS FullName,
    COALESCE(NULLIF(s.S_AdmissionNumber, N''), s.S_StudentCode, N'') AS PrimaryCode,
    s.S_StudentCode AS StudentCode,
    e.E_RollNumber AS RollNumber,
    COALESCE(e.E_AcademicYearId, @AcademicYearId) AS AcademicYearId,
    ay.AY_Name AS SessionName,
    ay.AY_EndDate AS SessionEndDate,
    COALESCE(e.E_CourseId, bt.BT_CourseId, s.S_ClassId) AS CourseId,
    c.C_Name AS CourseName,
    COALESCE(e.E_BatchId, bs.BS_BatchId) AS BatchId,
    bt.BT_Name AS BatchName,
    bt.BT_SectionName AS SectionName,
    COALESCE(NULLIF(aa.AA_Stream, N''), NULL) AS StreamName,
    tr.TR_Id AS TransportRouteId,
    CASE WHEN tr.TR_RouteName IS NOT NULL THEN CONCAT(tr.TR_RouteName, CASE WHEN NULLIF(tr.STP_StopName, N'') IS NOT NULL THEN N' (' + tr.STP_StopName + N')' ELSE N'' END) ELSE NULL END AS TransportRouteName,
    s.S_DateOfBirth AS DateOfBirth,
    s.S_Gender AS Gender,
    NULLIF(LTRIM(RTRIM(s.S_BloodGroup)), N'') AS BloodGroup,
    s.S_Phone AS Phone,
    s.S_Email AS Email,
    LTRIM(RTRIM(CONCAT(COALESCE(s.S_AddressLine1, N''), CASE WHEN NULLIF(s.S_City, N'') IS NOT NULL THEN N', ' + s.S_City ELSE N'' END))) AS Address,
    COALESCE(NULLIF(LTRIM(RTRIM(CONCAT(gp1.G_FirstName, N' ', COALESCE(gp1.G_LastName, N'')))), N''),
             NULLIF(LTRIM(RTRIM(CONCAT(gp2.G_FirstName, N' ', COALESCE(gp2.G_LastName, N'')))), N''),
             aa.AA_GuardianName, aa.AA_FatherName) AS GuardianName,
    COALESCE(NULLIF(gp1.G_Phone, N''), NULLIF(gp2.G_Phone, N''), NULLIF(aa.AA_EmergencyContactPhone, N''), NULLIF(s.S_Phone, N'')) AS EmergencyContact,
    COALESCE(NULLIF(LTRIM(RTRIM(s.S_PhotoUrl)), N''), NULLIF(LTRIM(RTRIM(aa.AA_StudentPhotoUrl)), N'')) AS PhotoUrl,
    s.S_Status AS Status,
    CAST(CASE WHEN e.E_Id IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS HasActiveEnrollment,
    ISNULL(pr.Cnt, 0) AS PriorPrintCount,
    pr.LastAt AS LastPrintedAt,
    pr.LastValid AS LastValidUntil,
    pr.LastCardNo AS LastCardNumber,
    pr.LastStatus AS LastCardStatus
FROM dbo.Students_S s
LEFT JOIN dbo.Enrollments_E e
       ON e.E_StudentId = s.S_Id
      AND LOWER(e.E_Status) = 'active'
      AND (@AcademicYearId IS NULL OR e.E_AcademicYearId = @AcademicYearId)
LEFT JOIN dbo.BatchStudents_BS bs ON bs.BS_StudentId = s.S_Id AND bs.BS_LeftAt IS NULL
LEFT JOIN dbo.Batches_BT bt ON bt.BT_Id = COALESCE(e.E_BatchId, bs.BS_BatchId)
LEFT JOIN dbo.Courses_C c ON c.C_Id = COALESCE(e.E_CourseId, bt.BT_CourseId, s.S_ClassId)
LEFT JOIN dbo.AcademicYears_AY ay ON ay.AY_Id = COALESCE(e.E_AcademicYearId, @AcademicYearId)
OUTER APPLY (
    SELECT TOP 1 g.G_FirstName, g.G_LastName, g.G_Phone
    FROM dbo.StudentGuardians_SG sg INNER JOIN dbo.Guardians_G g ON sg.SG_GuardianId = g.G_Id
    WHERE sg.SG_StudentId = s.S_Id ORDER BY sg.SG_IsPrimary DESC, sg.SG_IsEmergency DESC
) gp1
OUTER APPLY (
    SELECT TOP 1 g.G_FirstName, g.G_LastName, g.G_Phone
    FROM dbo.Students_Guardians sg2 INNER JOIN dbo.Guardians_G g ON sg2.SG_GuardianId = g.G_Id
    WHERE sg2.SG_StudentId = s.S_Id ORDER BY sg2.SG_IsPrimary DESC
) gp2
OUTER APPLY (
    SELECT TOP 1 tr2.TR_Id, tr2.TR_RouteName, stp.STP_StopName
    FROM dbo.StudentTransport_STP stp INNER JOIN dbo.TransportRoutes_TR tr2 ON tr2.TR_Id = stp.STP_RouteId
    WHERE stp.STP_StudentId = s.S_Id AND stp.STP_IsActive = 1
) tr
OUTER APPLY (
    SELECT TOP 1 aa2.AA_StudentPhotoUrl, aa2.AA_Stream, aa2.AA_GuardianName, aa2.AA_FatherName, aa2.AA_EmergencyContactPhone
    FROM dbo.AdmissionApplications_AA aa2
    WHERE aa2.AA_AdmittedStudentId = s.S_Id
    ORDER BY aa2.AA_CreatedAt DESC
) aa
OUTER APPLY (
    SELECT COUNT(*) AS Cnt,
           MAX(icp.ICP_CreatedAt) AS LastAt,
           MAX(icp.ICP_ValidUntil) AS LastValid,
           (SELECT TOP 1 icp2.ICP_CardNumber FROM dbo.IdCardPrints_ICP icp2
            WHERE icp2.ICP_TenantId = @TenantId AND icp2.ICP_PersonId = s.S_Id
              AND (@AcademicYearId IS NULL OR icp2.ICP_AcademicYearId = @AcademicYearId)
              AND LOWER(icp2.ICP_Status) <> 'cancelled'
            ORDER BY icp2.ICP_CreatedAt DESC) AS LastCardNo,
           (SELECT TOP 1 icp3.ICP_Status FROM dbo.IdCardPrints_ICP icp3
            WHERE icp3.ICP_TenantId = @TenantId AND icp3.ICP_PersonId = s.S_Id
              AND (@AcademicYearId IS NULL OR icp3.ICP_AcademicYearId = @AcademicYearId)
            ORDER BY icp3.ICP_CreatedAt DESC) AS LastStatus
    FROM dbo.IdCardPrints_ICP icp
    WHERE icp.ICP_TenantId = @TenantId
      AND icp.ICP_PersonId = s.S_Id
      AND (@AcademicYearId IS NULL OR icp.ICP_AcademicYearId = @AcademicYearId)
      AND LOWER(icp.ICP_Status) <> 'cancelled'
) pr
WHERE s.S_TenantId = @TenantId
  AND s.S_DeletedAt IS NULL");

            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AcademicYearId", SqlDbType.UniqueIdentifier).Value =
                filter.AcademicYearId.HasValue && filter.AcademicYearId.Value != Guid.Empty
                    ? filter.AcademicYearId.Value
                    : DBNull.Value;

            if (explicitIds != null && explicitIds.Count > 0)
            {
                var pNames = AddGuidListParams(cmd, "pid", explicitIds);
                sb.Append($" AND s.S_Id IN ({string.Join(",", pNames)})");
            }
            else
            {
                if (string.Equals(filter.StatusFilter, "Active", StringComparison.OrdinalIgnoreCase))
                {
                    sb.Append(" AND s.S_IsActive = 1 AND LOWER(s.S_Status) IN ('active', 'admitted') AND e.E_Id IS NOT NULL");
                }
                else if (string.Equals(filter.StatusFilter, "Inactive", StringComparison.OrdinalIgnoreCase))
                {
                    sb.Append(" AND (s.S_IsActive = 0 OR LOWER(s.S_Status) NOT IN ('active', 'admitted'))");
                }
                else if (filter.AcademicYearId.HasValue && filter.AcademicYearId.Value != Guid.Empty)
                {
                    // On explicit session filter with 'All', still allow viewing unenrolled to warn or display
                }

                if (filter.CourseId.HasValue && filter.CourseId.Value != Guid.Empty)
                {
                    sb.Append(" AND COALESCE(e.E_CourseId, bt.BT_CourseId, s.S_ClassId) = @CourseId");
                    cmd.Parameters.Add("@CourseId", SqlDbType.UniqueIdentifier).Value = filter.CourseId.Value;
                }

                if (filter.BatchId.HasValue && filter.BatchId.Value != Guid.Empty)
                {
                    sb.Append(" AND COALESCE(e.E_BatchId, bs.BS_BatchId) = @BatchId");
                    cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = filter.BatchId.Value;
                }

                if (!string.IsNullOrWhiteSpace(filter.SectionName))
                {
                    sb.Append(" AND (bt.BT_SectionName = @SectionName OR bt.BT_Name LIKE @SectionPattern)");
                    cmd.Parameters.Add("@SectionName", SqlDbType.NVarChar, 50).Value = filter.SectionName.Trim();
                    cmd.Parameters.Add("@SectionPattern", SqlDbType.NVarChar, 100).Value = $"%Sec {filter.SectionName.Trim()}%";
                }

                if (!string.IsNullOrWhiteSpace(filter.StreamName))
                {
                    sb.Append(" AND (aa.AA_Stream = @StreamName OR c.C_Name LIKE @StreamLike)");
                    cmd.Parameters.Add("@StreamName", SqlDbType.NVarChar, 100).Value = filter.StreamName.Trim();
                    cmd.Parameters.Add("@StreamLike", SqlDbType.NVarChar, 120).Value = $"%{filter.StreamName.Trim()}%";
                }

                if (filter.TransportRouteId.HasValue && filter.TransportRouteId.Value != Guid.Empty)
                {
                    sb.Append(" AND tr.TR_Id = @RouteId");
                    cmd.Parameters.Add("@RouteId", SqlDbType.UniqueIdentifier).Value = filter.TransportRouteId.Value;
                }

                if (!string.IsNullOrWhiteSpace(filter.Gender))
                {
                    sb.Append(" AND s.S_Gender = @Gender");
                    cmd.Parameters.Add("@Gender", SqlDbType.NVarChar, 20).Value = filter.Gender.Trim();
                }

                if (filter.OnlyPhotoMissing)
                {
                    sb.Append(" AND COALESCE(NULLIF(LTRIM(RTRIM(s.S_PhotoUrl)), N''), NULLIF(LTRIM(RTRIM(aa.AA_StudentPhotoUrl)), N'')) IS NULL");
                }

                if (filter.OnlyNeverPrinted)
                {
                    sb.Append(" AND ISNULL(pr.Cnt, 0) = 0");
                }
                else if (filter.OnlyPrintedBefore)
                {
                    sb.Append(" AND ISNULL(pr.Cnt, 0) > 0");
                }

                if (!string.IsNullOrWhiteSpace(filter.Search))
                {
                    sb.Append(" AND (s.S_FirstName LIKE @Q OR s.S_LastName LIKE @Q OR s.S_AdmissionNumber LIKE @Q OR s.S_StudentCode LIKE @Q OR CONCAT(s.S_FirstName, N' ', s.S_LastName) LIKE @Q)");
                    cmd.Parameters.Add("@Q", SqlDbType.NVarChar, 200).Value = $"%{filter.Search.Trim()}%";
                }
            }

            if (teacherAllowedBatchIds != null && teacherAllowedBatchIds.Count > 0)
            {
                var bNames = AddGuidListParams(cmd, "tb", teacherAllowedBatchIds);
                sb.Append($" AND COALESCE(e.E_BatchId, bs.BS_BatchId) IN ({string.Join(",", bNames)})");
            }

            sb.Append(" ORDER BY COALESCE(c.C_Name, N'zzz'), COALESCE(bt.BT_SectionName, bt.BT_Name, N''), TRY_CAST(e.E_RollNumber AS INT), s.S_FirstName;");
            cmd.CommandText = sb.ToString();

            var rows = new List<IdCardPersonRow>();
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var courseId = r["CourseId"] as Guid?;
                var courseName = r["CourseName"] as string;
                if (string.IsNullOrWhiteSpace(courseName) && courseId.HasValue)
                {
                    var hc = HardcodedMasterData.GetClassName(courseId);
                    if (hc != "-") courseName = hc;
                }

                var sec = r["SectionName"] as string;
                if (string.IsNullOrWhiteSpace(sec))
                {
                    var bn = r["BatchName"] as string;
                    if (!string.IsNullOrWhiteSpace(bn)) sec = bn;
                }

                rows.Add(new IdCardPersonRow
                {
                    PersonId = (Guid)r["PersonId"],
                    PersonSource = "Student",
                    CardType = IdCardCardTypes.Student,
                    FullName = r["FullName"]?.ToString() ?? string.Empty,
                    PrimaryCode = r["PrimaryCode"]?.ToString() ?? string.Empty,
                    StudentCode = r["StudentCode"] as string,
                    RollNumber = r["RollNumber"] as string,
                    AcademicYearId = r["AcademicYearId"] as Guid?,
                    SessionName = r["SessionName"] as string,
                    SessionEndDate = r["SessionEndDate"] as DateTime?,
                    CourseId = courseId,
                    ClassName = courseName ?? "-",
                    BatchId = r["BatchId"] as Guid?,
                    SectionName = sec,
                    StreamName = r["StreamName"] as string ?? InferStreamFromCourse(courseName),
                    TransportRouteId = r["TransportRouteId"] as Guid?,
                    TransportRouteName = r["TransportRouteName"] as string,
                    DateOfBirth = r["DateOfBirth"] as DateTime?,
                    Gender = r["Gender"] as string,
                    BloodGroup = r["BloodGroup"] as string,
                    Phone = r["Phone"] as string,
                    Email = r["Email"] as string,
                    Address = r["Address"] as string,
                    GuardianName = r["GuardianName"] as string,
                    EmergencyContact = r["EmergencyContact"] as string,
                    PhotoUrl = r["PhotoUrl"] as string,
                    Status = r["Status"]?.ToString() ?? "Active",
                    HasActiveEnrollment = r["HasActiveEnrollment"] != DBNull.Value && Convert.ToBoolean(r["HasActiveEnrollment"]),
                    PriorPrintCount = Convert.ToInt32(r["PriorPrintCount"]),
                    LastPrintedAt = r["LastPrintedAt"] as DateTime?,
                    LastValidUntil = r["LastValidUntil"] as DateTime?,
                    LastCardNumber = r["LastCardNumber"] as string,
                    LastCardStatus = r["LastCardStatus"] as string
                });
            }

            return rows;
        }

        private async Task<List<IdCardPersonRow>> QueryStaffAsync(
            Guid tenantId,
            IdCardSelectionFilter filter,
            IReadOnlyCollection<Guid>? explicitIds)
        {
            var sb = new StringBuilder(@"
;WITH CombinedStaff AS (
    SELECT
        st.ST_Id AS PersonId,
        N'Staff' AS PersonSource,
        LTRIM(RTRIM(CONCAT(st.ST_FirstName, N' ', st.ST_LastName))) AS FullName,
        st.ST_EmployeeCode AS PrimaryCode,
        d.D_Name AS DepartmentName,
        ds.DS_Name AS DesignationName,
        st.ST_Gender AS Gender,
        st.ST_DateOfBirth AS DateOfBirth,
        st.ST_JoiningDate AS JoiningDate,
        NULLIF(LTRIM(RTRIM(st.ST_BloodGroup)), N'') AS BloodGroup,
        st.ST_Phone AS Phone,
        st.ST_Email AS Email,
        st.ST_Address AS Address,
        COALESCE(NULLIF(st.ST_EmergencyContact, N''), st.ST_Phone) AS EmergencyContact,
        NULLIF(LTRIM(RTRIM(st.ST_PhotoUrl)), N'') AS PhotoUrl,
        st.ST_Status AS Status,
        CAST(CASE WHEN LOWER(st.ST_Status) = 'active' AND st.ST_DeletedAt IS NULL THEN 1 ELSE 0 END AS BIT) AS IsRowActive
    FROM dbo.Staff_ST st
    LEFT JOIN dbo.Departments_D d ON d.D_Id = st.ST_DepartmentId
    LEFT JOIN dbo.Designations_DS ds ON ds.DS_Id = st.ST_DesignationId
    WHERE st.ST_TenantId = @TenantId AND st.ST_DeletedAt IS NULL

    UNION ALL

    SELECT
        t.T_Id AS PersonId,
        N'Teacher' AS PersonSource,
        COALESCE(NULLIF(LTRIM(RTRIM(t.T_FullName)), N''), t.T_EmployeeCode) AS FullName,
        t.T_EmployeeCode AS PrimaryCode,
        t.T_Department AS DepartmentName,
        t.T_Designation AS DesignationName,
        NULL AS Gender,
        NULL AS DateOfBirth,
        t.T_JoiningDate AS JoiningDate,
        NULLIF(LTRIM(RTRIM(t.T_BloodGroup)), N'') AS BloodGroup,
        t.T_Phone AS Phone,
        t.T_Email AS Email,
        NULL AS Address,
        t.T_Phone AS EmergencyContact,
        NULLIF(LTRIM(RTRIM(t.T_PhotoUrl)), N'') AS PhotoUrl,
        t.T_Status AS Status,
        CAST(CASE WHEN t.T_IsActive = 1 AND LOWER(t.T_Status) = 'active' THEN 1 ELSE 0 END AS BIT) AS IsRowActive
    FROM dbo.Teachers_T t
    WHERE t.T_TenantId = @TenantId
)
SELECT
    cs.PersonId,
    cs.PersonSource,
    cs.FullName,
    cs.PrimaryCode,
    cs.DepartmentName,
    cs.DesignationName,
    cs.Gender,
    cs.DateOfBirth,
    cs.JoiningDate,
    cs.BloodGroup,
    cs.Phone,
    cs.Email,
    cs.Address,
    cs.EmergencyContact,
    cs.PhotoUrl,
    cs.Status,
    cs.IsRowActive,
    ay.AY_Id AS AcademicYearId,
    ay.AY_Name AS SessionName,
    ay.AY_EndDate AS SessionEndDate,
    ISNULL(pr.Cnt, 0) AS PriorPrintCount,
    pr.LastAt AS LastPrintedAt,
    pr.LastValid AS LastValidUntil,
    pr.LastCardNo AS LastCardNumber,
    pr.LastStatus AS LastCardStatus
FROM CombinedStaff cs
LEFT JOIN dbo.AcademicYears_AY ay ON ay.AY_Id = @AcademicYearId
OUTER APPLY (
    SELECT COUNT(*) AS Cnt,
           MAX(icp.ICP_CreatedAt) AS LastAt,
           MAX(icp.ICP_ValidUntil) AS LastValid,
           (SELECT TOP 1 icp2.ICP_CardNumber FROM dbo.IdCardPrints_ICP icp2
            WHERE icp2.ICP_TenantId = @TenantId AND icp2.ICP_PersonId = cs.PersonId
              AND (@AcademicYearId IS NULL OR icp2.ICP_AcademicYearId = @AcademicYearId)
              AND LOWER(icp2.ICP_Status) <> 'cancelled'
            ORDER BY icp2.ICP_CreatedAt DESC) AS LastCardNo,
           (SELECT TOP 1 icp3.ICP_Status FROM dbo.IdCardPrints_ICP icp3
            WHERE icp3.ICP_TenantId = @TenantId AND icp3.ICP_PersonId = cs.PersonId
              AND (@AcademicYearId IS NULL OR icp3.ICP_AcademicYearId = @AcademicYearId)
            ORDER BY icp3.ICP_CreatedAt DESC) AS LastStatus
    FROM dbo.IdCardPrints_ICP icp
    WHERE icp.ICP_TenantId = @TenantId
      AND icp.ICP_PersonId = cs.PersonId
      AND (@AcademicYearId IS NULL OR icp.ICP_AcademicYearId = @AcademicYearId)
      AND LOWER(icp.ICP_Status) <> 'cancelled'
) pr
WHERE 1 = 1");

            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AcademicYearId", SqlDbType.UniqueIdentifier).Value =
                filter.AcademicYearId.HasValue && filter.AcademicYearId.Value != Guid.Empty
                    ? filter.AcademicYearId.Value
                    : DBNull.Value;

            if (explicitIds != null && explicitIds.Count > 0)
            {
                var pNames = AddGuidListParams(cmd, "sid", explicitIds);
                sb.Append($" AND cs.PersonId IN ({string.Join(",", pNames)})");
            }
            else
            {
                if (string.Equals(filter.StatusFilter, "Active", StringComparison.OrdinalIgnoreCase))
                    sb.Append(" AND cs.IsRowActive = 1");
                else if (string.Equals(filter.StatusFilter, "Inactive", StringComparison.OrdinalIgnoreCase))
                    sb.Append(" AND cs.IsRowActive = 0");

                if (!string.IsNullOrWhiteSpace(filter.DepartmentName))
                {
                    sb.Append(" AND cs.DepartmentName = @Dept");
                    cmd.Parameters.Add("@Dept", SqlDbType.NVarChar, 150).Value = filter.DepartmentName.Trim();
                }

                if (!string.IsNullOrWhiteSpace(filter.Gender))
                {
                    sb.Append(" AND cs.Gender = @Gender");
                    cmd.Parameters.Add("@Gender", SqlDbType.NVarChar, 20).Value = filter.Gender.Trim();
                }

                if (filter.OnlyPhotoMissing) sb.Append(" AND cs.PhotoUrl IS NULL");
                if (filter.OnlyNeverPrinted) sb.Append(" AND ISNULL(pr.Cnt, 0) = 0");
                else if (filter.OnlyPrintedBefore) sb.Append(" AND ISNULL(pr.Cnt, 0) > 0");

                if (!string.IsNullOrWhiteSpace(filter.Search))
                {
                    sb.Append(" AND (cs.FullName LIKE @Q OR cs.PrimaryCode LIKE @Q OR cs.DesignationName LIKE @Q)");
                    cmd.Parameters.Add("@Q", SqlDbType.NVarChar, 200).Value = $"%{filter.Search.Trim()}%";
                }
            }

            sb.Append(" ORDER BY cs.PersonSource, cs.FullName;");
            cmd.CommandText = sb.ToString();

            var rows = new List<IdCardPersonRow>();
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                rows.Add(new IdCardPersonRow
                {
                    PersonId = (Guid)r["PersonId"],
                    PersonSource = r["PersonSource"]?.ToString() ?? "Staff",
                    CardType = IdCardCardTypes.Staff,
                    FullName = r["FullName"]?.ToString() ?? string.Empty,
                    PrimaryCode = r["PrimaryCode"]?.ToString() ?? string.Empty,
                    DepartmentName = r["DepartmentName"] as string,
                    DesignationName = r["DesignationName"] as string,
                    Gender = r["Gender"] as string,
                    DateOfBirth = r["DateOfBirth"] as DateTime?,
                    JoiningDate = r["JoiningDate"] as DateTime?,
                    BloodGroup = r["BloodGroup"] as string,
                    Phone = r["Phone"] as string,
                    Email = r["Email"] as string,
                    Address = r["Address"] as string,
                    EmergencyContact = r["EmergencyContact"] as string,
                    PhotoUrl = r["PhotoUrl"] as string,
                    Status = r["Status"]?.ToString() ?? "Active",
                    HasActiveEnrollment = r["IsRowActive"] != DBNull.Value && Convert.ToBoolean(r["IsRowActive"]),
                    AcademicYearId = r["AcademicYearId"] as Guid?,
                    SessionName = r["SessionName"] as string,
                    SessionEndDate = r["SessionEndDate"] as DateTime?,
                    PriorPrintCount = Convert.ToInt32(r["PriorPrintCount"]),
                    LastPrintedAt = r["LastPrintedAt"] as DateTime?,
                    LastValidUntil = r["LastValidUntil"] as DateTime?,
                    LastCardNumber = r["LastCardNumber"] as string,
                    LastCardStatus = r["LastCardStatus"] as string
                });
            }

            return rows;
        }

        public async Task<(Guid? TeacherId, HashSet<Guid> AssignedBatchIds)> GetTeacherClassScopeAsync(Guid tenantId, Guid userId)
        {
            var batchIds = new HashSet<Guid>();
            Guid? teacherId = null;
            if (userId == Guid.Empty) return (null, batchIds);

            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 1 T_Id FROM dbo.Teachers_T WHERE T_TenantId = @TenantId AND T_UserId = @UserId AND T_IsActive = 1;
SELECT bt.BT_Id
FROM dbo.Batches_BT bt
INNER JOIN dbo.Teachers_T t ON bt.BT_ClassTeacherId = t.T_Id
WHERE bt.BT_TenantId = @TenantId AND t.T_UserId = @UserId AND bt.BT_Status = 'active';";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@UserId", SqlDbType.UniqueIdentifier).Value = userId;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync()) teacherId = (Guid)r["T_Id"];
            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync()) batchIds.Add((Guid)r["BT_Id"]);
            }

            return (teacherId, batchIds);
        }

        public async Task<(Guid? FeeCategoryId, decimal Amount, string FeeName)> FindActiveReprintFeeRuleAsync(Guid tenantId, Guid? academicYearId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 1 fc.FC_Id, fsi.FSI_Amount, fc.FC_Name
FROM dbo.FeeStructureItems_FSI fsi
INNER JOIN dbo.FeeStructures_FS fs ON fs.FS_Id = fsi.FSI_FeeStructureId
INNER JOIN dbo.FeeCategories_FC fc ON fc.FC_Id = fsi.FSI_FeeCategoryId
WHERE fs.FS_TenantId = @TenantId
  AND fs.FS_IsActive = 1
  AND fc.FC_IsActive = 1
  AND (@AcademicYearId IS NULL OR fs.FS_AcademicYearId = @AcademicYearId)
  AND (
        UPPER(fc.FC_Code) IN (N'FC-IDCARD-REPRINT', N'IDCARD_REPRINT', N'IDCARD-REPRINT')
        OR LOWER(fc.FC_Name) LIKE N'%id card%reprint%'
      )
  AND fsi.FSI_Amount > 0
ORDER BY fs.FS_UpdatedAt DESC;";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AcademicYearId", SqlDbType.UniqueIdentifier).Value =
                academicYearId.HasValue && academicYearId.Value != Guid.Empty ? academicYearId.Value : DBNull.Value;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync())
            {
                return ((Guid)r["FC_Id"], Convert.ToDecimal(r["FSI_Amount"]), r["FC_Name"]?.ToString() ?? "ID Card Reprint Fee");
            }
            return (null, 0m, string.Empty);
        }

        public async Task<(Guid BatchId, string BatchCode, List<IdCardPrintRecord> Records, int FeeInvoicesCreated)> CreatePrintBatchAsync(
            Guid tenantId,
            IdCardPrintLog log,
            List<IdCardPrintRecord> records,
            bool applyReprintFee,
            Guid? userId)
        {
            var feeRule = applyReprintFee && log.ICPL_CardType == IdCardCardTypes.Student && records.Any(x => x.ICP_ReprintCount > 0)
                ? await FindActiveReprintFeeRuleAsync(tenantId, log.ICPL_AcademicYearId)
                : (null, 0m, string.Empty);

            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                if (log.ICPL_Id == Guid.Empty) log.ICPL_Id = Guid.NewGuid();
                if (string.IsNullOrWhiteSpace(log.ICPL_BatchCode))
                    log.ICPL_BatchCode = await NextNumberInTranAsync(conn, tran, tenantId, "IDB");

                using (var insLog = conn.CreateCommand())
                {
                    insLog.Transaction = tran;
                    insLog.CommandText = @"
INSERT INTO dbo.IdCardPrintLogs_ICPL
    (ICPL_Id, ICPL_TenantId, ICPL_BatchCode, ICPL_CardType, ICPL_TemplateId, ICPL_AcademicYearId,
     ICPL_PrintedBy, ICPL_PrintedByName, ICPL_PrintedAt, ICPL_RequestedCount, ICPL_ProcessedCount,
     ICPL_SkippedCount, ICPL_FiltersJson, ICPL_OptionsJson, ICPL_OutputFilePath, ICPL_OutputMimeType, ICPL_Status)
VALUES
    (@Id, @TenantId, @Code, @CardType, @TplId, @AyId,
     @PrintedBy, @PrintedByName, SYSUTCDATETIME(), @ReqCount, @ProcCount,
     @SkipCount, @Filters, @Options, @OutPath, @Mime, @Status);";
                    insLog.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = log.ICPL_Id;
                    insLog.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    insLog.Parameters.Add("@Code", SqlDbType.NVarChar, 60).Value = log.ICPL_BatchCode;
                    insLog.Parameters.Add("@CardType", SqlDbType.NVarChar, 20).Value = log.ICPL_CardType;
                    insLog.Parameters.Add("@TplId", SqlDbType.UniqueIdentifier).Value = log.ICPL_TemplateId;
                    insLog.Parameters.Add("@AyId", SqlDbType.UniqueIdentifier).Value = log.ICPL_AcademicYearId.HasValue && log.ICPL_AcademicYearId.Value != Guid.Empty ? log.ICPL_AcademicYearId.Value : DBNull.Value;
                    insLog.Parameters.Add("@PrintedBy", SqlDbType.UniqueIdentifier).Value = userId.HasValue && userId.Value != Guid.Empty ? userId.Value : DBNull.Value;
                    insLog.Parameters.Add("@PrintedByName", SqlDbType.NVarChar, 150).Value = (object?)log.ICPL_PrintedByName ?? DBNull.Value;
                    insLog.Parameters.Add("@ReqCount", SqlDbType.Int).Value = log.ICPL_RequestedCount;
                    insLog.Parameters.Add("@ProcCount", SqlDbType.Int).Value = log.ICPL_ProcessedCount;
                    insLog.Parameters.Add("@SkipCount", SqlDbType.Int).Value = log.ICPL_SkippedCount;
                    insLog.Parameters.Add("@Filters", SqlDbType.NVarChar, -1).Value = (object?)log.ICPL_FiltersJson ?? DBNull.Value;
                    insLog.Parameters.Add("@Options", SqlDbType.NVarChar, -1).Value = (object?)log.ICPL_OptionsJson ?? DBNull.Value;
                    insLog.Parameters.Add("@OutPath", SqlDbType.NVarChar, 500).Value = (object?)log.ICPL_OutputFilePath ?? DBNull.Value;
                    insLog.Parameters.Add("@Mime", SqlDbType.NVarChar, 100).Value = (object?)log.ICPL_OutputMimeType ?? DBNull.Value;
                    insLog.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = log.ICPL_Status;
                    await insLog.ExecuteNonQueryAsync();
                }

                int invoicesCreated = 0;

                foreach (var rec in records)
                {
                    if (rec.ICP_Id == Guid.Empty) rec.ICP_Id = Guid.NewGuid();
                    rec.ICP_BatchId = log.ICPL_Id;
                    rec.ICP_TenantId = tenantId;
                    if (string.IsNullOrWhiteSpace(rec.ICP_CardNumber))
                        rec.ICP_CardNumber = await NextNumberInTranAsync(conn, tran, tenantId, "IDC");

                    // Optional Fee Master Invoice if reprint fee rule exists in Fee Master
                    if (feeRule.FeeCategoryId.HasValue && feeRule.Amount > 0 && rec.ICP_ReprintCount > 0 && rec.ICP_PersonSource == "Student")
                    {
                        var invId = await CreateReprintFeeInvoiceInTranAsync(
                            conn, tran, tenantId, rec.ICP_PersonId, feeRule.FeeCategoryId.Value, feeRule.Amount,
                            $"{feeRule.FeeName} ({rec.ICP_Reason}) - Card {rec.ICP_CardNumber}");
                        rec.ICP_FeeInvoiceId = invId;
                        invoicesCreated++;
                    }

                    using var insRec = conn.CreateCommand();
                    insRec.Transaction = tran;
                    insRec.CommandText = @"
INSERT INTO dbo.IdCardPrints_ICP
    (ICP_Id, ICP_TenantId, ICP_BatchId, ICP_CardType, ICP_PersonId, ICP_PersonSource, ICP_AcademicYearId,
     ICP_CardNumber, ICP_VerifyToken, ICP_IssueDate, ICP_ValidUntil, ICP_ReprintCount, ICP_Reason,
     ICP_ReasonRemarks, ICP_FeeInvoiceId, ICP_Status, ICP_SnapshotJson, ICP_CreatedAt, ICP_UpdatedAt)
VALUES
    (@Id, @TenantId, @BatchId, @CardType, @PersonId, @PersonSource, @AyId,
     @CardNo, @Token, @IssueDate, @ValidUntil, @ReprintCount, @Reason,
     @Remarks, @InvoiceId, @Status, @Snapshot, SYSUTCDATETIME(), SYSUTCDATETIME());";
                    insRec.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = rec.ICP_Id;
                    insRec.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    insRec.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = rec.ICP_BatchId;
                    insRec.Parameters.Add("@CardType", SqlDbType.NVarChar, 20).Value = rec.ICP_CardType;
                    insRec.Parameters.Add("@PersonId", SqlDbType.UniqueIdentifier).Value = rec.ICP_PersonId;
                    insRec.Parameters.Add("@PersonSource", SqlDbType.NVarChar, 20).Value = rec.ICP_PersonSource;
                    insRec.Parameters.Add("@AyId", SqlDbType.UniqueIdentifier).Value = rec.ICP_AcademicYearId.HasValue && rec.ICP_AcademicYearId.Value != Guid.Empty ? rec.ICP_AcademicYearId.Value : DBNull.Value;
                    insRec.Parameters.Add("@CardNo", SqlDbType.NVarChar, 60).Value = rec.ICP_CardNumber;
                    insRec.Parameters.Add("@Token", SqlDbType.NVarChar, 128).Value = rec.ICP_VerifyToken;
                    insRec.Parameters.Add("@IssueDate", SqlDbType.Date).Value = rec.ICP_IssueDate.Date;
                    insRec.Parameters.Add("@ValidUntil", SqlDbType.Date).Value = rec.ICP_ValidUntil.Date;
                    insRec.Parameters.Add("@ReprintCount", SqlDbType.Int).Value = rec.ICP_ReprintCount;
                    insRec.Parameters.Add("@Reason", SqlDbType.NVarChar, 30).Value = rec.ICP_Reason;
                    insRec.Parameters.Add("@Remarks", SqlDbType.NVarChar, 500).Value = (object?)rec.ICP_ReasonRemarks ?? DBNull.Value;
                    insRec.Parameters.Add("@InvoiceId", SqlDbType.UniqueIdentifier).Value = rec.ICP_FeeInvoiceId.HasValue ? rec.ICP_FeeInvoiceId.Value : DBNull.Value;
                    insRec.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = rec.ICP_Status;
                    insRec.Parameters.Add("@Snapshot", SqlDbType.NVarChar, -1).Value = (object?)rec.ICP_SnapshotJson ?? DBNull.Value;
                    await insRec.ExecuteNonQueryAsync();
                }

                await InsertAuditLogAsync(conn, tran, tenantId, userId,
                    records.Any(r => r.ICP_ReprintCount > 0) ? "IdCardBatchReprinted" : "IdCardBatchGenerated",
                    "IdCardBatch", log.ICPL_Id, null,
                    JsonSerializer.Serialize(new { log.ICPL_BatchCode, log.ICPL_CardType, Count = records.Count, log.ICPL_SkippedCount, InvoicesCreated = invoicesCreated }));

                tran.Commit();
                return (log.ICPL_Id, log.ICPL_BatchCode, records, invoicesCreated);
            }
            catch
            {
                tran.Rollback();
                throw;
            }
        }

        public async Task UpdateBatchProgressAsync(
            Guid tenantId, Guid batchId, string status, int processedCount, int skippedCount,
            string? outputFilePath, string? outputMimeType, string? errorMessage = null, bool isCompleted = false)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
UPDATE dbo.IdCardPrintLogs_ICPL
SET ICPL_Status = @Status,
    ICPL_ProcessedCount = @Proc,
    ICPL_SkippedCount = @Skip,
    ICPL_OutputFilePath = COALESCE(@OutPath, ICPL_OutputFilePath),
    ICPL_OutputMimeType = COALESCE(@Mime, ICPL_OutputMimeType),
    ICPL_ErrorMessage = @Err,
    ICPL_CompletedAt = CASE WHEN @Completed = 1 THEN SYSUTCDATETIME() ELSE ICPL_CompletedAt END
WHERE ICPL_Id = @Id AND ICPL_TenantId = @TenantId;";
            cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = status;
            cmd.Parameters.Add("@Proc", SqlDbType.Int).Value = processedCount;
            cmd.Parameters.Add("@Skip", SqlDbType.Int).Value = skippedCount;
            cmd.Parameters.Add("@OutPath", SqlDbType.NVarChar, 500).Value = (object?)outputFilePath ?? DBNull.Value;
            cmd.Parameters.Add("@Mime", SqlDbType.NVarChar, 100).Value = (object?)outputMimeType ?? DBNull.Value;
            cmd.Parameters.Add("@Err", SqlDbType.NVarChar, 500).Value = (object?)errorMessage ?? DBNull.Value;
            cmd.Parameters.Add("@Completed", SqlDbType.Bit).Value = isCompleted;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = batchId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task<IdCardPrintLog?> GetPrintLogByIdAsync(Guid tenantId, Guid batchId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT l.*, t.ICT_Name AS TemplateName, ay.AY_Name AS AcademicYearName
FROM dbo.IdCardPrintLogs_ICPL l
LEFT JOIN dbo.IdCardTemplates_ICT t ON l.ICPL_TemplateId = t.ICT_Id
LEFT JOIN dbo.AcademicYears_AY ay ON l.ICPL_AcademicYearId = ay.AY_Id
WHERE l.ICPL_TenantId = @TenantId AND l.ICPL_Id = @BatchId;";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = batchId;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? MapPrintLog(r) : null;
        }

        public async Task<List<IdCardPrintLog>> GetPrintHistoryAsync(Guid tenantId, IdCardHistoryFilter filter)
        {
            var sb = new StringBuilder(@"
SELECT TOP 200 l.*, t.ICT_Name AS TemplateName, ay.AY_Name AS AcademicYearName
FROM dbo.IdCardPrintLogs_ICPL l
LEFT JOIN dbo.IdCardTemplates_ICT t ON l.ICPL_TemplateId = t.ICT_Id
LEFT JOIN dbo.AcademicYears_AY ay ON l.ICPL_AcademicYearId = ay.AY_Id
WHERE l.ICPL_TenantId = @TenantId");

            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            if (!string.IsNullOrWhiteSpace(filter.CardType))
            {
                sb.Append(" AND l.ICPL_CardType = UPPER(@CardType)");
                cmd.Parameters.Add("@CardType", SqlDbType.NVarChar, 20).Value = filter.CardType.Trim();
            }
            if (filter.AcademicYearId.HasValue && filter.AcademicYearId.Value != Guid.Empty)
            {
                sb.Append(" AND l.ICPL_AcademicYearId = @AyId");
                cmd.Parameters.Add("@AyId", SqlDbType.UniqueIdentifier).Value = filter.AcademicYearId.Value;
            }
            if (!string.IsNullOrWhiteSpace(filter.Status))
            {
                sb.Append(" AND l.ICPL_Status = @Status");
                cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = filter.Status.Trim();
            }
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                sb.Append(" AND (l.ICPL_BatchCode LIKE @Q OR t.ICT_Name LIKE @Q OR l.ICPL_PrintedByName LIKE @Q)");
                cmd.Parameters.Add("@Q", SqlDbType.NVarChar, 150).Value = $"%{filter.Search.Trim()}%";
            }

            sb.Append(" ORDER BY l.ICPL_PrintedAt DESC;");
            cmd.CommandText = sb.ToString();

            var list = new List<IdCardPrintLog>();
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(MapPrintLog(r));
            return list;
        }

        public async Task<List<IdCardPrintRecord>> GetBatchPrintRecordsAsync(Guid tenantId, Guid batchId)
        {
            var list = new List<IdCardPrintRecord>();
            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT icp.*, l.ICPL_BatchCode AS BatchCode, ay.AY_Name AS SessionName,
       COALESCE(
           NULLIF(LTRIM(RTRIM(CONCAT(s.S_FirstName, N' ', s.S_LastName))), N''),
           NULLIF(LTRIM(RTRIM(CONCAT(st.ST_FirstName, N' ', st.ST_LastName))), N''),
           NULLIF(LTRIM(RTRIM(t.T_FullName)), N'')
       ) AS PersonName,
       COALESCE(s.S_AdmissionNumber, st.ST_EmployeeCode, t.T_EmployeeCode) AS PersonCode
FROM dbo.IdCardPrints_ICP icp
INNER JOIN dbo.IdCardPrintLogs_ICPL l ON l.ICPL_Id = icp.ICP_BatchId
LEFT JOIN dbo.AcademicYears_AY ay ON ay.AY_Id = icp.ICP_AcademicYearId
LEFT JOIN dbo.Students_S s ON icp.ICP_PersonSource = N'Student' AND s.S_Id = icp.ICP_PersonId
LEFT JOIN dbo.Staff_ST st ON icp.ICP_PersonSource = N'Staff' AND st.ST_Id = icp.ICP_PersonId
LEFT JOIN dbo.Teachers_T t ON icp.ICP_PersonSource = N'Teacher' AND t.T_Id = icp.ICP_PersonId
WHERE icp.ICP_TenantId = @TenantId AND icp.ICP_BatchId = @BatchId
ORDER BY icp.ICP_CardNumber ASC;";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = batchId;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(MapPrintRecord(r));
            return list;
        }

        public async Task<IdCardPrintRecord?> GetPrintRecordByIdAsync(Guid tenantId, Guid printId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 1 icp.*, l.ICPL_BatchCode AS BatchCode, ay.AY_Name AS SessionName,
       N'' AS PersonName, N'' AS PersonCode
FROM dbo.IdCardPrints_ICP icp
INNER JOIN dbo.IdCardPrintLogs_ICPL l ON l.ICPL_Id = icp.ICP_BatchId
LEFT JOIN dbo.AcademicYears_AY ay ON ay.AY_Id = icp.ICP_AcademicYearId
WHERE icp.ICP_TenantId = @TenantId AND icp.ICP_Id = @Id;";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = printId;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? MapPrintRecord(r) : null;
        }

        public async Task<bool> MarkBatchPrintedAsync(Guid tenantId, Guid batchId, Guid userId)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                using (var u1 = conn.CreateCommand())
                {
                    u1.Transaction = tran;
                    u1.CommandText = @"
UPDATE dbo.IdCardPrintLogs_ICPL
SET ICPL_Status = N'Printed'
WHERE ICPL_Id = @BatchId AND ICPL_TenantId = @TenantId AND ICPL_Status IN (N'Completed', N'Printed');";
                    u1.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = batchId;
                    u1.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    int rows = await u1.ExecuteNonQueryAsync();
                    if (rows == 0) { tran.Rollback(); return false; }
                }

                using (var u2 = conn.CreateCommand())
                {
                    u2.Transaction = tran;
                    u2.CommandText = @"
UPDATE dbo.IdCardPrints_ICP
SET ICP_Status = N'Printed', ICP_UpdatedAt = SYSUTCDATETIME()
WHERE ICP_BatchId = @BatchId AND ICP_TenantId = @TenantId AND LOWER(ICP_Status) <> 'cancelled';";
                    u2.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = batchId;
                    u2.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    await u2.ExecuteNonQueryAsync();
                }

                await InsertAuditLogAsync(conn, tran, tenantId, userId, "IdCardBatchMarkedPrinted", "IdCardBatch", batchId, null, JsonSerializer.Serialize(new { Status = "Printed" }));
                tran.Commit();
                return true;
            }
            catch
            {
                tran.Rollback();
                throw;
            }
        }

        public async Task<bool> CancelPrintRecordAsync(Guid tenantId, Guid printId, Guid userId, string reason)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
UPDATE dbo.IdCardPrints_ICP
SET ICP_Status = N'Cancelled',
    ICP_CancelledBy = @UserId,
    ICP_CancelledAt = SYSUTCDATETIME(),
    ICP_CancelReason = @Reason,
    ICP_UpdatedAt = SYSUTCDATETIME()
WHERE ICP_Id = @Id AND ICP_TenantId = @TenantId AND LOWER(ICP_Status) <> 'cancelled';";
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = printId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@UserId", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
            cmd.Parameters.Add("@Reason", SqlDbType.NVarChar, 300).Value = string.IsNullOrWhiteSpace(reason) ? "Cancelled by Admin" : reason.Trim();

            int rows = await cmd.ExecuteNonQueryAsync();
            if (rows > 0)
                await InsertAuditLogAsync(conn, null, tenantId, userId, "IdCardCancelled", "IdCardPrint", printId, null, JsonSerializer.Serialize(new { reason }));
            return rows > 0;
        }

        public async Task<IdCardVerifyResult?> GetVerifyByTokenAsync(string verifyToken)
        {
            if (string.IsNullOrWhiteSpace(verifyToken)) return null;

            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 1
    icp.ICP_CardType, icp.ICP_CardNumber, icp.ICP_IssueDate, icp.ICP_ValidUntil,
    icp.ICP_Status, icp.ICP_CancelReason, icp.ICP_SnapshotJson,
    ay.AY_Name AS SessionName,
    COALESCE(o.O_Name, b.B_Name, N'Vidyasagar Memorial High School') AS SchoolName,
    COALESCE(
        NULLIF(LTRIM(RTRIM(CONCAT(s.S_FirstName, N' ', s.S_LastName))), N''),
        NULLIF(LTRIM(RTRIM(CONCAT(st.ST_FirstName, N' ', st.ST_LastName))), N''),
        NULLIF(LTRIM(RTRIM(t.T_FullName)), N'')
    ) AS LiveName
FROM dbo.IdCardPrints_ICP icp
LEFT JOIN dbo.AcademicYears_AY ay ON ay.AY_Id = icp.ICP_AcademicYearId
LEFT JOIN dbo.Organizations_O o ON o.O_Id = icp.ICP_TenantId
OUTER APPLY (SELECT TOP 1 B_Name FROM dbo.Branches_B WHERE B_TenantId = icp.ICP_TenantId AND B_Status = 'active' ORDER BY B_CreatedAt) b
LEFT JOIN dbo.Students_S s ON icp.ICP_PersonSource = N'Student' AND s.S_Id = icp.ICP_PersonId
LEFT JOIN dbo.Staff_ST st ON icp.ICP_PersonSource = N'Staff' AND st.ST_Id = icp.ICP_PersonId
LEFT JOIN dbo.Teachers_T t ON icp.ICP_PersonSource = N'Teacher' AND t.T_Id = icp.ICP_PersonId
WHERE icp.ICP_VerifyToken = @Token;";
            cmd.Parameters.Add("@Token", SqlDbType.NVarChar, 128).Value = verifyToken.Trim();

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;

            var status = r["ICP_Status"]?.ToString() ?? "Generated";
            var validUntil = Convert.ToDateTime(r["ICP_ValidUntil"]);
            var issueDate = Convert.ToDateTime(r["ICP_IssueDate"]);
            var snapshotJson = r["ICP_SnapshotJson"] as string;
            string? snapName = null;
            string? snapClass = null;
            string? snapSession = null;

            if (!string.IsNullOrWhiteSpace(snapshotJson))
            {
                try
                {
                    using var doc = JsonDocument.Parse(snapshotJson);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("FullName", out var fn)) snapName = fn.GetString();
                    if (root.TryGetProperty("ClassOrDesignation", out var cd)) snapClass = cd.GetString();
                    if (root.TryGetProperty("SessionName", out var sn)) snapSession = sn.GetString();
                }
                catch { /* ignore malformed historical snapshot */ }
            }

            bool cancelled = status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase);
            bool expired = validUntil.Date < DateTime.UtcNow.Date;
            string statusLabel = cancelled ? "CANCELLED" : (expired ? "EXPIRED" : "VALID");

            return new IdCardVerifyResult
            {
                Found = true,
                IsValid = !cancelled && !expired,
                StatusLabel = statusLabel,
                CardType = r["ICP_CardType"]?.ToString() ?? IdCardCardTypes.Student,
                CardNumber = r["ICP_CardNumber"]?.ToString() ?? string.Empty,
                FullName = !string.IsNullOrWhiteSpace(snapName) ? snapName : (r["LiveName"]?.ToString() ?? "Card Holder"),
                ClassOrDesignation = snapClass,
                SessionName = !string.IsNullOrWhiteSpace(snapSession) ? snapSession : r["SessionName"] as string,
                IssueDate = issueDate,
                ValidUntil = validUntil,
                SchoolName = r["SchoolName"]?.ToString(),
                CancelReason = r["ICP_CancelReason"] as string
            };
        }

        public async Task<IdCardPrintRecord?> GetLatestActiveStudentCardAsync(Guid tenantId, Guid studentId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 1 icp.*, l.ICPL_BatchCode AS BatchCode, ay.AY_Name AS SessionName,
       N'' AS PersonName, N'' AS PersonCode
FROM dbo.IdCardPrints_ICP icp
INNER JOIN dbo.IdCardPrintLogs_ICPL l ON l.ICPL_Id = icp.ICP_BatchId
LEFT JOIN dbo.AcademicYears_AY ay ON ay.AY_Id = icp.ICP_AcademicYearId
WHERE icp.ICP_TenantId = @TenantId AND icp.ICP_PersonId = @StudentId AND icp.ICP_CardType = N'STUDENT' AND LOWER(icp.ICP_Status) <> 'cancelled'
ORDER BY icp.ICP_CreatedAt DESC;";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? MapPrintRecord(r) : null;
        }

        public async Task<(
            List<(Guid Id, string Name, DateTime EndDate, bool IsCurrent)> Sessions,
            List<(Guid Id, string Name)> Courses,
            List<(Guid Id, string Name)> Batches,
            List<string> Sections,
            List<string> Streams,
            List<(Guid Id, string Name)> TransportRoutes,
            List<string> Departments)> GetFilterLookupsAsync(Guid tenantId, Guid? academicYearId)
        {
            var sessions = new List<(Guid, string, DateTime, bool)>();
            var courses = new List<(Guid, string)>();
            var batches = new List<(Guid, string)>();
            var sections = new List<string>();
            var streams = new List<string>();
            var routes = new List<(Guid, string)>();
            var depts = new List<string>();

            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT AY_Id, AY_Name, AY_EndDate, AY_IsCurrent FROM dbo.AcademicYears_AY WHERE AY_TenantId = @TenantId AND AY_IsActive = 1 ORDER BY AY_IsCurrent DESC, AY_StartDate DESC;
SELECT C_Id, C_Name FROM dbo.Courses_C WHERE C_TenantId = @TenantId AND C_DeletedAt IS NULL AND C_Status = 'active' AND C_Name NOT LIKE N'Tst_%' ORDER BY C_Name;
SELECT BT_Id, BT_Name FROM dbo.Batches_BT WHERE BT_TenantId = @TenantId AND BT_Status = 'active' AND (@AyId IS NULL OR BT_AcademicYearId = @AyId) ORDER BY BT_Name;
SELECT DISTINCT LTRIM(RTRIM(BT_SectionName)) AS Sec FROM dbo.Batches_BT WHERE BT_TenantId = @TenantId AND NULLIF(LTRIM(RTRIM(BT_SectionName)), N'') IS NOT NULL ORDER BY Sec;
SELECT DISTINCT LTRIM(RTRIM(Val)) AS Stm FROM (
    SELECT CS_Stream AS Val FROM dbo.CourseSubjects_CS WHERE NULLIF(LTRIM(RTRIM(CS_Stream)), N'') IS NOT NULL
    UNION
    SELECT AA_Stream AS Val FROM dbo.AdmissionApplications_AA WHERE AA_TenantId = @TenantId AND NULLIF(LTRIM(RTRIM(AA_Stream)), N'') IS NOT NULL
) x ORDER BY Stm;
SELECT TR_Id, TR_RouteName FROM dbo.TransportRoutes_TR WHERE TR_TenantId = @TenantId AND TR_IsActive = 1 ORDER BY TR_RouteName;
SELECT DISTINCT D_Name FROM dbo.Departments_D WHERE D_TenantId = @TenantId AND D_IsActive = 1 ORDER BY D_Name;";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AyId", SqlDbType.UniqueIdentifier).Value = academicYearId.HasValue && academicYearId.Value != Guid.Empty ? academicYearId.Value : DBNull.Value;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) sessions.Add(((Guid)r["AY_Id"], r["AY_Name"].ToString()!, Convert.ToDateTime(r["AY_EndDate"]), Convert.ToBoolean(r["AY_IsCurrent"])));
            if (await r.NextResultAsync()) while (await r.ReadAsync()) courses.Add(((Guid)r["C_Id"], r["C_Name"].ToString()!));
            if (await r.NextResultAsync()) while (await r.ReadAsync()) batches.Add(((Guid)r["BT_Id"], r["BT_Name"].ToString()!));
            if (await r.NextResultAsync()) while (await r.ReadAsync()) sections.Add(r["Sec"].ToString()!);
            if (await r.NextResultAsync()) while (await r.ReadAsync()) streams.Add(r["Stm"].ToString()!);
            if (await r.NextResultAsync()) while (await r.ReadAsync()) routes.Add(((Guid)r["TR_Id"], r["TR_RouteName"].ToString()!));
            if (await r.NextResultAsync()) while (await r.ReadAsync()) depts.Add(r["D_Name"].ToString()!);

            return (sessions, courses, batches, sections, streams, routes, depts);
        }

        public async Task<DateTime?> GetAcademicYearEndDateAsync(Guid tenantId, Guid? academicYearId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 1 AY_EndDate
FROM dbo.AcademicYears_AY
WHERE AY_TenantId = @TenantId
  AND (@AyId IS NULL OR AY_Id = @AyId)
ORDER BY CASE WHEN @AyId IS NOT NULL AND AY_Id = @AyId THEN 0 WHEN AY_IsCurrent = 1 THEN 1 ELSE 2 END, AY_EndDate DESC;";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AyId", SqlDbType.UniqueIdentifier).Value = academicYearId.HasValue && academicYearId.Value != Guid.Empty ? academicYearId.Value : DBNull.Value;

            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && res != DBNull.Value ? Convert.ToDateTime(res) : null;
        }

        // ─── Helpers ──────────────────────────────────────────────────────
        private static async Task<string> NextNumberInTranAsync(SqlConnection conn, SqlTransaction tran, Guid tenantId, string prefix)
        {
            using var cmd = new SqlCommand("dbo.USP_NextDocumentNumber", conn, tran);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Prefix", SqlDbType.NVarChar, 20).Value = prefix;
            cmd.Parameters.Add("@Year", SqlDbType.Int).Value = DateTime.UtcNow.Year;
            cmd.Parameters.Add("@PadLength", SqlDbType.Int).Value = 5;
            cmd.Parameters.Add("@UseShortYear", SqlDbType.Bit).Value = false;
            var outParam = new SqlParameter("@NextNumber", SqlDbType.NVarChar, 60) { Direction = ParameterDirection.Output };
            cmd.Parameters.Add(outParam);
            await cmd.ExecuteNonQueryAsync();
            return outParam.Value?.ToString() ?? $"{prefix}-{DateTime.UtcNow:yyyy}-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}";
        }

        private static async Task<Guid> CreateReprintFeeInvoiceInTranAsync(
            SqlConnection conn, SqlTransaction tran, Guid tenantId, Guid studentId, Guid feeCategoryId, decimal amount, string description)
        {
            var invNo = await NextNumberInTranAsync(conn, tran, tenantId, "INV");
            var invId = Guid.NewGuid();
            var today = DateTime.UtcNow.Date;

            using (var ins = conn.CreateCommand())
            {
                ins.Transaction = tran;
                ins.CommandText = @"
INSERT INTO dbo.FeeInvoices_FI
    (FI_Id, FI_TenantId, FI_StudentId, FI_InvoiceNumber, FI_InvoiceDate, FI_DueDate,
     FI_Subtotal, FI_DiscountAmount, FI_TaxAmount, FI_TotalAmount, FI_PaidAmount, FI_BalanceAmount,
     FI_Status, FI_Notes, FI_CreatedAt, FI_UpdatedAt, FI_InvoiceType, FI_BillingPeriod)
VALUES
    (@Id, @TenantId, @StuId, @InvNo, @Today, @Due,
     @Amt, 0, 0, @Amt, 0, @Amt,
     N'unpaid', @Desc, SYSUTCDATETIME(), SYSUTCDATETIME(), N'IDCardReprint', N'One-Time');";
                ins.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = invId;
                ins.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                ins.Parameters.Add("@StuId", SqlDbType.UniqueIdentifier).Value = studentId;
                ins.Parameters.Add("@InvNo", SqlDbType.NVarChar, 50).Value = invNo;
                ins.Parameters.Add("@Today", SqlDbType.Date).Value = today;
                ins.Parameters.Add("@Due", SqlDbType.Date).Value = today.AddDays(7);
                ins.Parameters.Add("@Amt", SqlDbType.Decimal).Value = amount;
                ins.Parameters.Add("@Desc", SqlDbType.NVarChar, -1).Value = description;
                await ins.ExecuteNonQueryAsync();
            }

            using (var item = conn.CreateCommand())
            {
                item.Transaction = tran;
                item.CommandText = @"
INSERT INTO dbo.FeeInvoiceItems_FII
    (FII_Id, FII_InvoiceId, FII_FeeCategoryId, FII_Description, FII_Quantity,
     FII_UnitAmount, FII_DiscountAmount, FII_TaxAmount, FII_TotalAmount)
VALUES
    (NEWID(), @InvId, @CatId, @Desc, 1, @Amt, 0, 0, @Amt);";
                item.Parameters.Add("@InvId", SqlDbType.UniqueIdentifier).Value = invId;
                item.Parameters.Add("@CatId", SqlDbType.UniqueIdentifier).Value = feeCategoryId;
                item.Parameters.Add("@Desc", SqlDbType.NVarChar, 255).Value = description.Length > 250 ? description[..250] : description;
                item.Parameters.Add("@Amt", SqlDbType.Decimal).Value = amount;
                await item.ExecuteNonQueryAsync();
            }

            return invId;
        }

        private static async Task InsertAuditLogAsync(
            SqlConnection conn, SqlTransaction? tran, Guid tenantId, Guid? userId,
            string action, string entityType, Guid entityId, string? oldJson, string? newJson)
        {
            using var cmd = conn.CreateCommand();
            if (tran != null) cmd.Transaction = tran;
            cmd.CommandText = @"
INSERT INTO dbo.AuditLogs_AL
    (AL_Id, AL_TenantId, AL_UserId, AL_Action, AL_EntityType, AL_EntityId, AL_OldValues, AL_NewValues, AL_CreatedAt)
VALUES
    (NEWID(), @TenantId, @UserId, @Action, @EntityType, @EntityId, @OldVal, @NewVal, SYSUTCDATETIME());";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@UserId", SqlDbType.UniqueIdentifier).Value = userId.HasValue && userId.Value != Guid.Empty ? userId.Value : DBNull.Value;
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = action;
            cmd.Parameters.Add("@EntityType", SqlDbType.NVarChar, 100).Value = entityType;
            cmd.Parameters.Add("@EntityId", SqlDbType.UniqueIdentifier).Value = entityId;
            cmd.Parameters.Add("@OldVal", SqlDbType.NVarChar, -1).Value = (object?)oldJson ?? DBNull.Value;
            cmd.Parameters.Add("@NewVal", SqlDbType.NVarChar, -1).Value = (object?)newJson ?? DBNull.Value;
            await cmd.ExecuteNonQueryAsync();
        }

        private static List<string> AddGuidListParams(SqlCommand cmd, string prefix, IReadOnlyCollection<Guid> ids)
        {
            var names = new List<string>(ids.Count);
            int idx = 0;
            foreach (var id in ids)
            {
                var p = $"@{prefix}{idx++}";
                cmd.Parameters.Add(p, SqlDbType.UniqueIdentifier).Value = id;
                names.Add(p);
            }
            return names;
        }

        private static void BindTemplateParams(SqlCommand cmd, IdCardTemplate t, Guid userId)
        {
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = t.ICT_Id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = t.ICT_TenantId;
            cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 150).Value = t.ICT_Name;
            cmd.Parameters.Add("@CardType", SqlDbType.NVarChar, 20).Value = t.ICT_CardType;
            cmd.Parameters.Add("@Orientation", SqlDbType.NVarChar, 20).Value = t.ICT_Orientation;
            cmd.Parameters.Add("@WidthMm", SqlDbType.Decimal).Value = t.ICT_WidthMm;
            cmd.Parameters.Add("@HeightMm", SqlDbType.Decimal).Value = t.ICT_HeightMm;
            cmd.Parameters.Add("@FrontJson", SqlDbType.NVarChar, -1).Value = t.ICT_FrontLayoutJson;
            cmd.Parameters.Add("@BackJson", SqlDbType.NVarChar, -1).Value = (object?)t.ICT_BackLayoutJson ?? DBNull.Value;
            cmd.Parameters.Add("@FrontBg", SqlDbType.NVarChar, 500).Value = (object?)t.ICT_FrontBgUrl ?? DBNull.Value;
            cmd.Parameters.Add("@BackBg", SqlDbType.NVarChar, 500).Value = (object?)t.ICT_BackBgUrl ?? DBNull.Value;
            cmd.Parameters.Add("@Logo", SqlDbType.NVarChar, 500).Value = (object?)t.ICT_LogoUrl ?? DBNull.Value;
            cmd.Parameters.Add("@Sig", SqlDbType.NVarChar, 500).Value = (object?)t.ICT_SignatureUrl ?? DBNull.Value;
            cmd.Parameters.Add("@IsDefault", SqlDbType.Bit).Value = t.ICT_IsDefault;
            cmd.Parameters.Add("@IsActive", SqlDbType.Bit).Value = t.ICT_IsActive;
            cmd.Parameters.Add("@UserId", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
        }

        private static IdCardTemplate MapTemplate(SqlDataReader r) => new()
        {
            ICT_Id = (Guid)r["ICT_Id"],
            ICT_TenantId = (Guid)r["ICT_TenantId"],
            ICT_Name = r["ICT_Name"]?.ToString() ?? string.Empty,
            ICT_CardType = r["ICT_CardType"]?.ToString() ?? IdCardCardTypes.Student,
            ICT_Orientation = r["ICT_Orientation"]?.ToString() ?? "Landscape",
            ICT_WidthMm = Convert.ToDecimal(r["ICT_WidthMm"]),
            ICT_HeightMm = Convert.ToDecimal(r["ICT_HeightMm"]),
            ICT_FrontLayoutJson = r["ICT_FrontLayoutJson"]?.ToString() ?? "{}",
            ICT_BackLayoutJson = r["ICT_BackLayoutJson"] as string,
            ICT_FrontBgUrl = r["ICT_FrontBgUrl"] as string,
            ICT_BackBgUrl = r["ICT_BackBgUrl"] as string,
            ICT_LogoUrl = r["ICT_LogoUrl"] as string,
            ICT_SignatureUrl = r["ICT_SignatureUrl"] as string,
            ICT_IsDefault = Convert.ToBoolean(r["ICT_IsDefault"]),
            ICT_IsActive = Convert.ToBoolean(r["ICT_IsActive"]),
            ICT_CreatedBy = r["ICT_CreatedBy"] as Guid?,
            ICT_UpdatedBy = r["ICT_UpdatedBy"] as Guid?,
            ICT_CreatedAt = Convert.ToDateTime(r["ICT_CreatedAt"]),
            ICT_UpdatedAt = Convert.ToDateTime(r["ICT_UpdatedAt"])
        };

        private static IdCardPrintLog MapPrintLog(SqlDataReader r) => new()
        {
            ICPL_Id = (Guid)r["ICPL_Id"],
            ICPL_TenantId = (Guid)r["ICPL_TenantId"],
            ICPL_BatchCode = r["ICPL_BatchCode"]?.ToString() ?? string.Empty,
            ICPL_CardType = r["ICPL_CardType"]?.ToString() ?? IdCardCardTypes.Student,
            ICPL_TemplateId = (Guid)r["ICPL_TemplateId"],
            TemplateName = r["TemplateName"] as string,
            ICPL_AcademicYearId = r["ICPL_AcademicYearId"] as Guid?,
            AcademicYearName = r["AcademicYearName"] as string,
            ICPL_PrintedBy = r["ICPL_PrintedBy"] as Guid?,
            ICPL_PrintedByName = r["ICPL_PrintedByName"] as string,
            ICPL_PrintedAt = Convert.ToDateTime(r["ICPL_PrintedAt"]),
            ICPL_RequestedCount = Convert.ToInt32(r["ICPL_RequestedCount"]),
            ICPL_ProcessedCount = Convert.ToInt32(r["ICPL_ProcessedCount"]),
            ICPL_SkippedCount = Convert.ToInt32(r["ICPL_SkippedCount"]),
            ICPL_FiltersJson = r["ICPL_FiltersJson"] as string,
            ICPL_OptionsJson = r["ICPL_OptionsJson"] as string,
            ICPL_OutputFilePath = r["ICPL_OutputFilePath"] as string,
            ICPL_OutputMimeType = r["ICPL_OutputMimeType"] as string,
            ICPL_Status = r["ICPL_Status"]?.ToString() ?? "Pending",
            ICPL_ErrorMessage = r["ICPL_ErrorMessage"] as string,
            ICPL_CompletedAt = r["ICPL_CompletedAt"] as DateTime?
        };

        private static IdCardPrintRecord MapPrintRecord(SqlDataReader r) => new()
        {
            ICP_Id = (Guid)r["ICP_Id"],
            ICP_TenantId = (Guid)r["ICP_TenantId"],
            ICP_BatchId = (Guid)r["ICP_BatchId"],
            BatchCode = r["BatchCode"] as string,
            ICP_CardType = r["ICP_CardType"]?.ToString() ?? IdCardCardTypes.Student,
            ICP_PersonId = (Guid)r["ICP_PersonId"],
            ICP_PersonSource = r["ICP_PersonSource"]?.ToString() ?? "Student",
            PersonName = r["PersonName"] as string,
            PersonCode = r["PersonCode"] as string,
            ICP_AcademicYearId = r["ICP_AcademicYearId"] as Guid?,
            SessionName = r["SessionName"] as string,
            ICP_CardNumber = r["ICP_CardNumber"]?.ToString() ?? string.Empty,
            ICP_VerifyToken = r["ICP_VerifyToken"]?.ToString() ?? string.Empty,
            ICP_IssueDate = Convert.ToDateTime(r["ICP_IssueDate"]),
            ICP_ValidUntil = Convert.ToDateTime(r["ICP_ValidUntil"]),
            ICP_ReprintCount = Convert.ToInt32(r["ICP_ReprintCount"]),
            ICP_Reason = r["ICP_Reason"]?.ToString() ?? IdCardReasons.New,
            ICP_ReasonRemarks = r["ICP_ReasonRemarks"] as string,
            ICP_FeeInvoiceId = r["ICP_FeeInvoiceId"] as Guid?,
            ICP_Status = r["ICP_Status"]?.ToString() ?? "Generated",
            ICP_CancelReason = r["ICP_CancelReason"] as string,
            ICP_CancelledAt = r["ICP_CancelledAt"] as DateTime?,
            ICP_SnapshotJson = r["ICP_SnapshotJson"] as string,
            ICP_CreatedAt = Convert.ToDateTime(r["ICP_CreatedAt"])
        };

        private static string? InferStreamFromCourse(string? courseName)
        {
            if (string.IsNullOrWhiteSpace(courseName)) return null;
            if (courseName.Contains("Science", StringComparison.OrdinalIgnoreCase)) return "Science";
            if (courseName.Contains("Commerce", StringComparison.OrdinalIgnoreCase)) return "Commerce";
            if (courseName.Contains("Arts", StringComparison.OrdinalIgnoreCase) || courseName.Contains("Humanities", StringComparison.OrdinalIgnoreCase)) return "Humanities/Arts";
            return null;
        }

        private static string? ExtractJsonStringValue(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            try
            {
                using var doc = JsonDocument.Parse(raw);
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("value", out var v))
                    return v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString();
            }
            catch { }
            return null;
        }

        private static bool ExtractJsonBoolValue(string? raw, bool fallback)
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            try
            {
                using var doc = JsonDocument.Parse(raw);
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("value", out var v))
                {
                    if (v.ValueKind == JsonValueKind.True) return true;
                    if (v.ValueKind == JsonValueKind.False) return false;
                    if (bool.TryParse(v.ToString(), out var b)) return b;
                }
            }
            catch { }
            return fallback;
        }
    }
}
