using System;
using System.Collections.Generic;
using System.Data;
using System.Text.Json;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.DAL.Interfaces;
using IMS.Models.Common;
using System.Data.SqlClient;

namespace IMS.DAL
{
    public class TenantWebsiteDAL : ITenantWebsiteDAL
    {
        private readonly DBHelper _dbHelper;
        private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

        public TenantWebsiteDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public async Task<TenantWebsiteSettingsModel> GetByTenantIdAsync(Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_TenantWebsite_Get", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return MapSettings(reader, tenantId);
            }

            return BuildFallback(tenantId);
        }

        public async Task<PublicWebsiteHomeViewModel> GetPublicHomeDataAsync(Guid tenantId)
        {
            var vm = new PublicWebsiteHomeViewModel
            {
                Settings = BuildFallback(tenantId)
            };

            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_TenantWebsite_GetPublicHome", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();

            if (await reader.ReadAsync())
            {
                vm.Settings = MapSettings(reader, tenantId);
            }

            if (await reader.NextResultAsync())
            {
                while (await reader.ReadAsync())
                {
                    vm.Notices.Add(new PublicNoticeItem
                    {
                        Id = reader["Id"] != DBNull.Value ? (Guid)reader["Id"] : Guid.Empty,
                        Title = reader["Title"]?.ToString() ?? string.Empty,
                        Content = reader["Content"]?.ToString() ?? string.Empty,
                        Category = reader["Category"]?.ToString(),
                        PublishedAt = reader["PublishedAt"] != DBNull.Value ? Convert.ToDateTime(reader["PublishedAt"]) : null
                    });
                }
            }

            return vm;
        }

        public async Task<PublicWebsiteHomeViewModel> GetPublicNoticesAsync(Guid tenantId)
        {
            var vm = new PublicWebsiteHomeViewModel
            {
                Settings = BuildFallback(tenantId)
            };

            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_TenantWebsite_GetPublicNotices", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();

            if (await reader.ReadAsync())
            {
                vm.Settings = MapSettings(reader, tenantId);
            }

            if (await reader.NextResultAsync())
            {
                while (await reader.ReadAsync())
                {
                    vm.Notices.Add(new PublicNoticeItem
                    {
                        Id = reader["Id"] != DBNull.Value ? (Guid)reader["Id"] : Guid.Empty,
                        Title = reader["Title"]?.ToString() ?? string.Empty,
                        Content = reader["Content"]?.ToString() ?? string.Empty,
                        Category = reader["Category"]?.ToString(),
                        PublishedAt = reader["PublishedAt"] != DBNull.Value ? Convert.ToDateTime(reader["PublishedAt"]) : null
                    });
                }
            }

            return vm;
        }

        public async Task<PublicWebsiteAcademicsViewModel> GetPublicAcademicsAsync(Guid tenantId)
        {
            var vm = new PublicWebsiteAcademicsViewModel
            {
                Settings = BuildFallback(tenantId)
            };

            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_TenantWebsite_GetPublicAcademics", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();

            if (await reader.ReadAsync())
            {
                vm.Settings = MapSettings(reader, tenantId);
            }

            if (await reader.NextResultAsync() && await reader.ReadAsync())
            {
                var ay = reader["AcademicYearName"]?.ToString();
                if (!string.IsNullOrWhiteSpace(ay)) vm.AcademicYearName = ay;
            }

            if (await reader.NextResultAsync())
            {
                while (await reader.ReadAsync())
                {
                    vm.Courses.Add(new PublicCourseItem
                    {
                        Id = reader["Id"] != DBNull.Value ? (Guid)reader["Id"] : Guid.Empty,
                        Name = reader["Name"]?.ToString() ?? string.Empty,
                        Code = reader["Code"]?.ToString(),
                        Description = reader["Description"]?.ToString()
                    });
                }
            }

            if (await reader.NextResultAsync())
            {
                while (await reader.ReadAsync())
                {
                    vm.Subjects.Add(new PublicSubjectItem
                    {
                        Id = reader["Id"] != DBNull.Value ? (Guid)reader["Id"] : Guid.Empty,
                        Name = reader["Name"]?.ToString() ?? string.Empty,
                        Code = reader["Code"]?.ToString(),
                        Description = reader["Description"]?.ToString()
                    });
                }
            }

            return vm;
        }

        public async Task<bool> UpsertAsync(TenantWebsiteSettingsModel m)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_TenantWebsite_Upsert", conn);

            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = m.TWS_TenantId;
            cmd.Parameters.Add("@SchoolName", SqlDbType.NVarChar, 200).Value = m.TWS_SchoolName;
            cmd.Parameters.Add("@ShortName", SqlDbType.NVarChar, 60).Value = (object?)m.TWS_ShortName ?? DBNull.Value;
            cmd.Parameters.Add("@Tagline", SqlDbType.NVarChar, 300).Value = (object?)m.TWS_Tagline ?? DBNull.Value;
            cmd.Parameters.Add("@LogoUrl", SqlDbType.NVarChar, 500).Value = (object?)m.TWS_LogoUrl ?? DBNull.Value;
            cmd.Parameters.Add("@HeroBadge", SqlDbType.NVarChar, 150).Value = (object?)m.TWS_HeroBadge ?? DBNull.Value;
            cmd.Parameters.Add("@HeroTitle", SqlDbType.NVarChar, 250).Value = (object?)m.TWS_HeroTitle ?? DBNull.Value;
            cmd.Parameters.Add("@HeroSubtitle", SqlDbType.NVarChar, 600).Value = (object?)m.TWS_HeroSubtitle ?? DBNull.Value;
            cmd.Parameters.Add("@HeroImageUrl", SqlDbType.NVarChar, 500).Value = (object?)m.TWS_HeroImageUrl ?? DBNull.Value;
            cmd.Parameters.Add("@AboutLabel", SqlDbType.NVarChar, 100).Value = (object?)m.TWS_AboutLabel ?? DBNull.Value;
            cmd.Parameters.Add("@AboutTitle", SqlDbType.NVarChar, 250).Value = (object?)m.TWS_AboutTitle ?? DBNull.Value;
            cmd.Parameters.Add("@AboutDescription", SqlDbType.NVarChar, -1).Value = (object?)m.TWS_AboutDescription ?? DBNull.Value;
            cmd.Parameters.Add("@Stat1Value", SqlDbType.NVarChar, 40).Value = (object?)m.TWS_Stat1Value ?? DBNull.Value;
            cmd.Parameters.Add("@Stat1Label", SqlDbType.NVarChar, 100).Value = (object?)m.TWS_Stat1Label ?? DBNull.Value;
            cmd.Parameters.Add("@Stat2Value", SqlDbType.NVarChar, 40).Value = (object?)m.TWS_Stat2Value ?? DBNull.Value;
            cmd.Parameters.Add("@Stat2Label", SqlDbType.NVarChar, 100).Value = (object?)m.TWS_Stat2Label ?? DBNull.Value;
            cmd.Parameters.Add("@Stat3Value", SqlDbType.NVarChar, 40).Value = (object?)m.TWS_Stat3Value ?? DBNull.Value;
            cmd.Parameters.Add("@Stat3Label", SqlDbType.NVarChar, 100).Value = (object?)m.TWS_Stat3Label ?? DBNull.Value;
            cmd.Parameters.Add("@Stat4Value", SqlDbType.NVarChar, 40).Value = (object?)m.TWS_Stat4Value ?? DBNull.Value;
            cmd.Parameters.Add("@Stat4Label", SqlDbType.NVarChar, 100).Value = (object?)m.TWS_Stat4Label ?? DBNull.Value;
            cmd.Parameters.Add("@Address", SqlDbType.NVarChar, 500).Value = (object?)m.TWS_Address ?? DBNull.Value;
            cmd.Parameters.Add("@CityStatePin", SqlDbType.NVarChar, 250).Value = (object?)m.TWS_CityStatePin ?? DBNull.Value;
            cmd.Parameters.Add("@OfficeHours", SqlDbType.NVarChar, 200).Value = (object?)m.TWS_OfficeHours ?? DBNull.Value;
            cmd.Parameters.Add("@PrimaryPhone", SqlDbType.NVarChar, 60).Value = (object?)m.TWS_PrimaryPhone ?? DBNull.Value;
            cmd.Parameters.Add("@SecondaryPhone", SqlDbType.NVarChar, 60).Value = (object?)m.TWS_SecondaryPhone ?? DBNull.Value;
            cmd.Parameters.Add("@PrimaryEmail", SqlDbType.NVarChar, 150).Value = (object?)m.TWS_PrimaryEmail ?? DBNull.Value;
            cmd.Parameters.Add("@AdmissionsEmail", SqlDbType.NVarChar, 150).Value = (object?)m.TWS_AdmissionsEmail ?? DBNull.Value;
            cmd.Parameters.Add("@MapEmbedUrl", SqlDbType.NVarChar, 800).Value = (object?)m.TWS_MapEmbedUrl ?? DBNull.Value;
            cmd.Parameters.Add("@MapLocationLabel", SqlDbType.NVarChar, 250).Value = (object?)m.TWS_MapLocationLabel ?? DBNull.Value;
            cmd.Parameters.Add("@FacebookUrl", SqlDbType.NVarChar, 400).Value = (object?)m.TWS_FacebookUrl ?? DBNull.Value;
            cmd.Parameters.Add("@InstagramUrl", SqlDbType.NVarChar, 400).Value = (object?)m.TWS_InstagramUrl ?? DBNull.Value;
            cmd.Parameters.Add("@YoutubeUrl", SqlDbType.NVarChar, 400).Value = (object?)m.TWS_YoutubeUrl ?? DBNull.Value;
            cmd.Parameters.Add("@LinkedInUrl", SqlDbType.NVarChar, 400).Value = (object?)m.TWS_LinkedInUrl ?? DBNull.Value;
            cmd.Parameters.Add("@CampusVideoUrl", SqlDbType.NVarChar, 500).Value = (object?)m.TWS_CampusVideoUrl ?? DBNull.Value;
            cmd.Parameters.Add("@ShowCampusVideo", SqlDbType.Bit).Value = m.TWS_ShowCampusVideo;
            cmd.Parameters.Add("@GalleryJson", SqlDbType.NVarChar, -1).Value = (object?)m.TWS_GalleryJson ?? DBNull.Value;
            cmd.Parameters.Add("@CtaTitle", SqlDbType.NVarChar, 250).Value = (object?)m.TWS_CtaTitle ?? DBNull.Value;
            cmd.Parameters.Add("@CtaSubtitle", SqlDbType.NVarChar, 400).Value = (object?)m.TWS_CtaSubtitle ?? DBNull.Value;

            await conn.OpenAsync();
            var scalar = await cmd.ExecuteScalarAsync();
            return scalar != null && Convert.ToInt32(scalar) > 0;
        }

        private static TenantWebsiteSettingsModel MapSettings(SqlDataReader r, Guid fallbackTenantId)
        {
            var galleryJson = GetStr(r, "TWS_GalleryJson");
            var items = new List<WebsiteGalleryItem>();
            if (!string.IsNullOrWhiteSpace(galleryJson))
            {
                try
                {
                    items = JsonSerializer.Deserialize<List<WebsiteGalleryItem>>(galleryJson, JsonOpts) ?? new();
                }
                catch { }
            }

            return new TenantWebsiteSettingsModel
            {
                TWS_Id = r["TWS_Id"] != DBNull.Value ? (Guid)r["TWS_Id"] : Guid.NewGuid(),
                TWS_TenantId = r["TWS_TenantId"] != DBNull.Value ? (Guid)r["TWS_TenantId"] : fallbackTenantId,
                TWS_SchoolName = GetStr(r, "TWS_SchoolName") ?? "School Management System",
                TWS_ShortName = GetStr(r, "TWS_ShortName"),
                TWS_Tagline = GetStr(r, "TWS_Tagline"),
                TWS_LogoUrl = GetStr(r, "TWS_LogoUrl"),
                TWS_HeroBadge = GetStr(r, "TWS_HeroBadge"),
                TWS_HeroTitle = GetStr(r, "TWS_HeroTitle"),
                TWS_HeroSubtitle = GetStr(r, "TWS_HeroSubtitle"),
                TWS_HeroImageUrl = GetStr(r, "TWS_HeroImageUrl"),
                TWS_AboutLabel = GetStr(r, "TWS_AboutLabel"),
                TWS_AboutTitle = GetStr(r, "TWS_AboutTitle"),
                TWS_AboutDescription = GetStr(r, "TWS_AboutDescription"),
                TWS_Stat1Value = GetStr(r, "TWS_Stat1Value"),
                TWS_Stat1Label = GetStr(r, "TWS_Stat1Label"),
                TWS_Stat2Value = GetStr(r, "TWS_Stat2Value"),
                TWS_Stat2Label = GetStr(r, "TWS_Stat2Label"),
                TWS_Stat3Value = GetStr(r, "TWS_Stat3Value"),
                TWS_Stat3Label = GetStr(r, "TWS_Stat3Label"),
                TWS_Stat4Value = GetStr(r, "TWS_Stat4Value"),
                TWS_Stat4Label = GetStr(r, "TWS_Stat4Label"),
                TWS_Address = GetStr(r, "TWS_Address"),
                TWS_CityStatePin = GetStr(r, "TWS_CityStatePin"),
                TWS_OfficeHours = GetStr(r, "TWS_OfficeHours"),
                TWS_PrimaryPhone = GetStr(r, "TWS_PrimaryPhone"),
                TWS_SecondaryPhone = GetStr(r, "TWS_SecondaryPhone"),
                TWS_PrimaryEmail = GetStr(r, "TWS_PrimaryEmail"),
                TWS_AdmissionsEmail = GetStr(r, "TWS_AdmissionsEmail"),
                TWS_MapEmbedUrl = GetStr(r, "TWS_MapEmbedUrl"),
                TWS_MapLocationLabel = GetStr(r, "TWS_MapLocationLabel"),
                TWS_FacebookUrl = GetStr(r, "TWS_FacebookUrl"),
                TWS_InstagramUrl = GetStr(r, "TWS_InstagramUrl"),
                TWS_YoutubeUrl = GetStr(r, "TWS_YoutubeUrl"),
                TWS_LinkedInUrl = GetStr(r, "TWS_LinkedInUrl"),
                TWS_CampusVideoUrl = GetStr(r, "TWS_CampusVideoUrl"),
                TWS_ShowCampusVideo = r["TWS_ShowCampusVideo"] != DBNull.Value && Convert.ToBoolean(r["TWS_ShowCampusVideo"]),
                TWS_GalleryJson = galleryJson,
                GalleryItems = items,
                TWS_CtaTitle = GetStr(r, "TWS_CtaTitle"),
                TWS_CtaSubtitle = GetStr(r, "TWS_CtaSubtitle"),
                TWS_IsActive = r["TWS_IsActive"] == DBNull.Value || Convert.ToBoolean(r["TWS_IsActive"]),
                TWS_UpdatedAt = r["TWS_UpdatedAt"] != DBNull.Value ? Convert.ToDateTime(r["TWS_UpdatedAt"]) : null
            };
        }

        private static string? GetStr(SqlDataReader r, string col)
        {
            var val = r[col];
            return val == DBNull.Value ? null : val?.ToString();
        }

        private static TenantWebsiteSettingsModel BuildFallback(Guid tenantId) => new()
        {
            TWS_TenantId = tenantId,
            TWS_SchoolName = "School Management System",
            TWS_Tagline = "Structured academics and connected campus operations.",
            TWS_HeroBadge = "Admissions Open",
            TWS_HeroTitle = "Every student's academic journey, organized clearly.",
            TWS_HeroSubtitle = "Connecting admissions, academics, attendance, examinations, fees, and campus portals in one platform."
        };
    }
}
