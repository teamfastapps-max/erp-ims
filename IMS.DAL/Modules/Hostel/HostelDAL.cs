using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.Models.Modules.Hostel;

namespace IMS.DAL.Modules.Hostel
{
    public class HostelDAL : IHostelDAL
    {
        private readonly DBHelper _db;
        public HostelDAL(DBHelper db) => _db = db;

        // ─── Settings & Dashboard ────────────────────────────────────────────
        public async Task<HostelSettings> GetSettingsAsync(Guid tenantId)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT TOP 1 * FROM dbo.HostelSettings_HST WHERE HST_TenantId = @T;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync())
            {
                return new HostelSettings
                {
                    TenantId = (Guid)r["HST_TenantId"],
                    HostelName = r["HST_HostelName"].ToString() ?? "IMS Residential Hostel",
                    Address = r["HST_Address"] as string,
                    Phone = r["HST_Phone"] as string,
                    Email = r["HST_Email"] as string,
                    LogoPath = r["HST_LogoPath"] as string,
                    CurrencySymbol = r["HST_CurrencySymbol"].ToString() ?? "INR",
                    TaxPercent = Convert.ToDecimal(r["HST_TaxPercent"]),
                    InvoicePrefix = r["HST_InvoicePrefix"].ToString() ?? "INV",
                    LateFeePerDay = Convert.ToDecimal(r["HST_LateFeePerDay"]),
                    DueDays = Convert.ToInt32(r["HST_DueDays"])
                };
            }
            return new HostelSettings { TenantId = tenantId };
        }

        public async Task SaveSettingsAsync(Guid tenantId, HostelSettings s)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
MERGE dbo.HostelSettings_HST AS tgt
USING (SELECT @T AS T) AS src ON (tgt.HST_TenantId = src.T)
WHEN MATCHED THEN UPDATE SET
    HST_HostelName=@Name, HST_Address=@Addr, HST_Phone=@Phone, HST_Email=@Email, HST_LogoPath=@Logo,
    HST_CurrencySymbol=@Curr, HST_TaxPercent=@Tax, HST_InvoicePrefix=@Prefix, HST_LateFeePerDay=@Late, HST_DueDays=@Due, HST_UpdatedAt=SYSUTCDATETIME()
WHEN NOT MATCHED THEN INSERT
    (HST_TenantId, HST_HostelName, HST_Address, HST_Phone, HST_Email, HST_LogoPath, HST_CurrencySymbol, HST_TaxPercent, HST_InvoicePrefix, HST_LateFeePerDay, HST_DueDays)
    VALUES (@T, @Name, @Addr, @Phone, @Email, @Logo, @Curr, @Tax, @Prefix, @Late, @Due);";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 200).Value = s.HostelName.Trim();
            cmd.Parameters.Add("@Addr", SqlDbType.NVarChar, 400).Value = (object?)s.Address ?? DBNull.Value;
            cmd.Parameters.Add("@Phone", SqlDbType.NVarChar, 40).Value = (object?)s.Phone ?? DBNull.Value;
            cmd.Parameters.Add("@Email", SqlDbType.NVarChar, 150).Value = (object?)s.Email ?? DBNull.Value;
            cmd.Parameters.Add("@Logo", SqlDbType.NVarChar, 300).Value = (object?)s.LogoPath ?? DBNull.Value;
            cmd.Parameters.Add("@Curr", SqlDbType.NVarChar, 12).Value = string.IsNullOrWhiteSpace(s.CurrencySymbol) ? "INR" : s.CurrencySymbol.Trim();
            cmd.Parameters.Add("@Tax", SqlDbType.Decimal).Value = s.TaxPercent;
            cmd.Parameters.Add("@Prefix", SqlDbType.NVarChar, 20).Value = string.IsNullOrWhiteSpace(s.InvoicePrefix) ? "INV" : s.InvoicePrefix.Trim().ToUpperInvariant();
            cmd.Parameters.Add("@Late", SqlDbType.Decimal).Value = s.LateFeePerDay;
            cmd.Parameters.Add("@Due", SqlDbType.Int).Value = s.DueDays <= 0 ? 10 : s.DueDays;
            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task<HostelDashboardDto> GetDashboardAsync(Guid tenantId)
        {
            var d = new HostelDashboardDto();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT
    (SELECT COUNT(1) FROM dbo.HostelBeds_HBD WHERE HBD_TenantId=@T) AS TotalBeds,
    (SELECT COUNT(1) FROM dbo.HostelBeds_HBD WHERE HBD_TenantId=@T AND HBD_Status=N'OCCUPIED') AS OccupiedBeds,
    (SELECT COUNT(1) FROM dbo.HostelBeds_HBD WHERE HBD_TenantId=@T AND HBD_Status=N'AVAILABLE') AS VacantBeds,
    (SELECT COUNT(1) FROM dbo.HostelBeds_HBD WHERE HBD_TenantId=@T AND HBD_Status=N'MAINTENANCE') AS MaintBeds,
    (SELECT COUNT(1) FROM dbo.HostelApplications_HA WHERE HA_TenantId=@T AND HA_Status=N'PENDING') AS PendApps,
    (SELECT COUNT(1) FROM dbo.HostelStudents_HS WHERE HS_TenantId=@T AND HS_Status=N'ACTIVE') AS ActiveRes,
    ISNULL((SELECT SUM(HP_Amount) FROM dbo.HostelPayments_HP WHERE HP_TenantId=@T AND YEAR(HP_PaidAt)=YEAR(SYSUTCDATETIME()) AND MONTH(HP_PaidAt)=MONTH(SYSUTCDATETIME())), 0) AS MonthColl,
    ISNULL((SELECT SUM(HI_Balance) FROM dbo.HostelInvoices_HI WHERE HI_TenantId=@T AND HI_Status IN (N'UNPAID',N'PARTIAL',N'OVERDUE') AND HI_Balance > 0), 0) AS OutDues;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync())
            {
                d.TotalBeds = Convert.ToInt32(r["TotalBeds"]);
                d.OccupiedBeds = Convert.ToInt32(r["OccupiedBeds"]);
                d.VacantBeds = Convert.ToInt32(r["VacantBeds"]);
                d.MaintenanceBeds = Convert.ToInt32(r["MaintBeds"]);
                d.PendingApplications = Convert.ToInt32(r["PendApps"]);
                d.ActiveResidents = Convert.ToInt32(r["ActiveRes"]);
                d.MonthlyCollection = Convert.ToDecimal(r["MonthColl"]);
                d.OutstandingDues = Convert.ToDecimal(r["OutDues"]);
            }
            d.Blocks = await GetBlocksAsync(tenantId);
            return d;
        }

        // ─── Blocks, Rooms, Beds ─────────────────────────────────────────────
        public async Task<List<HostelBlock>> GetBlocksAsync(Guid tenantId)
        {
            var list = new List<HostelBlock>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT b.*,
       (SELECT COUNT(1) FROM dbo.HostelRooms_HR r WHERE r.HR_BlockId=b.HB_Id) AS RoomCnt,
       (SELECT COUNT(1) FROM dbo.HostelBeds_HBD bd INNER JOIN dbo.HostelRooms_HR r ON r.HR_Id=bd.HBD_RoomId WHERE r.HR_BlockId=b.HB_Id) AS TotalBeds,
       (SELECT COUNT(1) FROM dbo.HostelBeds_HBD bd INNER JOIN dbo.HostelRooms_HR r ON r.HR_Id=bd.HBD_RoomId WHERE r.HR_BlockId=b.HB_Id AND bd.HBD_Status=N'OCCUPIED') AS OccBeds
FROM dbo.HostelBlocks_HB b
WHERE b.HB_TenantId=@T AND b.HB_IsActive=1
ORDER BY b.HB_Name;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new HostelBlock
                {
                    Id = (Guid)r["HB_Id"],
                    TenantId = (Guid)r["HB_TenantId"],
                    Name = r["HB_Name"].ToString() ?? string.Empty,
                    GenderType = r["HB_GenderType"].ToString() ?? "BOYS",
                    Address = r["HB_Address"] as string,
                    IsActive = Convert.ToBoolean(r["HB_IsActive"]),
                    RoomCount = Convert.ToInt32(r["RoomCnt"]),
                    TotalBeds = Convert.ToInt32(r["TotalBeds"]),
                    OccupiedBeds = Convert.ToInt32(r["OccBeds"])
                });
            }
            return list;
        }

        public async Task<Guid> SaveBlockAsync(Guid tenantId, HostelBlock block, Guid actorId, string? actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                Guid id = block.Id == Guid.Empty ? Guid.NewGuid() : block.Id;
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tran;
                if (block.Id == Guid.Empty)
                {
                    cmd.CommandText = "INSERT INTO dbo.HostelBlocks_HB (HB_Id, HB_TenantId, HB_Name, HB_GenderType, HB_Address, HB_IsActive) VALUES (@Id, @T, @Name, @Gender, @Addr, 1);";
                }
                else
                {
                    cmd.CommandText = "UPDATE dbo.HostelBlocks_HB SET HB_Name=@Name, HB_GenderType=@Gender, HB_Address=@Addr, HB_IsActive=@Act, HB_UpdatedAt=SYSUTCDATETIME() WHERE HB_Id=@Id AND HB_TenantId=@T;";
                }
                cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 120).Value = block.Name.Trim();
                cmd.Parameters.Add("@Gender", SqlDbType.NVarChar, 20).Value = block.GenderType.Trim().ToUpperInvariant();
                cmd.Parameters.Add("@Addr", SqlDbType.NVarChar, 300).Value = (object?)block.Address ?? DBNull.Value;
                cmd.Parameters.Add("@Act", SqlDbType.Bit).Value = block.IsActive;
                await cmd.ExecuteNonQueryAsync();

                await InsertAuditAsync(conn, tran, tenantId, actorId, actorName, block.Id == Guid.Empty ? "BlockCreated" : "BlockUpdated", "HostelBlock", id, new { block.Name, block.GenderType });
                tran.Commit();
                return id;
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<bool> DeleteBlockIfEmptyAsync(Guid tenantId, Guid id)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
IF EXISTS (SELECT 1 FROM dbo.HostelRooms_HR WHERE HR_TenantId=@T AND HR_BlockId=@Id)
    SELECT 0;
ELSE
BEGIN
    DELETE FROM dbo.HostelBlocks_HB WHERE HB_TenantId=@T AND HB_Id=@Id;
    SELECT @@ROWCOUNT;
END";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            await conn.OpenAsync();
            return Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0;
        }

        public async Task<HostelPagedResult<HostelRoom>> GetRoomsAsync(Guid tenantId, Guid? blockId, string? type, string? status, HostelPagedQuery query)
        {
            var res = new HostelPagedResult<HostelRoom> { Page = Math.Max(1, query.Page), PageSize = Math.Clamp(query.PageSize, 1, 200) };
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();

            string orderCol = (query.SortBy ?? "").ToLowerInvariant() switch
            {
                "rent" => "r.HR_MonthlyRent",
                "type" => "r.HR_Type",
                "floor" => "r.HR_Floor",
                _ => "b.HB_Name, r.HR_RoomNo"
            };
            string dir = query.SortDesc && orderCol.IndexOf(',') < 0 ? "DESC" : "ASC";

            cmd.CommandText = $@"
SELECT COUNT(1) FROM dbo.HostelRooms_HR r
INNER JOIN dbo.HostelBlocks_HB b ON b.HB_Id=r.HR_BlockId
WHERE r.HR_TenantId=@T
  AND (@Blk IS NULL OR r.HR_BlockId=@Blk)
  AND (@Type IS NULL OR r.HR_Type=@Type)
  AND (@Status IS NULL OR r.HR_Status=@Status)
  AND (@Q IS NULL OR r.HR_RoomNo LIKE N'%' + @Q + N'%' OR b.HB_Name LIKE N'%' + @Q + N'%');

SELECT r.*, b.HB_Name, b.HB_GenderType
FROM dbo.HostelRooms_HR r
INNER JOIN dbo.HostelBlocks_HB b ON b.HB_Id=r.HR_BlockId
WHERE r.HR_TenantId=@T
  AND (@Blk IS NULL OR r.HR_BlockId=@Blk)
  AND (@Type IS NULL OR r.HR_Type=@Type)
  AND (@Status IS NULL OR r.HR_Status=@Status)
  AND (@Q IS NULL OR r.HR_RoomNo LIKE N'%' + @Q + N'%' OR b.HB_Name LIKE N'%' + @Q + N'%')
ORDER BY {orderCol} {dir}
OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Blk", SqlDbType.UniqueIdentifier).Value = (object?)blockId ?? DBNull.Value;
            cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(type) ? DBNull.Value : type;
            cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = string.IsNullOrWhiteSpace(status) ? DBNull.Value : status;
            cmd.Parameters.Add("@Q", SqlDbType.NVarChar, 100).Value = string.IsNullOrWhiteSpace(query.Search) ? DBNull.Value : query.Search.Trim();
            cmd.Parameters.Add("@Skip", SqlDbType.Int).Value = (res.Page - 1) * res.PageSize;
            cmd.Parameters.Add("@Take", SqlDbType.Int).Value = res.PageSize;

            await conn.OpenAsync();
            using (var r = await cmd.ExecuteReaderAsync())
            {
                if (await r.ReadAsync()) res.TotalCount = Convert.ToInt32(r[0]);
                if (await r.NextResultAsync())
                {
                    while (await r.ReadAsync())
                    {
                        res.Items.Add(new HostelRoom
                        {
                            Id = (Guid)r["HR_Id"],
                            TenantId = (Guid)r["HR_TenantId"],
                            BlockId = (Guid)r["HR_BlockId"],
                            BlockName = r["HB_Name"].ToString() ?? string.Empty,
                            GenderType = r["HB_GenderType"].ToString() ?? string.Empty,
                            RoomNo = r["HR_RoomNo"].ToString() ?? string.Empty,
                            Type = r["HR_Type"].ToString() ?? "Double",
                            Capacity = Convert.ToInt32(r["HR_Capacity"]),
                            Floor = Convert.ToInt32(r["HR_Floor"]),
                            MonthlyRent = Convert.ToDecimal(r["HR_MonthlyRent"]),
                            Status = r["HR_Status"].ToString() ?? "AVAILABLE"
                        });
                    }
                }
            }

            if (res.Items.Count > 0)
            {
                var roomIds = res.Items.Select(x => x.Id).ToHashSet();
                using var bCmd = conn.CreateCommand();
                bCmd.CommandText = @"
SELECT bd.*, s.HS_Id, s.HS_FullName, s.HS_StudentCode
FROM dbo.HostelBeds_HBD bd
LEFT JOIN dbo.HostelStudents_HS s ON s.HS_BedId=bd.HBD_Id AND s.HS_Status=N'ACTIVE'
WHERE bd.HBD_TenantId=@T
ORDER BY bd.HBD_BedNo;";
                bCmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                using var br = await bCmd.ExecuteReaderAsync();
                while (await br.ReadAsync())
                {
                    var rid = (Guid)br["HBD_RoomId"];
                    if (!roomIds.Contains(rid)) continue;
                    var rm = res.Items.First(x => x.Id == rid);
                    rm.Beds.Add(new HostelBed
                    {
                        Id = (Guid)br["HBD_Id"],
                        TenantId = (Guid)br["HBD_TenantId"],
                        RoomId = rid,
                        RoomNo = rm.RoomNo,
                        BlockName = rm.BlockName,
                        RoomType = rm.Type,
                        RoomMonthlyRent = rm.MonthlyRent,
                        BedNo = br["HBD_BedNo"].ToString() ?? string.Empty,
                        Status = br["HBD_Status"].ToString() ?? "AVAILABLE",
                        OccupantStudentId = br["HS_Id"] as Guid?,
                        OccupantName = br["HS_FullName"] as string,
                        OccupantCode = br["HS_StudentCode"] as string
                    });
                }
            }

            return res;
        }

        public async Task<Guid> SaveRoomAsync(Guid tenantId, HostelRoom room, Guid actorId, string? actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                bool isNew = room.Id == Guid.Empty;
                Guid id = isNew ? Guid.NewGuid() : room.Id;
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    if (isNew)
                    {
                        cmd.CommandText = @"
INSERT INTO dbo.HostelRooms_HR (HR_Id, HR_TenantId, HR_BlockId, HR_RoomNo, HR_Type, HR_Capacity, HR_Floor, HR_MonthlyRent, HR_Status)
VALUES (@Id, @T, @Blk, @No, @Type, @Cap, @Floor, @Rent, @Status);";
                    }
                    else
                    {
                        cmd.CommandText = @"
UPDATE dbo.HostelRooms_HR
SET HR_BlockId=@Blk, HR_RoomNo=@No, HR_Type=@Type, HR_Capacity=@Cap, HR_Floor=@Floor, HR_MonthlyRent=@Rent, HR_Status=@Status, HR_UpdatedAt=SYSUTCDATETIME()
WHERE HR_Id=@Id AND HR_TenantId=@T;";
                    }
                    cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                    cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    cmd.Parameters.Add("@Blk", SqlDbType.UniqueIdentifier).Value = room.BlockId;
                    cmd.Parameters.Add("@No", SqlDbType.NVarChar, 30).Value = room.RoomNo.Trim();
                    cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 30).Value = room.Type;
                    cmd.Parameters.Add("@Cap", SqlDbType.Int).Value = room.Capacity;
                    cmd.Parameters.Add("@Floor", SqlDbType.Int).Value = room.Floor;
                    cmd.Parameters.Add("@Rent", SqlDbType.Decimal).Value = room.MonthlyRent;
                    cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = room.Status ?? "AVAILABLE";
                    await cmd.ExecuteNonQueryAsync();
                }

                // Auto-create beds when adding a new room (A, B, C...)
                if (isNew)
                {
                    for (int i = 0; i < room.Capacity; i++)
                    {
                        string bedNo = i < 26 ? ((char)('A' + i)).ToString() : "B" + (i + 1);
                        using var bc = conn.CreateCommand();
                        bc.Transaction = tran;
                        bc.CommandText = "INSERT INTO dbo.HostelBeds_HBD (HBD_Id, HBD_TenantId, HBD_RoomId, HBD_BedNo, HBD_Status) VALUES (NEWID(), @T, @R, @No, N'AVAILABLE');";
                        bc.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                        bc.Parameters.Add("@R", SqlDbType.UniqueIdentifier).Value = id;
                        bc.Parameters.Add("@No", SqlDbType.NVarChar, 20).Value = bedNo;
                        await bc.ExecuteNonQueryAsync();
                    }
                }

                await InsertAuditAsync(conn, tran, tenantId, actorId, actorName, isNew ? "RoomCreated" : "RoomUpdated", "HostelRoom", id, new { room.RoomNo, room.Type, room.Capacity });
                tran.Commit();
                return id;
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<List<HostelBed>> GetAvailableBedsAsync(Guid tenantId, Guid? blockId = null, string? roomType = null)
        {
            var list = new List<HostelBed>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT bd.*, r.HR_RoomNo, r.HR_Type, r.HR_MonthlyRent, b.HB_Name
FROM dbo.HostelBeds_HBD bd
INNER JOIN dbo.HostelRooms_HR r ON r.HR_Id=bd.HBD_RoomId
INNER JOIN dbo.HostelBlocks_HB b ON b.HB_Id=r.HR_BlockId
WHERE bd.HBD_TenantId=@T
  AND bd.HBD_Status=N'AVAILABLE'
  AND r.HR_Status<>N'MAINTENANCE'
  AND b.HB_IsActive=1
  AND (@Blk IS NULL OR b.HB_Id=@Blk)
  AND (@Type IS NULL OR r.HR_Type=@Type)
ORDER BY b.HB_Name, r.HR_RoomNo, bd.HBD_BedNo;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Blk", SqlDbType.UniqueIdentifier).Value = (object?)blockId ?? DBNull.Value;
            cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(roomType) ? DBNull.Value : roomType;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new HostelBed
                {
                    Id = (Guid)r["HBD_Id"],
                    TenantId = tenantId,
                    RoomId = (Guid)r["HBD_RoomId"],
                    RoomNo = r["HR_RoomNo"].ToString() ?? string.Empty,
                    BlockName = r["HB_Name"].ToString() ?? string.Empty,
                    RoomType = r["HR_Type"].ToString() ?? string.Empty,
                    RoomMonthlyRent = Convert.ToDecimal(r["HR_MonthlyRent"]),
                    BedNo = r["HBD_BedNo"].ToString() ?? string.Empty,
                    Status = r["HBD_Status"].ToString() ?? "AVAILABLE"
                });
            }
            return list;
        }

        public async Task<bool> UpdateBedStatusAsync(Guid tenantId, Guid bedId, string status, Guid actorId, string? actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tran;
                cmd.CommandText = @"
UPDATE dbo.HostelBeds_HBD
SET HBD_Status=@S, HBD_UpdatedAt=SYSUTCDATETIME()
WHERE HBD_Id=@Id AND HBD_TenantId=@T AND HBD_Status <> N'OCCUPIED';";
                cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = bedId;
                cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                cmd.Parameters.Add("@S", SqlDbType.NVarChar, 20).Value = status;
                int rows = await cmd.ExecuteNonQueryAsync();
                if (rows > 0)
                    await InsertAuditAsync(conn, tran, tenantId, actorId, actorName, "BedStatusChanged", "HostelBed", bedId, new { status });
                tran.Commit();
                return rows > 0;
            }
            catch { tran.Rollback(); throw; }
        }

        // ─── Fee Plans ───────────────────────────────────────────────────────
        public async Task<List<HostelFeePlan>> GetFeePlansAsync(Guid tenantId, bool activeOnly = false)
        {
            var list = new List<HostelFeePlan>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM dbo.HostelFeePlans_HFP WHERE HFP_TenantId=@T AND (@Act=0 OR HFP_IsActive=1) ORDER BY HFP_MonthlyRent;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Act", SqlDbType.Bit).Value = activeOnly;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new HostelFeePlan
                {
                    Id = (Guid)r["HFP_Id"],
                    TenantId = tenantId,
                    Name = r["HFP_Name"].ToString() ?? string.Empty,
                    AdmissionFee = Convert.ToDecimal(r["HFP_AdmissionFee"]),
                    SecurityDeposit = Convert.ToDecimal(r["HFP_SecurityDeposit"]),
                    MonthlyRent = Convert.ToDecimal(r["HFP_MonthlyRent"]),
                    MessFee = Convert.ToDecimal(r["HFP_MessFee"]),
                    OtherCharges = Convert.ToDecimal(r["HFP_OtherCharges"]),
                    BillingCycle = r["HFP_BillingCycle"].ToString() ?? "MONTHLY",
                    IsActive = Convert.ToBoolean(r["HFP_IsActive"])
                });
            }
            return list;
        }

        public async Task<Guid> SaveFeePlanAsync(Guid tenantId, HostelFeePlan p, Guid actorId, string? actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                Guid id = p.Id == Guid.Empty ? Guid.NewGuid() : p.Id;
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tran;
                cmd.CommandText = p.Id == Guid.Empty
                    ? @"INSERT INTO dbo.HostelFeePlans_HFP (HFP_Id, HFP_TenantId, HFP_Name, HFP_AdmissionFee, HFP_SecurityDeposit, HFP_MonthlyRent, HFP_MessFee, HFP_OtherCharges, HFP_BillingCycle, HFP_IsActive)
                        VALUES (@Id, @T, @Name, @Adm, @Dep, @Rent, @Mess, @Other, @Cycle, @Act);"
                    : @"UPDATE dbo.HostelFeePlans_HFP
                        SET HFP_Name=@Name, HFP_AdmissionFee=@Adm, HFP_SecurityDeposit=@Dep, HFP_MonthlyRent=@Rent, HFP_MessFee=@Mess, HFP_OtherCharges=@Other, HFP_BillingCycle=@Cycle, HFP_IsActive=@Act, HFP_UpdatedAt=SYSUTCDATETIME()
                        WHERE HFP_Id=@Id AND HFP_TenantId=@T;";
                cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 120).Value = p.Name.Trim();
                cmd.Parameters.Add("@Adm", SqlDbType.Decimal).Value = p.AdmissionFee;
                cmd.Parameters.Add("@Dep", SqlDbType.Decimal).Value = p.SecurityDeposit;
                cmd.Parameters.Add("@Rent", SqlDbType.Decimal).Value = p.MonthlyRent;
                cmd.Parameters.Add("@Mess", SqlDbType.Decimal).Value = p.MessFee;
                cmd.Parameters.Add("@Other", SqlDbType.Decimal).Value = p.OtherCharges;
                cmd.Parameters.Add("@Cycle", SqlDbType.NVarChar, 20).Value = p.BillingCycle;
                cmd.Parameters.Add("@Act", SqlDbType.Bit).Value = p.IsActive;
                await cmd.ExecuteNonQueryAsync();
                await InsertAuditAsync(conn, tran, tenantId, actorId, actorName, p.Id == Guid.Empty ? "FeePlanCreated" : "FeePlanUpdated", "HostelFeePlan", id, new { p.Name, p.MonthlyRent });
                tran.Commit();
                return id;
            }
            catch { tran.Rollback(); throw; }
        }

        // ─── Applications & Atomic Admission Transaction ─────────────────────
        public async Task<(bool Duplicate, string Message)> CheckApplicationDuplicateAsync(Guid tenantId, string phone, string email)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 1 HA_Phone, HA_Email
FROM dbo.HostelApplications_HA
WHERE HA_TenantId=@T AND HA_Status IN (N'PENDING',N'APPROVED',N'ADMITTED')
  AND (HA_Phone=@Phone OR LOWER(HA_Email)=LOWER(@Email));";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Phone", SqlDbType.NVarChar, 30).Value = phone.Trim();
            cmd.Parameters.Add("@Email", SqlDbType.NVarChar, 180).Value = email.Trim();
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync())
            {
                bool samePhone = string.Equals(r["HA_Phone"].ToString(), phone.Trim(), StringComparison.OrdinalIgnoreCase);
                return (true, samePhone
                    ? "An active hostel application or resident already exists with this phone number."
                    : "An active hostel application or resident already exists with this email address.");
            }
            return (false, string.Empty);
        }

        public async Task<(Guid Id, string ApplicationNo)> SubmitApplicationAsync(Guid tenantId, HostelApplicationInput input)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var id = Guid.NewGuid();
                var appNo = await NextSeqInTranAsync(conn, tran, tenantId, "HAPP", DateTime.UtcNow.Year, 4);
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tran;
                cmd.CommandText = @"
INSERT INTO dbo.HostelApplications_HA
    (HA_Id, HA_TenantId, HA_ApplicationNo, HA_FullName, HA_Phone, HA_Email, HA_Gender, HA_GuardianName, HA_GuardianPhone,
     HA_CourseInstitution, HA_PreferredRoomType, HA_PreferredCheckInDate, HA_IdProofNumber, HA_IdProofDocUrl, HA_Status)
VALUES
    (@Id, @T, @No, @Name, @Phone, @Email, @Gender, @GName, @GPhone,
     @Course, @Type, @CheckIn, @IdNo, @IdUrl, N'PENDING');";
                cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                cmd.Parameters.Add("@No", SqlDbType.NVarChar, 40).Value = appNo;
                cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 180).Value = input.FullName.Trim();
                cmd.Parameters.Add("@Phone", SqlDbType.NVarChar, 30).Value = input.Phone.Trim();
                cmd.Parameters.Add("@Email", SqlDbType.NVarChar, 180).Value = input.Email.Trim();
                cmd.Parameters.Add("@Gender", SqlDbType.NVarChar, 20).Value = input.Gender.Trim();
                cmd.Parameters.Add("@GName", SqlDbType.NVarChar, 180).Value = input.GuardianName.Trim();
                cmd.Parameters.Add("@GPhone", SqlDbType.NVarChar, 30).Value = input.GuardianPhone.Trim();
                cmd.Parameters.Add("@Course", SqlDbType.NVarChar, 200).Value = input.CourseInstitution.Trim();
                cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 30).Value = input.PreferredRoomType.Trim();
                cmd.Parameters.Add("@CheckIn", SqlDbType.Date).Value = input.PreferredCheckInDate.Date;
                cmd.Parameters.Add("@IdNo", SqlDbType.NVarChar, 80).Value = input.IdProofNumber.Trim();
                cmd.Parameters.Add("@IdUrl", SqlDbType.NVarChar, 400).Value = (object?)input.IdProofDocUrl ?? DBNull.Value;
                await cmd.ExecuteNonQueryAsync();

                await InsertAuditAsync(conn, tran, tenantId, null, input.FullName, "ApplicationSubmitted", "HostelApplication", id, new { appNo, input.Email, input.PreferredRoomType });
                tran.Commit();
                return (id, appNo);
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<HostelPagedResult<HostelApplication>> GetApplicationsAsync(
            Guid tenantId, string? status, string? roomType, DateTime? fromDate, DateTime? toDate, HostelPagedQuery query)
        {
            var res = new HostelPagedResult<HostelApplication> { Page = Math.Max(1, query.Page), PageSize = Math.Clamp(query.PageSize, 1, 200) };
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            string sort = (query.SortBy ?? "").ToLowerInvariant() switch
            {
                "name" => "HA_FullName",
                "checkin" => "HA_PreferredCheckInDate",
                _ => "HA_CreatedAt"
            };
            string dir = query.SortDesc ? "DESC" : "ASC";

            cmd.CommandText = $@"
SELECT COUNT(1) FROM dbo.HostelApplications_HA
WHERE HA_TenantId=@T
  AND (@St IS NULL OR HA_Status=@St)
  AND (@Type IS NULL OR HA_PreferredRoomType=@Type)
  AND (@From IS NULL OR CAST(HA_CreatedAt AS DATE) >= @From)
  AND (@To IS NULL OR CAST(HA_CreatedAt AS DATE) <= @To)
  AND (@Q IS NULL OR HA_FullName LIKE N'%' + @Q + N'%' OR HA_Phone LIKE N'%' + @Q + N'%' OR HA_Email LIKE N'%' + @Q + N'%' OR HA_ApplicationNo LIKE N'%' + @Q + N'%');

SELECT * FROM dbo.HostelApplications_HA
WHERE HA_TenantId=@T
  AND (@St IS NULL OR HA_Status=@St)
  AND (@Type IS NULL OR HA_PreferredRoomType=@Type)
  AND (@From IS NULL OR CAST(HA_CreatedAt AS DATE) >= @From)
  AND (@To IS NULL OR CAST(HA_CreatedAt AS DATE) <= @To)
  AND (@Q IS NULL OR HA_FullName LIKE N'%' + @Q + N'%' OR HA_Phone LIKE N'%' + @Q + N'%' OR HA_Email LIKE N'%' + @Q + N'%' OR HA_ApplicationNo LIKE N'%' + @Q + N'%')
ORDER BY {sort} {dir}
OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@St", SqlDbType.NVarChar, 20).Value = string.IsNullOrWhiteSpace(status) ? DBNull.Value : status.Trim().ToUpperInvariant();
            cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(roomType) ? DBNull.Value : roomType.Trim();
            cmd.Parameters.Add("@From", SqlDbType.Date).Value = (object?)fromDate?.Date ?? DBNull.Value;
            cmd.Parameters.Add("@To", SqlDbType.Date).Value = (object?)toDate?.Date ?? DBNull.Value;
            cmd.Parameters.Add("@Q", SqlDbType.NVarChar, 120).Value = string.IsNullOrWhiteSpace(query.Search) ? DBNull.Value : query.Search.Trim();
            cmd.Parameters.Add("@Skip", SqlDbType.Int).Value = (res.Page - 1) * res.PageSize;
            cmd.Parameters.Add("@Take", SqlDbType.Int).Value = res.PageSize;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync()) res.TotalCount = Convert.ToInt32(r[0]);
            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync()) res.Items.Add(MapApplication(r));
            }
            return res;
        }

        public async Task<HostelApplication?> GetApplicationByIdAsync(Guid tenantId, Guid id)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM dbo.HostelApplications_HA WHERE HA_TenantId=@T AND HA_Id=@Id;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? MapApplication(r) : null;
        }

        public async Task<(bool Ok, string Message)> RejectApplicationAsync(Guid tenantId, Guid id, string remarks, Guid actorId, string? actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tran;
                cmd.CommandText = @"
UPDATE dbo.HostelApplications_HA
SET HA_Status=N'REJECTED', HA_ReviewedBy=@Actor, HA_ReviewedByName=@ActorName, HA_ReviewedAt=SYSUTCDATETIME(), HA_Remarks=@Rem, HA_UpdatedAt=SYSUTCDATETIME()
WHERE HA_Id=@Id AND HA_TenantId=@T AND HA_Status IN (N'PENDING', N'APPROVED');";
                cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                cmd.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actorId;
                cmd.Parameters.Add("@ActorName", SqlDbType.NVarChar, 150).Value = (object?)actorName ?? DBNull.Value;
                cmd.Parameters.Add("@Rem", SqlDbType.NVarChar, 500).Value = remarks.Trim();
                int n = await cmd.ExecuteNonQueryAsync();
                if (n == 0) { tran.Rollback(); return (false, "Only pending or approved applications can be rejected."); }

                await InsertAuditAsync(conn, tran, tenantId, actorId, actorName, "ApplicationRejected", "HostelApplication", id, new { remarks });
                tran.Commit();
                return (true, "Application rejected.");
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<(bool Ok, string Message, HostelStudent? Student, HostelInvoice? Invoice)> AdmitApplicationAsync(
            Guid tenantId, Guid applicationId, AdmitApplicationRequest req, Guid actorId, string? actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction(IsolationLevel.Serializable);
            try
            {
                // 1. Lock application
                HostelApplication? app = null;
                using (var c = conn.CreateCommand())
                {
                    c.Transaction = tran;
                    c.CommandText = "SELECT * FROM dbo.HostelApplications_HA WITH (UPDLOCK, HOLDLOCK) WHERE HA_Id=@Id AND HA_TenantId=@T;";
                    c.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = applicationId;
                    c.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await c.ExecuteReaderAsync();
                    if (await r.ReadAsync()) app = MapApplication(r);
                }
                if (app == null) { tran.Rollback(); return (false, "Application not found.", null, null); }
                if (app.Status != "PENDING" && app.Status != "APPROVED")
                {
                    tran.Rollback();
                    return (false, $"Application is already in '{app.Status}' status.", null, null);
                }

                // 2. Lock bed & verify AVAILABLE (double-allocation guard)
                Guid roomId = Guid.Empty;
                string bedStatus = string.Empty, roomNo = string.Empty, bedNo = string.Empty, blockName = string.Empty;
                decimal roomRent = 0m;
                using (var bc = conn.CreateCommand())
                {
                    bc.Transaction = tran;
                    bc.CommandText = @"
SELECT bd.HBD_RoomId, bd.HBD_Status, bd.HBD_BedNo, r.HR_RoomNo, r.HR_MonthlyRent, b.HB_Name
FROM dbo.HostelBeds_HBD bd WITH (UPDLOCK, HOLDLOCK)
INNER JOIN dbo.HostelRooms_HR r ON r.HR_Id=bd.HBD_RoomId
INNER JOIN dbo.HostelBlocks_HB b ON b.HB_Id=r.HR_BlockId
WHERE bd.HBD_Id=@BedId AND bd.HBD_TenantId=@T;";
                    bc.Parameters.Add("@BedId", SqlDbType.UniqueIdentifier).Value = req.BedId;
                    bc.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await bc.ExecuteReaderAsync();
                    if (!await r.ReadAsync()) { tran.Rollback(); return (false, "Selected bed does not exist.", null, null); }
                    roomId = (Guid)r["HBD_RoomId"];
                    bedStatus = r["HBD_Status"].ToString() ?? string.Empty;
                    bedNo = r["HBD_BedNo"].ToString() ?? string.Empty;
                    roomNo = r["HR_RoomNo"].ToString() ?? string.Empty;
                    blockName = r["HB_Name"].ToString() ?? string.Empty;
                    roomRent = Convert.ToDecimal(r["HR_MonthlyRent"]);
                }
                if (!string.Equals(bedStatus, "AVAILABLE", StringComparison.OrdinalIgnoreCase))
                {
                    tran.Rollback();
                    return (false, $"Bed {blockName} {roomNo}-{bedNo} is not available (current status: {bedStatus}).", null, null);
                }

                // 3. Fee Plan & Settings
                HostelFeePlan? plan = null;
                using (var pc = conn.CreateCommand())
                {
                    pc.Transaction = tran;
                    pc.CommandText = "SELECT * FROM dbo.HostelFeePlans_HFP WHERE HFP_Id=@P AND HFP_TenantId=@T AND HFP_IsActive=1;";
                    pc.Parameters.Add("@P", SqlDbType.UniqueIdentifier).Value = req.FeePlanId;
                    pc.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await pc.ExecuteReaderAsync();
                    if (await r.ReadAsync())
                    {
                        plan = new HostelFeePlan
                        {
                            Id = (Guid)r["HFP_Id"],
                            Name = r["HFP_Name"].ToString() ?? "Standard",
                            AdmissionFee = Convert.ToDecimal(r["HFP_AdmissionFee"]),
                            SecurityDeposit = Convert.ToDecimal(r["HFP_SecurityDeposit"]),
                            MonthlyRent = Convert.ToDecimal(r["HFP_MonthlyRent"]),
                            MessFee = Convert.ToDecimal(r["HFP_MessFee"]),
                            OtherCharges = Convert.ToDecimal(r["HFP_OtherCharges"])
                        };
                    }
                }
                if (plan == null) { tran.Rollback(); return (false, "Selected fee plan is inactive or missing.", null, null); }

                decimal taxPct = 0m;
                string invPrefix = "INV";
                int dueDays = 10;
                using (var sc = conn.CreateCommand())
                {
                    sc.Transaction = tran;
                    sc.CommandText = "SELECT HST_TaxPercent, HST_InvoicePrefix, HST_DueDays FROM dbo.HostelSettings_HST WHERE HST_TenantId=@T;";
                    sc.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await sc.ExecuteReaderAsync();
                    if (await r.ReadAsync())
                    {
                        taxPct = Convert.ToDecimal(r["HST_TaxPercent"]);
                        invPrefix = r["HST_InvoicePrefix"].ToString() ?? "INV";
                        dueDays = Convert.ToInt32(r["HST_DueDays"]);
                    }
                }

                // 4. Create Student (HST-YYYY-0001)
                int yr = req.AdmissionDate.Year;
                var studentId = Guid.NewGuid();
                var studentCode = await NextSeqInTranAsync(conn, tran, tenantId, "HST", yr, 4);
                using (var insS = conn.CreateCommand())
                {
                    insS.Transaction = tran;
                    insS.CommandText = @"
INSERT INTO dbo.HostelStudents_HS
    (HS_Id, HS_TenantId, HS_StudentCode, HS_ApplicationId, HS_FullName, HS_Phone, HS_Email, HS_Gender,
     HS_GuardianName, HS_GuardianPhone, HS_CourseInstitution, HS_IdProofNumber, HS_IdProofDocUrl,
     HS_BedId, HS_FeePlanId, HS_SecurityDepositHeld, HS_AdmissionDate, HS_Status)
VALUES
    (@Id, @T, @Code, @AppId, @Name, @Phone, @Email, @Gender,
     @GName, @GPhone, @Course, @IdNo, @IdUrl,
     @BedId, @PlanId, @Dep, @AdmDate, N'ACTIVE');";
                    insS.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = studentId;
                    insS.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    insS.Parameters.Add("@Code", SqlDbType.NVarChar, 40).Value = studentCode;
                    insS.Parameters.Add("@AppId", SqlDbType.UniqueIdentifier).Value = applicationId;
                    insS.Parameters.Add("@Name", SqlDbType.NVarChar, 180).Value = app.FullName;
                    insS.Parameters.Add("@Phone", SqlDbType.NVarChar, 30).Value = app.Phone;
                    insS.Parameters.Add("@Email", SqlDbType.NVarChar, 180).Value = app.Email;
                    insS.Parameters.Add("@Gender", SqlDbType.NVarChar, 20).Value = app.Gender;
                    insS.Parameters.Add("@GName", SqlDbType.NVarChar, 180).Value = app.GuardianName;
                    insS.Parameters.Add("@GPhone", SqlDbType.NVarChar, 30).Value = app.GuardianPhone;
                    insS.Parameters.Add("@Course", SqlDbType.NVarChar, 200).Value = app.CourseInstitution;
                    insS.Parameters.Add("@IdNo", SqlDbType.NVarChar, 80).Value = app.IdProofNumber;
                    insS.Parameters.Add("@IdUrl", SqlDbType.NVarChar, 400).Value = (object?)app.IdProofDocUrl ?? DBNull.Value;
                    insS.Parameters.Add("@BedId", SqlDbType.UniqueIdentifier).Value = req.BedId;
                    insS.Parameters.Add("@PlanId", SqlDbType.UniqueIdentifier).Value = req.FeePlanId;
                    insS.Parameters.Add("@Dep", SqlDbType.Decimal).Value = plan.SecurityDeposit;
                    insS.Parameters.Add("@AdmDate", SqlDbType.Date).Value = req.AdmissionDate.Date;
                    await insS.ExecuteNonQueryAsync();
                }

                // 5. Mark Bed OCCUPIED + Update Room status
                using (var ub = conn.CreateCommand())
                {
                    ub.Transaction = tran;
                    ub.CommandText = @"
UPDATE dbo.HostelBeds_HBD SET HBD_Status=N'OCCUPIED', HBD_UpdatedAt=SYSUTCDATETIME() WHERE HBD_Id=@BedId AND HBD_TenantId=@T;
IF NOT EXISTS (SELECT 1 FROM dbo.HostelBeds_HBD WHERE HBD_RoomId=@RoomId AND HBD_Status=N'AVAILABLE')
    UPDATE dbo.HostelRooms_HR SET HR_Status=N'FULL', HR_UpdatedAt=SYSUTCDATETIME() WHERE HR_Id=@RoomId;";
                    ub.Parameters.Add("@BedId", SqlDbType.UniqueIdentifier).Value = req.BedId;
                    ub.Parameters.Add("@RoomId", SqlDbType.UniqueIdentifier).Value = roomId;
                    ub.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    await ub.ExecuteNonQueryAsync();
                }

                // 6. Mark Application ADMITTED
                using (var ua = conn.CreateCommand())
                {
                    ua.Transaction = tran;
                    ua.CommandText = @"
UPDATE dbo.HostelApplications_HA
SET HA_Status=N'ADMITTED', HA_ReviewedBy=@Actor, HA_ReviewedByName=@ActorName, HA_ReviewedAt=SYSUTCDATETIME(), HA_Remarks=@Rem, HA_UpdatedAt=SYSUTCDATETIME()
WHERE HA_Id=@AppId;";
                    ua.Parameters.Add("@AppId", SqlDbType.UniqueIdentifier).Value = applicationId;
                    ua.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actorId;
                    ua.Parameters.Add("@ActorName", SqlDbType.NVarChar, 150).Value = (object?)actorName ?? DBNull.Value;
                    ua.Parameters.Add("@Rem", SqlDbType.NVarChar, 500).Value = (object?)req.Remarks ?? "Admitted to hostel";
                    await ua.ExecuteNonQueryAsync();
                }

                // 7. Generate First Invoice (Admission Fee + Refundable Security Deposit + First Month Rent)
                decimal firstRent = plan.MonthlyRent > 0 ? plan.MonthlyRent : roomRent;
                var items = new List<(string Desc, decimal Qty, decimal Price)>
                {
                    ("Hostel Admission Fee (One-time)", 1m, plan.AdmissionFee),
                    ("Refundable Security Deposit", 1m, plan.SecurityDeposit),
                    ($"First Month Hostel Rent ({req.AdmissionDate:MMM yyyy})", 1m, firstRent)
                };
                decimal taxableBase = plan.AdmissionFee + firstRent; // Refundable deposit is non-taxable
                decimal tax = Math.Round(taxableBase * taxPct / 100m, 2);

                var inv = await CreateInvoiceInTranAsync(conn, tran, tenantId, studentId, invPrefix,
                    req.AdmissionDate.Date, req.AdmissionDate.Date.AddDays(dueDays), null, "ADMISSION",
                    items, tax, 0m, null, 0m, $"Initial admission invoice ({blockName} {roomNo}-{bedNo})", actorId);

                await InsertAuditAsync(conn, tran, tenantId, actorId, actorName, "StudentAdmitted", "HostelStudent", studentId,
                    new { studentCode, req.BedId, inv.InvoiceNo, inv.Total });

                tran.Commit();

                var student = new HostelStudent
                {
                    Id = studentId,
                    TenantId = tenantId,
                    StudentCode = studentCode,
                    ApplicationId = applicationId,
                    FullName = app.FullName,
                    Phone = app.Phone,
                    Email = app.Email,
                    BedId = req.BedId,
                    BedNo = bedNo,
                    RoomNo = roomNo,
                    BlockName = blockName,
                    FeePlanId = req.FeePlanId,
                    FeePlanName = plan.Name,
                    SecurityDepositHeld = plan.SecurityDeposit,
                    AdmissionDate = req.AdmissionDate.Date,
                    Status = "ACTIVE"
                };

                return (true, $"Student {studentCode} admitted to {blockName} {roomNo}-{bedNo}. Invoice {inv.InvoiceNo} generated.", student, inv);
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                tran.Rollback();
                return (false, "Selected bed was allocated concurrently by another transaction. Please pick another bed.", null, null);
            }
            catch
            {
                tran.Rollback();
                throw;
            }
        }

        // ─── Students & Checkout ─────────────────────────────────────────────
        public async Task<HostelPagedResult<HostelStudent>> GetStudentsAsync(Guid tenantId, string? status, HostelPagedQuery query, Guid? onlyStudentId = null)
        {
            var res = new HostelPagedResult<HostelStudent> { Page = Math.Max(1, query.Page), PageSize = Math.Clamp(query.PageSize, 1, 200) };
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            string sort = (query.SortBy ?? "").ToLowerInvariant() switch
            {
                "name" => "s.HS_FullName",
                "code" => "s.HS_StudentCode",
                _ => "s.HS_CreatedAt"
            };
            string dir = query.SortDesc ? "DESC" : "ASC";

            cmd.CommandText = $@"
SELECT COUNT(1) FROM dbo.HostelStudents_HS s
WHERE s.HS_TenantId=@T
  AND (@St IS NULL OR s.HS_Status=@St)
  AND (@OnlyId IS NULL OR s.HS_Id=@OnlyId)
  AND (@Q IS NULL OR s.HS_FullName LIKE N'%' + @Q + N'%' OR s.HS_StudentCode LIKE N'%' + @Q + N'%' OR s.HS_Phone LIKE N'%' + @Q + N'%');

SELECT s.*, bd.HBD_BedNo, r.HR_RoomNo, r.HR_Type, b.HB_Name, fp.HFP_Name,
       ISNULL((SELECT SUM(i.HI_Balance) FROM dbo.HostelInvoices_HI i WHERE i.HI_StudentId=s.HS_Id AND i.HI_Status IN (N'UNPAID',N'PARTIAL',N'OVERDUE') AND i.HI_Balance > 0), 0) AS OutDues
FROM dbo.HostelStudents_HS s
LEFT JOIN dbo.HostelBeds_HBD bd ON bd.HBD_Id=s.HS_BedId
LEFT JOIN dbo.HostelRooms_HR r ON r.HR_Id=bd.HBD_RoomId
LEFT JOIN dbo.HostelBlocks_HB b ON b.HB_Id=r.HR_BlockId
LEFT JOIN dbo.HostelFeePlans_HFP fp ON fp.HFP_Id=s.HS_FeePlanId
WHERE s.HS_TenantId=@T
  AND (@St IS NULL OR s.HS_Status=@St)
  AND (@OnlyId IS NULL OR s.HS_Id=@OnlyId)
  AND (@Q IS NULL OR s.HS_FullName LIKE N'%' + @Q + N'%' OR s.HS_StudentCode LIKE N'%' + @Q + N'%' OR s.HS_Phone LIKE N'%' + @Q + N'%')
ORDER BY {sort} {dir}
OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@St", SqlDbType.NVarChar, 20).Value = string.IsNullOrWhiteSpace(status) ? DBNull.Value : status.Trim().ToUpperInvariant();
            cmd.Parameters.Add("@OnlyId", SqlDbType.UniqueIdentifier).Value = (object?)onlyStudentId ?? DBNull.Value;
            cmd.Parameters.Add("@Q", SqlDbType.NVarChar, 120).Value = string.IsNullOrWhiteSpace(query.Search) ? DBNull.Value : query.Search.Trim();
            cmd.Parameters.Add("@Skip", SqlDbType.Int).Value = (res.Page - 1) * res.PageSize;
            cmd.Parameters.Add("@Take", SqlDbType.Int).Value = res.PageSize;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync()) res.TotalCount = Convert.ToInt32(r[0]);
            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync()) res.Items.Add(MapStudent(r));
            }
            return res;
        }

        public async Task<HostelStudentProfileDto?> GetStudentProfileAsync(Guid tenantId, Guid studentId)
        {
            var paged = await GetStudentsAsync(tenantId, null, new HostelPagedQuery { Page = 1, PageSize = 1 }, studentId);
            if (paged.Items.Count == 0) return null;

            var prof = new HostelStudentProfileDto { Student = paged.Items[0] };
            prof.Expenses = (await GetExpensesAsync(tenantId, studentId, null, new HostelPagedQuery { Page = 1, PageSize = 200 })).Items;
            prof.Invoices = (await GetInvoicesAsync(tenantId, studentId, null, new HostelPagedQuery { Page = 1, PageSize = 200 })).Items;
            prof.Payments = await GetStudentPaymentsAsync(tenantId, studentId);
            return prof;
        }

        public async Task<Guid?> FindStudentIdByEmailAsync(Guid tenantId, string email)
        {
            if (string.IsNullOrWhiteSpace(email)) return null;
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT TOP 1 HS_Id FROM dbo.HostelStudents_HS WHERE HS_TenantId=@T AND LOWER(HS_Email)=LOWER(@Email) ORDER BY HS_CreatedAt DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Email", SqlDbType.NVarChar, 180).Value = email.Trim();
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res is Guid id ? id : null;
        }

        public async Task<(bool Ok, string Message, HostelCheckoutSummary? Summary)> CheckoutStudentAsync(
            Guid tenantId, Guid studentId, HostelCheckoutRequest req, Guid actorId, string? actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction(IsolationLevel.Serializable);
            try
            {
                string stCode = string.Empty, stStatus = string.Empty;
                Guid? bedId = null;
                decimal depHeld = 0m;
                using (var c = conn.CreateCommand())
                {
                    c.Transaction = tran;
                    c.CommandText = "SELECT HS_StudentCode, HS_Status, HS_BedId, HS_SecurityDepositHeld FROM dbo.HostelStudents_HS WITH (UPDLOCK, HOLDLOCK) WHERE HS_Id=@Id AND HS_TenantId=@T;";
                    c.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = studentId;
                    c.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await c.ExecuteReaderAsync();
                    if (!await r.ReadAsync()) { tran.Rollback(); return (false, "Hostel student not found.", null); }
                    stCode = r["HS_StudentCode"].ToString() ?? string.Empty;
                    stStatus = r["HS_Status"].ToString() ?? string.Empty;
                    bedId = r["HS_BedId"] as Guid?;
                    depHeld = Convert.ToDecimal(r["HS_SecurityDepositHeld"]);
                }
                if (stStatus != "ACTIVE") { tran.Rollback(); return (false, "Student has already checked out or is inactive.", null); }

                // Calculate previous unpaid balances
                decimal prevOpenDues = 0m;
                using (var dc = conn.CreateCommand())
                {
                    dc.Transaction = tran;
                    dc.CommandText = "SELECT ISNULL(SUM(HI_Balance), 0) FROM dbo.HostelInvoices_HI WHERE HS_TenantId=@T;"; // wait fix table column
                    dc.CommandText = "SELECT ISNULL(SUM(HI_Balance), 0) FROM dbo.HostelInvoices_HI WHERE HI_TenantId=@T AND HI_StudentId=@S AND HI_Status IN (N'UNPAID',N'PARTIAL',N'OVERDUE') AND HI_Balance > 0;";
                    dc.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    dc.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = studentId;
                    prevOpenDues = Convert.ToDecimal(await dc.ExecuteScalarAsync());
                }

                // Collect unbilled expenses
                var unbilled = new List<(Guid Id, string Cat, string Desc, decimal Amt)>();
                using (var ec = conn.CreateCommand())
                {
                    ec.Transaction = tran;
                    ec.CommandText = "SELECT HEX_Id, HEX_Category, HEX_Description, HEX_Amount FROM dbo.HostelExpenses_HEX WHERE HEX_TenantId=@T AND HEX_StudentId=@S AND HEX_Billed=0;";
                    ec.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    ec.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = studentId;
                    using var r = await ec.ExecuteReaderAsync();
                    while (await r.ReadAsync())
                        unbilled.Add(((Guid)r["HEX_Id"], r["HEX_Category"].ToString()!, r["HEX_Description"].ToString()!, Convert.ToDecimal(r["HEX_Amount"])));
                }
                decimal unbilledSum = unbilled.Sum(x => x.Amt);

                // Close older open invoices by rolling balances into final settlement invoice so balances never double-count
                using (var closePrev = conn.CreateCommand())
                {
                    closePrev.Transaction = tran;
                    closePrev.CommandText = @"
UPDATE dbo.HostelInvoices_HI
SET HI_PaidAmount = HI_Total, HI_Status = N'PAID', HI_Notes = ISNULL(HI_Notes, N'') + N' [Rolled into Checkout Settlement]', HI_UpdatedAt = SYSUTCDATETIME()
WHERE HI_TenantId=@T AND HI_StudentId=@S AND HI_Status IN (N'UNPAID',N'PARTIAL',N'OVERDUE') AND HI_Balance > 0;";
                    closePrev.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    closePrev.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = studentId;
                    await closePrev.ExecuteNonQueryAsync();
                }

                string invPrefix = "INV";
                using (var sp = conn.CreateCommand())
                {
                    sp.Transaction = tran;
                    sp.CommandText = "SELECT HST_InvoicePrefix FROM dbo.HostelSettings_HST WHERE HST_TenantId=@T;";
                    sp.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    var pv = await sp.ExecuteScalarAsync();
                    if (pv != null && pv != DBNull.Value) invPrefix = pv.ToString()!;
                }

                var settlementItems = new List<(string Desc, decimal Qty, decimal Price)>();
                if (prevOpenDues > 0)
                    settlementItems.Add(("Prior Open Invoice Dues (Rolled into Settlement)", 1m, prevOpenDues));
                foreach (var u in unbilled)
                    settlementItems.Add(($"Unbilled Expense [{u.Cat}]: {u.Desc}", 1m, u.Amt));
                if (depHeld > 0)
                    settlementItems.Add(("Less: Refundable Security Deposit Adjustment", 1m, -depHeld));
                if (settlementItems.Count == 0)
                    settlementItems.Add(("No-Dues Final Checkout Settlement", 1m, 0m));

                var settInv = await CreateInvoiceInTranAsync(conn, tran, tenantId, studentId, invPrefix,
                    req.LeavingDate.Date, req.LeavingDate.Date, null, "SETTLEMENT",
                    settlementItems, 0m, 0m, null, 0m,
                    $"Checkout settlement ({req.Remarks ?? "Standard Checkout"}). Net = Gross Dues ({prevOpenDues + unbilledSum:N2}) - Deposit ({depHeld:N2}).",
                    actorId);

                if (unbilled.Count > 0)
                {
                    using var markB = conn.CreateCommand();
                    markB.Transaction = tran;
                    markB.CommandText = "UPDATE dbo.HostelExpenses_HEX SET HEX_Billed=1, HEX_InvoiceId=@InvId WHERE HEX_TenantId=@T AND HEX_StudentId=@S AND HEX_Billed=0;";
                    markB.Parameters.Add("@InvId", SqlDbType.UniqueIdentifier).Value = settInv.Id;
                    markB.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    markB.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = studentId;
                    await markB.ExecuteNonQueryAsync();
                }

                // Release bed & update student LEFT
                if (bedId.HasValue)
                {
                    using var rb = conn.CreateCommand();
                    rb.Transaction = tran;
                    rb.CommandText = @"
UPDATE dbo.HostelBeds_HBD SET HBD_Status=N'AVAILABLE', HBD_UpdatedAt=SYSUTCDATETIME() WHERE HBD_Id=@BedId;
UPDATE dbo.HostelRooms_HR SET HR_Status=N'AVAILABLE', HR_UpdatedAt=SYSUTCDATETIME() WHERE HR_Id=(SELECT HBD_RoomId FROM dbo.HostelBeds_HBD WHERE HBD_Id=@BedId) AND HR_Status=N'FULL';";
                    rb.Parameters.Add("@BedId", SqlDbType.UniqueIdentifier).Value = bedId.Value;
                    await rb.ExecuteNonQueryAsync();
                }

                using (var us = conn.CreateCommand())
                {
                    us.Transaction = tran;
                    us.CommandText = "UPDATE dbo.HostelStudents_HS SET HS_Status=N'LEFT', HS_BedId=NULL, HS_LeavingDate=@Dt, HS_UpdatedAt=SYSUTCDATETIME() WHERE HS_Id=@Id;";
                    us.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = studentId;
                    us.Parameters.Add("@Dt", SqlDbType.Date).Value = req.LeavingDate.Date;
                    await us.ExecuteNonQueryAsync();
                }

                decimal net = Math.Round((prevOpenDues + unbilledSum) - depHeld, 2);
                await InsertAuditAsync(conn, tran, tenantId, actorId, actorName, "StudentCheckedOut", "HostelStudent", studentId,
                    new { stCode, depHeld, prevOpenDues, unbilledSum, net, settInv.InvoiceNo });

                tran.Commit();
                return (true, $"Student {stCode} checked out. Settlement Invoice {settInv.InvoiceNo} generated.", new HostelCheckoutSummary
                {
                    StudentId = studentId,
                    StudentCode = stCode,
                    DepositHeld = depHeld,
                    PreviousOpenDues = prevOpenDues,
                    UnbilledExpensesRolledIn = unbilledSum,
                    NetRefundOrPayable = net,
                    SettlementInvoiceId = settInv.Id,
                    SettlementInvoiceNo = settInv.InvoiceNo
                });
            }
            catch { tran.Rollback(); throw; }
        }

        // ─── Invoices, Payments & Monthly Billing Cron ───────────────────────
        public async Task<HostelPagedResult<HostelInvoice>> GetInvoicesAsync(Guid tenantId, Guid? studentId, string? status, HostelPagedQuery query)
        {
            var res = new HostelPagedResult<HostelInvoice> { Page = Math.Max(1, query.Page), PageSize = Math.Clamp(query.PageSize, 1, 200) };
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            string sort = (query.SortBy ?? "").ToLowerInvariant() switch
            {
                "total" => "i.HI_Total",
                "balance" => "i.HI_Balance",
                "due" => "i.HI_DueDate",
                _ => "i.HI_CreatedAt"
            };
            string dir = query.SortDesc ? "DESC" : "ASC";

            cmd.CommandText = $@"
SELECT COUNT(1) FROM dbo.HostelInvoices_HI i
INNER JOIN dbo.HostelStudents_HS s ON s.HS_Id=i.HI_StudentId
WHERE i.HI_TenantId=@T
  AND (@S IS NULL OR i.HI_StudentId=@S)
  AND (@St IS NULL OR i.HI_Status=@St)
  AND (@Q IS NULL OR i.HI_InvoiceNo LIKE N'%' + @Q + N'%' OR s.HS_FullName LIKE N'%' + @Q + N'%' OR s.HS_StudentCode LIKE N'%' + @Q + N'%');

SELECT i.*, s.HS_StudentCode, s.HS_FullName, s.HS_Phone, s.HS_Email,
       ISNULL(b.HB_Name + N' ' + r.HR_RoomNo + N'-' + bd.HBD_BedNo, N'-') AS BedLabel
FROM dbo.HostelInvoices_HI i
INNER JOIN dbo.HostelStudents_HS s ON s.HS_Id=i.HI_StudentId
LEFT JOIN dbo.HostelBeds_HBD bd ON bd.HBD_Id=s.HS_BedId
LEFT JOIN dbo.HostelRooms_HR r ON r.HR_Id=bd.HBD_RoomId
LEFT JOIN dbo.HostelBlocks_HB b ON b.HB_Id=r.HR_BlockId
WHERE i.HI_TenantId=@T
  AND (@S IS NULL OR i.HI_StudentId=@S)
  AND (@St IS NULL OR i.HI_Status=@St)
  AND (@Q IS NULL OR i.HI_InvoiceNo LIKE N'%' + @Q + N'%' OR s.HS_FullName LIKE N'%' + @Q + N'%' OR s.HS_StudentCode LIKE N'%' + @Q + N'%')
ORDER BY {sort} {dir}
OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = (object?)studentId ?? DBNull.Value;
            cmd.Parameters.Add("@St", SqlDbType.NVarChar, 20).Value = string.IsNullOrWhiteSpace(status) ? DBNull.Value : status.Trim().ToUpperInvariant();
            cmd.Parameters.Add("@Q", SqlDbType.NVarChar, 120).Value = string.IsNullOrWhiteSpace(query.Search) ? DBNull.Value : query.Search.Trim();
            cmd.Parameters.Add("@Skip", SqlDbType.Int).Value = (res.Page - 1) * res.PageSize;
            cmd.Parameters.Add("@Take", SqlDbType.Int).Value = res.PageSize;

            await conn.OpenAsync();
            using var rd = await cmd.ExecuteReaderAsync();
            if (await rd.ReadAsync()) res.TotalCount = Convert.ToInt32(rd[0]);
            if (await rd.NextResultAsync())
            {
                while (await rd.ReadAsync()) res.Items.Add(MapInvoice(rd));
            }
            return res;
        }

        public async Task<HostelInvoice?> GetInvoiceByIdAsync(Guid tenantId, Guid invoiceId)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT i.*, s.HS_StudentCode, s.HS_FullName, s.HS_Phone, s.HS_Email,
       ISNULL(b.HB_Name + N' ' + r.HR_RoomNo + N'-' + bd.HBD_BedNo, N'-') AS BedLabel
FROM dbo.HostelInvoices_HI i
INNER JOIN dbo.HostelStudents_HS s ON s.HS_Id=i.HI_StudentId
LEFT JOIN dbo.HostelBeds_HBD bd ON bd.HBD_Id=s.HS_BedId
LEFT JOIN dbo.HostelRooms_HR r ON r.HR_Id=bd.HBD_RoomId
LEFT JOIN dbo.HostelBlocks_HB b ON b.HB_Id=r.HR_BlockId
WHERE i.HI_TenantId=@T AND i.HI_Id=@Id;

SELECT * FROM dbo.HostelInvoiceItems_HII WHERE HII_InvoiceId=@Id ORDER BY HII_Id;
SELECT p.*, s.HS_FullName FROM dbo.HostelPayments_HP p INNER JOIN dbo.HostelStudents_HS s ON s.HS_Id=p.HP_StudentId WHERE p.HP_InvoiceId=@Id ORDER BY p.HP_PaidAt DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = invoiceId;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;
            var inv = MapInvoice(r);
            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync())
                {
                    inv.Items.Add(new HostelInvoiceItem
                    {
                        Id = (Guid)r["HII_Id"],
                        InvoiceId = (Guid)r["HII_InvoiceId"],
                        Description = r["HII_Description"].ToString() ?? string.Empty,
                        Quantity = Convert.ToDecimal(r["HII_Quantity"]),
                        UnitPrice = Convert.ToDecimal(r["HII_UnitPrice"]),
                        Amount = Convert.ToDecimal(r["HII_Amount"])
                    });
                }
            }
            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync()) inv.Payments.Add(MapPayment(r));
            }
            return inv;
        }

        public async Task<(bool Ok, string Message, HostelPayment? Payment, HostelInvoice? UpdatedInvoice)> RecordPaymentAsync(
            Guid tenantId, Guid invoiceId, RecordHostelPaymentRequest req, Guid actorId, string? actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                Guid stuId = Guid.Empty;
                decimal total = 0m, paid = 0m, bal = 0m;
                string status = string.Empty, invNo = string.Empty;

                using (var c = conn.CreateCommand())
                {
                    c.Transaction = tran;
                    c.CommandText = "SELECT HI_StudentId, HI_Total, HI_PaidAmount, HI_Balance, HI_Status, HI_InvoiceNo FROM dbo.HostelInvoices_HI WITH (UPDLOCK, HOLDLOCK) WHERE HI_Id=@Id AND HI_TenantId=@T;";
                    c.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = invoiceId;
                    c.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await c.ExecuteReaderAsync();
                    if (!await r.ReadAsync()) { tran.Rollback(); return (false, "Invoice not found.", null, null); }
                    stuId = (Guid)r["HI_StudentId"];
                    total = Convert.ToDecimal(r["HI_Total"]);
                    paid = Convert.ToDecimal(r["HI_PaidAmount"]);
                    bal = Convert.ToDecimal(r["HI_Balance"]);
                    status = r["HI_Status"].ToString() ?? string.Empty;
                    invNo = r["HI_InvoiceNo"].ToString() ?? string.Empty;
                }

                if (status == "CANCELLED" || status == "PAID")
                {
                    tran.Rollback();
                    return (false, $"Invoice {invNo} is already {status}.", null, null);
                }
                if (req.Amount <= 0 || req.Amount > bal)
                {
                    tran.Rollback();
                    return (false, $"Payment amount must be between 0.01 and remaining balance ({bal:N2}).", null, null);
                }

                var payId = Guid.NewGuid();
                var rctNo = await NextSeqInTranAsync(conn, tran, tenantId, "RCT", DateTime.UtcNow.Year, 5);
                using (var ins = conn.CreateCommand())
                {
                    ins.Transaction = tran;
                    ins.CommandText = @"
INSERT INTO dbo.HostelPayments_HP (HP_Id, HP_TenantId, HP_ReceiptNo, HP_InvoiceId, HP_StudentId, HP_Amount, HP_Method, HP_Reference, HP_ReceivedBy, HP_ReceivedByName, HP_Notes)
VALUES (@Id, @T, @Rct, @InvId, @StuId, @Amt, @Method, @Ref, @Actor, @ActorName, @Notes);";
                    ins.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = payId;
                    ins.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    ins.Parameters.Add("@Rct", SqlDbType.NVarChar, 50).Value = rctNo;
                    ins.Parameters.Add("@InvId", SqlDbType.UniqueIdentifier).Value = invoiceId;
                    ins.Parameters.Add("@StuId", SqlDbType.UniqueIdentifier).Value = stuId;
                    ins.Parameters.Add("@Amt", SqlDbType.Decimal).Value = req.Amount;
                    ins.Parameters.Add("@Method", SqlDbType.NVarChar, 20).Value = req.Method.Trim().ToUpperInvariant();
                    ins.Parameters.Add("@Ref", SqlDbType.NVarChar, 120).Value = (object?)req.Reference ?? DBNull.Value;
                    ins.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actorId;
                    ins.Parameters.Add("@ActorName", SqlDbType.NVarChar, 150).Value = (object?)actorName ?? DBNull.Value;
                    ins.Parameters.Add("@Notes", SqlDbType.NVarChar, 300).Value = (object?)req.Notes ?? DBNull.Value;
                    await ins.ExecuteNonQueryAsync();
                }

                decimal newPaid = paid + req.Amount;
                string newStatus = newPaid >= total ? "PAID" : "PARTIAL";
                using (var upd = conn.CreateCommand())
                {
                    upd.Transaction = tran;
                    upd.CommandText = "UPDATE dbo.HostelInvoices_HI SET HI_PaidAmount=@Paid, HI_Status=@St, HI_UpdatedAt=SYSUTCDATETIME() WHERE HI_Id=@Id;";
                    upd.Parameters.Add("@Paid", SqlDbType.Decimal).Value = newPaid;
                    upd.Parameters.Add("@St", SqlDbType.NVarChar, 20).Value = newStatus;
                    upd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = invoiceId;
                    await upd.ExecuteNonQueryAsync();
                }

                await InsertAuditAsync(conn, tran, tenantId, actorId, actorName, "PaymentRecorded", "HostelInvoice", invoiceId,
                    new { rctNo, req.Amount, req.Method, newStatus });

                tran.Commit();
                var updated = await GetInvoiceByIdAsync(tenantId, invoiceId);
                return (true, $"Payment receipt {rctNo} for {req.Amount:N2} recorded.",
                    new HostelPayment { Id = payId, ReceiptNo = rctNo, InvoiceId = invoiceId, InvoiceNo = invNo, StudentId = stuId, Amount = req.Amount, Method = req.Method, Reference = req.Reference, PaidAt = DateTime.UtcNow, ReceivedByName = actorName },
                    updated);
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<(bool Ok, string Message)> ApplyInvoiceAdjustmentAsync(
            Guid tenantId, Guid invoiceId, InvoiceAdjustmentRequest req, Guid actorId, string? actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                decimal sub = 0m, tax = 0m, paid = 0m;
                string status = string.Empty;
                using (var c = conn.CreateCommand())
                {
                    c.Transaction = tran;
                    c.CommandText = "SELECT HI_Subtotal, HI_Tax, HI_PaidAmount, HI_Status FROM dbo.HostelInvoices_HI WITH (UPDLOCK, HOLDLOCK) WHERE HI_Id=@Id AND HI_TenantId=@T;";
                    c.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = invoiceId;
                    c.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await c.ExecuteReaderAsync();
                    if (!await r.ReadAsync()) { tran.Rollback(); return (false, "Invoice not found."); }
                    sub = Convert.ToDecimal(r["HI_Subtotal"]);
                    tax = Convert.ToDecimal(r["HI_Tax"]);
                    paid = Convert.ToDecimal(r["HI_PaidAmount"]);
                    status = r["HI_Status"].ToString() ?? string.Empty;
                }
                if (status == "CANCELLED") { tran.Rollback(); return (false, "Cannot adjust a cancelled invoice."); }

                decimal newTotal = Math.Round(sub + tax + req.LateFeeAmount - req.DiscountAmount, 2);
                if (newTotal < paid)
                {
                    tran.Rollback();
                    return (false, $"Adjusted total ({newTotal:N2}) cannot be less than already paid amount ({paid:N2}).");
                }
                string newStatus = newTotal <= paid ? "PAID" : (paid > 0 ? "PARTIAL" : "UNPAID");

                using (var u = conn.CreateCommand())
                {
                    u.Transaction = tran;
                    u.CommandText = @"
UPDATE dbo.HostelInvoices_HI
SET HI_Discount=@Disc, HI_DiscountReason=@Reason, HI_LateFee=@Late, HI_Total=@Total, HI_Status=@St, HI_UpdatedAt=SYSUTCDATETIME()
WHERE HI_Id=@Id AND HI_TenantId=@T;";
                    u.Parameters.Add("@Disc", SqlDbType.Decimal).Value = req.DiscountAmount;
                    u.Parameters.Add("@Reason", SqlDbType.NVarChar, 300).Value = req.Reason.Trim();
                    u.Parameters.Add("@Late", SqlDbType.Decimal).Value = req.LateFeeAmount;
                    u.Parameters.Add("@Total", SqlDbType.Decimal).Value = newTotal;
                    u.Parameters.Add("@St", SqlDbType.NVarChar, 20).Value = newStatus;
                    u.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = invoiceId;
                    u.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    await u.ExecuteNonQueryAsync();
                }

                await InsertAuditAsync(conn, tran, tenantId, actorId, actorName, "InvoiceAdjusted", "HostelInvoice", invoiceId,
                    new { req.DiscountAmount, req.LateFeeAmount, req.Reason, newTotal });

                tran.Commit();
                return (true, $"Invoice adjusted cleanly. New total: {newTotal:N2}.");
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<int> GenerateMonthlyInvoicesAsync(Guid tenantId, string billingMonth, Guid? actorId, string? actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                decimal taxPct = 0m;
                string invPrefix = "INV";
                int dueDays = 10;
                using (var sc = conn.CreateCommand())
                {
                    sc.Transaction = tran;
                    sc.CommandText = "SELECT HST_TaxPercent, HST_InvoicePrefix, HST_DueDays FROM dbo.HostelSettings_HST WHERE HST_TenantId=@T;";
                    sc.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var sr = await sc.ExecuteReaderAsync();
                    if (await sr.ReadAsync())
                    {
                        taxPct = Convert.ToDecimal(sr["HST_TaxPercent"]);
                        invPrefix = sr["HST_InvoicePrefix"].ToString() ?? "INV";
                        dueDays = Convert.ToInt32(sr["HST_DueDays"]);
                    }
                }

                // Active students without a non-cancelled MONTHLY invoice for this billingMonth
                var candidates = new List<(Guid StudentId, decimal Rent, decimal Mess, decimal Other)>();
                using (var fc = conn.CreateCommand())
                {
                    fc.Transaction = tran;
                    fc.CommandText = @"
SELECT s.HS_Id,
       CASE WHEN fp.HFP_MonthlyRent > 0 THEN fp.HFP_MonthlyRent ELSE ISNULL(r.HR_MonthlyRent, 0) END AS Rent,
       fp.HFP_MessFee,
       fp.HFP_OtherCharges
FROM dbo.HostelStudents_HS s
INNER JOIN dbo.HostelFeePlans_HFP fp ON fp.HFP_Id=s.HS_FeePlanId
LEFT JOIN dbo.HostelBeds_HBD bd ON bd.HBD_Id=s.HS_BedId
LEFT JOIN dbo.HostelRooms_HR r ON r.HR_Id=bd.HBD_RoomId
WHERE s.HS_TenantId=@T AND s.HS_Status=N'ACTIVE'
  AND NOT EXISTS (
      SELECT 1 FROM dbo.HostelInvoices_HI i
      WHERE i.HI_TenantId=@T AND i.HI_StudentId=s.HS_Id AND i.HI_InvoiceType=N'MONTHLY' AND i.HI_BillingMonth=@Bm AND i.HI_Status<>N'CANCELLED'
  );";
                    fc.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    fc.Parameters.Add("@Bm", SqlDbType.NVarChar, 7).Value = billingMonth;
                    using var r = await fc.ExecuteReaderAsync();
                    while (await r.ReadAsync())
                    {
                        candidates.Add(((Guid)r["HS_Id"], Convert.ToDecimal(r["Rent"]), Convert.ToDecimal(r["HFP_MessFee"]), Convert.ToDecimal(r["HFP_OtherCharges"])));
                    }
                }

                int count = 0;
                var issueDate = DateTime.UtcNow.Date;
                foreach (var c in candidates)
                {
                    var items = new List<(string Desc, decimal Qty, decimal Price)>();
                    if (c.Rent > 0) items.Add(($"Monthly Hostel Room Rent ({billingMonth})", 1m, c.Rent));
                    if (c.Mess > 0) items.Add(($"Monthly Mess Charges ({billingMonth})", 1m, c.Mess));
                    if (c.Other > 0) items.Add(($"Maintenance / Utility Charges ({billingMonth})", 1m, c.Other));

                    // Roll up unbilled expenses for this student
                    var expIds = new List<Guid>();
                    using (var ec = conn.CreateCommand())
                    {
                        ec.Transaction = tran;
                        ec.CommandText = "SELECT HEX_Id, HEX_Category, HEX_Description, HEX_Amount FROM dbo.HostelExpenses_HEX WHERE HEX_TenantId=@T AND HEX_StudentId=@S AND HEX_Billed=0;";
                        ec.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                        ec.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = c.StudentId;
                        using var er = await ec.ExecuteReaderAsync();
                        while (await er.ReadAsync())
                        {
                            expIds.Add((Guid)er["HEX_Id"]);
                            items.Add(($"[{er["HEX_Category"]}] {er["HEX_Description"]}", 1m, Convert.ToDecimal(er["HEX_Amount"])));
                        }
                    }

                    if (items.Count == 0) continue;

                    decimal sub = items.Sum(x => Math.Round(x.Qty * x.Price, 2));
                    decimal tax = Math.Round(sub * taxPct / 100m, 2);
                    var inv = await CreateInvoiceInTranAsync(conn, tran, tenantId, c.StudentId, invPrefix,
                        issueDate, issueDate.AddDays(dueDays), billingMonth, "MONTHLY",
                        items, tax, 0m, null, 0m, $"Monthly billing rollup for {billingMonth}", actorId);

                    if (expIds.Count > 0)
                    {
                        using var ue = conn.CreateCommand();
                        ue.Transaction = tran;
                        ue.CommandText = "UPDATE dbo.HostelExpenses_HEX SET HEX_Billed=1, HEX_InvoiceId=@InvId WHERE HEX_TenantId=@T AND HEX_StudentId=@S AND HEX_Billed=0;";
                        ue.Parameters.Add("@InvId", SqlDbType.UniqueIdentifier).Value = inv.Id;
                        ue.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                        ue.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = c.StudentId;
                        await ue.ExecuteNonQueryAsync();
                    }

                    await InsertAuditAsync(conn, tran, tenantId, actorId, actorName, "MonthlyInvoiceGenerated", "HostelInvoice", inv.Id,
                        new { inv.InvoiceNo, billingMonth, expRolledUp = expIds.Count, inv.Total });
                    count++;
                }

                tran.Commit();
                return count;
            }
            catch { tran.Rollback(); throw; }
        }

        // ─── Expenses ────────────────────────────────────────────────────────
        public async Task<HostelPagedResult<HostelExpense>> GetExpensesAsync(Guid tenantId, Guid? studentId, bool? billed, HostelPagedQuery query)
        {
            var res = new HostelPagedResult<HostelExpense> { Page = Math.Max(1, query.Page), PageSize = Math.Clamp(query.PageSize, 1, 200) };
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT COUNT(1) FROM dbo.HostelExpenses_HEX e
INNER JOIN dbo.HostelStudents_HS s ON s.HS_Id=e.HEX_StudentId
WHERE e.HEX_TenantId=@T
  AND (@S IS NULL OR e.HEX_StudentId=@S)
  AND (@B IS NULL OR e.HEX_Billed=@B)
  AND (@Q IS NULL OR e.HEX_Description LIKE N'%' + @Q + N'%' OR s.HS_FullName LIKE N'%' + @Q + N'%' OR e.HEX_Category LIKE N'%' + @Q + N'%');

SELECT e.*, s.HS_FullName, s.HS_StudentCode, i.HI_InvoiceNo
FROM dbo.HostelExpenses_HEX e
INNER JOIN dbo.HostelStudents_HS s ON s.HS_Id=e.HEX_StudentId
LEFT JOIN dbo.HostelInvoices_HI i ON i.HI_Id=e.HEX_InvoiceId
WHERE e.HEX_TenantId=@T
  AND (@S IS NULL OR e.HEX_StudentId=@S)
  AND (@B IS NULL OR e.HEX_Billed=@B)
  AND (@Q IS NULL OR e.HEX_Description LIKE N'%' + @Q + N'%' OR s.HS_FullName LIKE N'%' + @Q + N'%' OR e.HEX_Category LIKE N'%' + @Q + N'%')
ORDER BY e.HEX_ExpenseDate DESC, e.HEX_CreatedAt DESC
OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = (object?)studentId ?? DBNull.Value;
            cmd.Parameters.Add("@B", SqlDbType.Bit).Value = (object?)billed ?? DBNull.Value;
            cmd.Parameters.Add("@Q", SqlDbType.NVarChar, 120).Value = string.IsNullOrWhiteSpace(query.Search) ? DBNull.Value : query.Search.Trim();
            cmd.Parameters.Add("@Skip", SqlDbType.Int).Value = (res.Page - 1) * res.PageSize;
            cmd.Parameters.Add("@Take", SqlDbType.Int).Value = res.PageSize;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync()) res.TotalCount = Convert.ToInt32(r[0]);
            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync())
                {
                    res.Items.Add(new HostelExpense
                    {
                        Id = (Guid)r["HEX_Id"],
                        TenantId = tenantId,
                        StudentId = (Guid)r["HEX_StudentId"],
                        StudentName = r["HS_FullName"].ToString(),
                        StudentCode = r["HS_StudentCode"].ToString(),
                        Category = r["HEX_Category"].ToString() ?? "OTHER",
                        Description = r["HEX_Description"].ToString() ?? string.Empty,
                        Amount = Convert.ToDecimal(r["HEX_Amount"]),
                        ExpenseDate = Convert.ToDateTime(r["HEX_ExpenseDate"]),
                        Billed = Convert.ToBoolean(r["HEX_Billed"]),
                        InvoiceId = r["HEX_InvoiceId"] as Guid?,
                        InvoiceNo = r["HI_InvoiceNo"] as string
                    });
                }
            }
            return res;
        }

        public async Task<Guid> AddExpenseAsync(Guid tenantId, HostelExpense expense, Guid actorId, string? actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var id = Guid.NewGuid();
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tran;
                cmd.CommandText = @"
INSERT INTO dbo.HostelExpenses_HEX (HEX_Id, HEX_TenantId, HEX_StudentId, HEX_Category, HEX_Description, HEX_Amount, HEX_ExpenseDate, HEX_Billed, HEX_CreatedBy)
VALUES (@Id, @T, @StuId, @Cat, @Desc, @Amt, @Dt, 0, @Actor);";
                cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                cmd.Parameters.Add("@StuId", SqlDbType.UniqueIdentifier).Value = expense.StudentId;
                cmd.Parameters.Add("@Cat", SqlDbType.NVarChar, 30).Value = expense.Category.Trim().ToUpperInvariant();
                cmd.Parameters.Add("@Desc", SqlDbType.NVarChar, 300).Value = expense.Description.Trim();
                cmd.Parameters.Add("@Amt", SqlDbType.Decimal).Value = expense.Amount;
                cmd.Parameters.Add("@Dt", SqlDbType.Date).Value = expense.ExpenseDate.Date;
                cmd.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actorId;
                await cmd.ExecuteNonQueryAsync();
                await InsertAuditAsync(conn, tran, tenantId, actorId, actorName, "StudentExpenseAdded", "HostelExpense", id, new { expense.StudentId, expense.Category, expense.Amount });
                tran.Commit();
                return id;
            }
            catch { tran.Rollback(); throw; }
        }

        // ─── Reports & Audit Logs ────────────────────────────────────────────
        public async Task<List<HostelInvoice>> GetDuesReportAsync(Guid tenantId)
            => (await GetInvoicesAsync(tenantId, null, null, new HostelPagedQuery { Page = 1, PageSize = 200 }))
                .Items.Where(x => x.Balance > 0 && x.Status != "CANCELLED").ToList();

        public async Task<List<HostelPayment>> GetCollectionReportAsync(Guid tenantId, DateTime fromDate, DateTime toDate)
        {
            var list = new List<HostelPayment>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT p.*, i.HI_InvoiceNo, s.HS_FullName
FROM dbo.HostelPayments_HP p
INNER JOIN dbo.HostelInvoices_HI i ON i.HI_Id=p.HP_InvoiceId
INNER JOIN dbo.HostelStudents_HS s ON s.HS_Id=p.HP_StudentId
WHERE p.HP_TenantId=@T AND CAST(p.HP_PaidAt AS DATE) BETWEEN @From AND @To
ORDER BY p.HP_PaidAt DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@From", SqlDbType.Date).Value = fromDate.Date;
            cmd.Parameters.Add("@To", SqlDbType.Date).Value = toDate.Date;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(MapPayment(r, r["HI_InvoiceNo"] as string));
            return list;
        }

        public async Task<List<HostelAuditLog>> GetAuditLogsAsync(Guid tenantId, string? entity = null, int top = 100)
        {
            var list = new List<HostelAuditLog>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT TOP (@Top) * FROM dbo.HostelAuditLogs_HAL WHERE HAL_TenantId=@T AND (@Ent IS NULL OR HAL_Entity=@Ent) ORDER BY HAL_Timestamp DESC;";
            cmd.Parameters.Add("@Top", SqlDbType.Int).Value = top;
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Ent", SqlDbType.NVarChar, 80).Value = string.IsNullOrWhiteSpace(entity) ? DBNull.Value : entity;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new HostelAuditLog
                {
                    Id = (Guid)r["HAL_Id"],
                    UserName = r["HAL_UserName"] as string,
                    Action = r["HAL_Action"].ToString() ?? string.Empty,
                    Entity = r["HAL_Entity"].ToString() ?? string.Empty,
                    EntityId = (Guid)r["HAL_EntityId"],
                    Details = r["HAL_Details"] as string,
                    Timestamp = Convert.ToDateTime(r["HAL_Timestamp"])
                });
            }
            return list;
        }

        // ─── Private Helpers ─────────────────────────────────────────────────
        private async Task<List<HostelPayment>> GetStudentPaymentsAsync(Guid tenantId, Guid studentId)
        {
            var list = new List<HostelPayment>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT p.*, i.HI_InvoiceNo, s.HS_FullName
FROM dbo.HostelPayments_HP p
INNER JOIN dbo.HostelInvoices_HI i ON i.HI_Id=p.HP_InvoiceId
INNER JOIN dbo.HostelStudents_HS s ON s.HS_Id=p.HP_StudentId
WHERE p.HP_TenantId=@T AND p.HP_StudentId=@S
ORDER BY p.HP_PaidAt DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = studentId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(MapPayment(r, r["HI_InvoiceNo"] as string));
            return list;
        }

        private static async Task<HostelInvoice> CreateInvoiceInTranAsync(
            SqlConnection conn, SqlTransaction tran, Guid tenantId, Guid studentId, string prefix,
            DateTime issueDate, DateTime dueDate, string? billingMonth, string invoiceType,
            List<(string Desc, decimal Qty, decimal Price)> items,
            decimal tax, decimal discount, string? discountReason, decimal lateFee, string? notes, Guid? actorId)
        {
            var invId = Guid.NewGuid();
            var invNo = await NextSeqInTranAsync(conn, tran, tenantId, prefix, issueDate.Year, 5);
            decimal sub = items.Sum(x => Math.Round(x.Qty * x.Price, 2));
            decimal total = Math.Round(sub + tax + lateFee - discount, 2);
            string status = total <= 0m ? "PAID" : "UNPAID";

            using (var c = conn.CreateCommand())
            {
                c.Transaction = tran;
                c.CommandText = @"
INSERT INTO dbo.HostelInvoices_HI
    (HI_Id, HI_TenantId, HI_InvoiceNo, HI_StudentId, HI_IssueDate, HI_DueDate, HI_BillingMonth, HI_InvoiceType,
     HI_Subtotal, HI_Discount, HI_DiscountReason, HI_LateFee, HI_Tax, HI_Total, HI_PaidAmount, HI_Status, HI_Notes, HI_CreatedBy)
VALUES
    (@Id, @T, @No, @StuId, @Issue, @Due, @Bm, @Type,
     @Sub, @Disc, @DiscRsn, @Late, @Tax, @Total, 0, @Status, @Notes, @Actor);";
                c.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = invId;
                c.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                c.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = invNo;
                c.Parameters.Add("@StuId", SqlDbType.UniqueIdentifier).Value = studentId;
                c.Parameters.Add("@Issue", SqlDbType.Date).Value = issueDate;
                c.Parameters.Add("@Due", SqlDbType.Date).Value = dueDate;
                c.Parameters.Add("@Bm", SqlDbType.NVarChar, 7).Value = (object?)billingMonth ?? DBNull.Value;
                c.Parameters.Add("@Type", SqlDbType.NVarChar, 20).Value = invoiceType;
                c.Parameters.Add("@Sub", SqlDbType.Decimal).Value = sub;
                c.Parameters.Add("@Disc", SqlDbType.Decimal).Value = discount;
                c.Parameters.Add("@DiscRsn", SqlDbType.NVarChar, 300).Value = (object?)discountReason ?? DBNull.Value;
                c.Parameters.Add("@Late", SqlDbType.Decimal).Value = lateFee;
                c.Parameters.Add("@Tax", SqlDbType.Decimal).Value = tax;
                c.Parameters.Add("@Total", SqlDbType.Decimal).Value = total;
                c.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = status;
                c.Parameters.Add("@Notes", SqlDbType.NVarChar, 500).Value = (object?)notes ?? DBNull.Value;
                c.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = (object?)actorId ?? DBNull.Value;
                await c.ExecuteNonQueryAsync();
            }

            foreach (var it in items)
            {
                using var ic = conn.CreateCommand();
                ic.Transaction = tran;
                ic.CommandText = "INSERT INTO dbo.HostelInvoiceItems_HII (HII_Id, HII_InvoiceId, HII_Description, HII_Quantity, HII_UnitPrice) VALUES (NEWID(), @InvId, @Desc, @Qty, @Price);";
                ic.Parameters.Add("@InvId", SqlDbType.UniqueIdentifier).Value = invId;
                ic.Parameters.Add("@Desc", SqlDbType.NVarChar, 250).Value = it.Desc;
                ic.Parameters.Add("@Qty", SqlDbType.Decimal).Value = it.Qty;
                ic.Parameters.Add("@Price", SqlDbType.Decimal).Value = it.Price;
                await ic.ExecuteNonQueryAsync();
            }

            return new HostelInvoice
            {
                Id = invId,
                TenantId = tenantId,
                InvoiceNo = invNo,
                StudentId = studentId,
                IssueDate = issueDate,
                DueDate = dueDate,
                BillingMonth = billingMonth,
                InvoiceType = invoiceType,
                Subtotal = sub,
                Discount = discount,
                LateFee = lateFee,
                Tax = tax,
                Total = total,
                PaidAmount = 0m,
                Balance = total,
                Status = status
            };
        }

        private static async Task<string> NextSeqInTranAsync(SqlConnection conn, SqlTransaction tran, Guid tenantId, string prefix, int year, int padLen)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandText = @"
DECLARE @Next INT;
SELECT @Next = HSQ_LastValue + 1
FROM dbo.HostelSequences_HSQ WITH (UPDLOCK, HOLDLOCK)
WHERE HSQ_TenantId=@T AND HSQ_Prefix=@P AND HSQ_Year=@Y;

IF @Next IS NULL
BEGIN
    SET @Next = 1;
    INSERT INTO dbo.HostelSequences_HSQ (HSQ_TenantId, HSQ_Prefix, HSQ_Year, HSQ_LastValue) VALUES (@T, @P, @Y, @Next);
END
ELSE
BEGIN
    UPDATE dbo.HostelSequences_HSQ SET HSQ_LastValue = @Next WHERE HSQ_TenantId=@T AND HSQ_Prefix=@P AND HSQ_Year=@Y;
END
SELECT @Next;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@P", SqlDbType.NVarChar, 20).Value = prefix;
            cmd.Parameters.Add("@Y", SqlDbType.Int).Value = year;
            int val = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            return $"{prefix}-{year}-{val.ToString().PadLeft(padLen, '0')}";
        }

        private static async Task InsertAuditAsync(SqlConnection conn, SqlTransaction tran, Guid tenantId, Guid? userId, string? userName, string action, string entity, Guid entityId, object details)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandText = "INSERT INTO dbo.HostelAuditLogs_HAL (HAL_Id, HAL_TenantId, HAL_UserId, HAL_UserName, HAL_Action, HAL_Entity, HAL_EntityId, HAL_Details) VALUES (NEWID(), @T, @U, @Un, @A, @E, @Eid, @Det);";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@U", SqlDbType.UniqueIdentifier).Value = (object?)userId ?? DBNull.Value;
            cmd.Parameters.Add("@Un", SqlDbType.NVarChar, 150).Value = (object?)userName ?? DBNull.Value;
            cmd.Parameters.Add("@A", SqlDbType.NVarChar, 80).Value = action;
            cmd.Parameters.Add("@E", SqlDbType.NVarChar, 80).Value = entity;
            cmd.Parameters.Add("@Eid", SqlDbType.UniqueIdentifier).Value = entityId;
            cmd.Parameters.Add("@Det", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(details);
            await cmd.ExecuteNonQueryAsync();
        }

        private static HostelApplication MapApplication(SqlDataReader r) => new()
        {
            Id = (Guid)r["HA_Id"],
            TenantId = (Guid)r["HA_TenantId"],
            ApplicationNo = r["HA_ApplicationNo"].ToString() ?? string.Empty,
            FullName = r["HA_FullName"].ToString() ?? string.Empty,
            Phone = r["HA_Phone"].ToString() ?? string.Empty,
            Email = r["HA_Email"].ToString() ?? string.Empty,
            Gender = r["HA_Gender"].ToString() ?? string.Empty,
            GuardianName = r["HA_GuardianName"].ToString() ?? string.Empty,
            GuardianPhone = r["HA_GuardianPhone"].ToString() ?? string.Empty,
            CourseInstitution = r["HA_CourseInstitution"].ToString() ?? string.Empty,
            PreferredRoomType = r["HA_PreferredRoomType"].ToString() ?? string.Empty,
            PreferredCheckInDate = Convert.ToDateTime(r["HA_PreferredCheckInDate"]),
            IdProofNumber = r["HA_IdProofNumber"].ToString() ?? string.Empty,
            IdProofDocUrl = r["HA_IdProofDocUrl"] as string,
            Status = r["HA_Status"].ToString() ?? "PENDING",
            ReviewedBy = r["HA_ReviewedBy"] as Guid?,
            ReviewedByName = r["HA_ReviewedByName"] as string,
            ReviewedAt = r["HA_ReviewedAt"] as DateTime?,
            Remarks = r["HA_Remarks"] as string,
            CreatedAt = Convert.ToDateTime(r["HA_CreatedAt"])
        };

        private static HostelStudent MapStudent(SqlDataReader r) => new()
        {
            Id = (Guid)r["HS_Id"],
            TenantId = (Guid)r["HS_TenantId"],
            StudentCode = r["HS_StudentCode"].ToString() ?? string.Empty,
            ApplicationId = r["HS_ApplicationId"] as Guid?,
            FullName = r["HS_FullName"].ToString() ?? string.Empty,
            Phone = r["HS_Phone"].ToString() ?? string.Empty,
            Email = r["HS_Email"].ToString() ?? string.Empty,
            Gender = r["HS_Gender"].ToString() ?? string.Empty,
            GuardianName = r["HS_GuardianName"].ToString() ?? string.Empty,
            GuardianPhone = r["HS_GuardianPhone"].ToString() ?? string.Empty,
            CourseInstitution = r["HS_CourseInstitution"].ToString() ?? string.Empty,
            IdProofNumber = r["HS_IdProofNumber"].ToString() ?? string.Empty,
            IdProofDocUrl = r["HS_IdProofDocUrl"] as string,
            BedId = r["HS_BedId"] as Guid?,
            BedNo = r["HBD_BedNo"] as string,
            RoomNo = r["HR_RoomNo"] as string,
            RoomType = r["HR_Type"] as string,
            BlockName = r["HB_Name"] as string,
            FeePlanId = (Guid)r["HS_FeePlanId"],
            FeePlanName = r["HFP_Name"] as string,
            SecurityDepositHeld = Convert.ToDecimal(r["HS_SecurityDepositHeld"]),
            AdmissionDate = Convert.ToDateTime(r["HS_AdmissionDate"]),
            LeavingDate = r["HS_LeavingDate"] as DateTime?,
            Status = r["HS_Status"].ToString() ?? "ACTIVE",
            TotalOutstanding = Convert.ToDecimal(r["OutDues"])
        };

        private static HostelInvoice MapInvoice(SqlDataReader r) => new()
        {
            Id = (Guid)r["HI_Id"],
            TenantId = (Guid)r["HI_TenantId"],
            InvoiceNo = r["HI_InvoiceNo"].ToString() ?? string.Empty,
            StudentId = (Guid)r["HI_StudentId"],
            StudentCode = r["HS_StudentCode"].ToString() ?? string.Empty,
            StudentName = r["HS_FullName"].ToString() ?? string.Empty,
            StudentPhone = r["HS_Phone"].ToString() ?? string.Empty,
            StudentEmail = r["HS_Email"] as string,
            BedRoomLabel = r["BedLabel"] as string,
            IssueDate = Convert.ToDateTime(r["HI_IssueDate"]),
            DueDate = Convert.ToDateTime(r["HI_DueDate"]),
            BillingMonth = r["HI_BillingMonth"] as string,
            InvoiceType = r["HI_InvoiceType"].ToString() ?? "ADMISSION",
            Subtotal = Convert.ToDecimal(r["HI_Subtotal"]),
            Discount = Convert.ToDecimal(r["HI_Discount"]),
            DiscountReason = r["HI_DiscountReason"] as string,
            LateFee = Convert.ToDecimal(r["HI_LateFee"]),
            Tax = Convert.ToDecimal(r["HI_Tax"]),
            Total = Convert.ToDecimal(r["HI_Total"]),
            PaidAmount = Convert.ToDecimal(r["HI_PaidAmount"]),
            Balance = Convert.ToDecimal(r["HI_Balance"]),
            Status = r["HI_Status"].ToString() ?? "UNPAID",
            Notes = r["HI_Notes"] as string
        };

        private static HostelPayment MapPayment(SqlDataReader r, string? invoiceNo = null) => new()
        {
            Id = (Guid)r["HP_Id"],
            TenantId = (Guid)r["HP_TenantId"],
            ReceiptNo = r["HP_ReceiptNo"].ToString() ?? string.Empty,
            InvoiceId = (Guid)r["HP_InvoiceId"],
            InvoiceNo = invoiceNo,
            StudentId = (Guid)r["HP_StudentId"],
            StudentName = r["HS_FullName"] as string,
            Amount = Convert.ToDecimal(r["HP_Amount"]),
            Method = r["HP_Method"].ToString() ?? "CASH",
            Reference = r["HP_Reference"] as string,
            PaidAt = Convert.ToDateTime(r["HP_PaidAt"]),
            ReceivedByName = r["HP_ReceivedByName"] as string,
            Notes = r["HP_Notes"] as string
        };
    }
}
