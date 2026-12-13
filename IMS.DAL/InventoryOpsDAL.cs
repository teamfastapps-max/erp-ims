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
using IMS.Models.Operations;

namespace IMS.DAL
{
    public class InventoryOpsDAL : IInventoryOpsDAL
    {
        private readonly DBHelper _db;

        public InventoryOpsDAL(DBHelper db)
        {
            _db = db;
        }

        // ─── Stores & Taxonomy Masters ─────────────────────────────────────
        public async Task<List<InventoryStore>> GetStoresAsync(Guid tenantId, bool activeOnly = false)
        {
            var list = new List<InventoryStore>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM dbo.InventoryStores_IS WHERE IS_TenantId = @T AND (@Act = 0 OR IS_IsActive = 1) ORDER BY IS_Name;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Act", SqlDbType.Bit).Value = activeOnly;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new InventoryStore
                {
                    IS_Id = (Guid)r["IS_Id"],
                    IS_BranchId = r["IS_BranchId"] as Guid?,
                    IS_Name = r["IS_Name"].ToString() ?? string.Empty,
                    IS_Code = r["IS_Code"].ToString() ?? string.Empty,
                    IS_StoreType = r["IS_StoreType"].ToString() ?? "MAIN",
                    IS_InChargeStaffId = r["IS_InChargeStaffId"] as Guid?,
                    IS_InChargeName = r["IS_InChargeName"] as string,
                    IS_LocationDesc = r["IS_LocationDesc"] as string,
                    IS_IsActive = Convert.ToBoolean(r["IS_IsActive"])
                });
            }
            return list;
        }

        public async Task<Guid> SaveStoreAsync(Guid tenantId, InventoryStore s, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            bool isNew = s.IS_Id == Guid.Empty;
            if (isNew) s.IS_Id = Guid.NewGuid();
            if (string.IsNullOrWhiteSpace(s.IS_Code)) s.IS_Code = "STR-" + Guid.NewGuid().ToString("N")[..4].ToUpperInvariant();
            var branchId = s.IS_BranchId ?? await ExpenseOpsDAL.GetDefaultBranchIdAsync(conn, null, tenantId);

            using var cmd = conn.CreateCommand();
            cmd.CommandText = isNew
                ? @"INSERT INTO dbo.InventoryStores_IS (IS_Id, IS_TenantId, IS_BranchId, IS_Name, IS_Code, IS_StoreType, IS_InChargeStaffId, IS_InChargeName, IS_LocationDesc, IS_IsActive)
                    VALUES (@Id, @T, @B, @Name, @Code, @Typ, @StaffId, @StaffName, @Loc, @Act);"
                : @"UPDATE dbo.InventoryStores_IS SET IS_Name=@Name, IS_Code=@Code, IS_StoreType=@Typ, IS_InChargeStaffId=@StaffId, IS_InChargeName=@StaffName, IS_LocationDesc=@Loc, IS_IsActive=@Act, IS_UpdatedAt=SYSUTCDATETIME() WHERE IS_Id=@Id AND IS_TenantId=@T;";
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = s.IS_Id;
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@B", SqlDbType.UniqueIdentifier).Value = branchId != Guid.Empty ? branchId : DBNull.Value;
            cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 150).Value = s.IS_Name.Trim();
            cmd.Parameters.Add("@Code", SqlDbType.NVarChar, 50).Value = s.IS_Code.Trim();
            cmd.Parameters.Add("@Typ", SqlDbType.NVarChar, 30).Value = s.IS_StoreType;
            cmd.Parameters.Add("@StaffId", SqlDbType.UniqueIdentifier).Value = (object?)s.IS_InChargeStaffId ?? DBNull.Value;
            cmd.Parameters.Add("@StaffName", SqlDbType.NVarChar, 150).Value = (object?)s.IS_InChargeName ?? DBNull.Value;
            cmd.Parameters.Add("@Loc", SqlDbType.NVarChar, 250).Value = (object?)s.IS_LocationDesc ?? DBNull.Value;
            cmd.Parameters.Add("@Act", SqlDbType.Bit).Value = s.IS_IsActive;
            await cmd.ExecuteNonQueryAsync();
            await ExpenseOpsDAL.InsertAuditAsync(conn, null, tenantId, userId, isNew ? "StoreCreated" : "StoreUpdated", "InventoryStore", s.IS_Id, null, JsonSerializer.Serialize(new { s.IS_Name, s.IS_Code }));
            return s.IS_Id;
        }

        public async Task<List<(Guid Id, string Name, string Code)>> GetProductCategoriesAsync(Guid tenantId)
        {
            var list = new List<(Guid, string, string)>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT PC_Id, PC_CategoryName, PC_CategoryCode FROM dbo.ProductCategory_PC WHERE PC_TenantId = @T AND PC_IsActive = 1 ORDER BY PC_CategoryName;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(((Guid)r["PC_Id"], r["PC_CategoryName"].ToString()!, r["PC_CategoryCode"].ToString()!));
            return list;
        }

        public async Task<List<(Guid Id, string Name, string Code, string? BaseUnit, decimal Factor)>> GetProductUnitsAsync(Guid tenantId)
        {
            var list = new List<(Guid, string, string, string?, decimal)>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT PU_Id, PU_UnitName, PU_UnitCode, PU_BaseUnitCode, ISNULL(PU_ConversionFactor, 1) AS Fac FROM dbo.ProductUnit_PU WHERE PU_TenantId = @T AND PU_IsActive = 1 ORDER BY PU_UnitName;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(((Guid)r["PU_Id"], r["PU_UnitName"].ToString()!, r["PU_UnitCode"].ToString()!, r["PU_BaseUnitCode"] as string, Convert.ToDecimal(r["Fac"])));
            return list;
        }

        public async Task<List<(Guid Id, string Name, string Code)>> GetProductBrandsAsync(Guid tenantId)
        {
            var list = new List<(Guid, string, string)>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT PB_Id, PB_BrandName, PB_BrandCode FROM dbo.ProductBrand_PB WHERE PB_TenantId = @T AND PB_IsActive = 1 ORDER BY PB_BrandName;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(((Guid)r["PB_Id"], r["PB_BrandName"].ToString()!, r["PB_BrandCode"].ToString()!));
            return list;
        }

        public async Task<Guid> SaveInventoryItemAsync(Guid tenantId, InventoryItem item, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                bool isNew = item.II_Id == Guid.Empty;
                if (isNew) item.II_Id = Guid.NewGuid();
                if (string.IsNullOrWhiteSpace(item.II_Sku))
                    item.II_Sku = await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "SKU");
                if (string.IsNullOrWhiteSpace(item.II_Barcode))
                    item.II_Barcode = item.II_Sku;

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = isNew
                        ? @"INSERT INTO dbo.InventoryItems_II
                            (II_Id, II_TenantId, II_Sku, II_Barcode, II_Name, II_CategoryId, II_UnitId, II_BrandId, II_ItemType,
                             II_OpeningStock, II_ReorderLevel, II_MaxLevel, II_DefaultVendorId, II_DefaultStoreId,
                             II_PurchasePrice, II_SellingPrice, II_TaxRate, II_PickStrategy, II_DepreciationPercent, II_LocationRack, II_IsActive)
                            VALUES (@Id, @T, @Sku, @Bar, @Name, @Cat, @Unit, @Brand, @Typ,
                                    @Open, @Reorder, @Max, @Vend, @Store,
                                    @Pur, @Sell, @Tax, @Strat, @Dep, @Rack, @Act);"
                        : @"UPDATE dbo.InventoryItems_II
                            SET II_Name=@Name, II_Barcode=@Bar, II_CategoryId=@Cat, II_UnitId=@Unit, II_BrandId=@Brand, II_ItemType=@Typ,
                                II_ReorderLevel=@Reorder, II_MaxLevel=@Max, II_DefaultVendorId=@Vend, II_DefaultStoreId=@Store,
                                II_PurchasePrice=@Pur, II_SellingPrice=@Sell, II_TaxRate=@Tax, II_PickStrategy=@Strat,
                                II_DepreciationPercent=@Dep, II_LocationRack=@Rack, II_IsActive=@Act, II_UpdatedAt=SYSUTCDATETIME()
                            WHERE II_Id=@Id AND II_TenantId=@T;";
                    cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = item.II_Id;
                    cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    cmd.Parameters.Add("@Sku", SqlDbType.NVarChar, 60).Value = item.II_Sku.Trim();
                    cmd.Parameters.Add("@Bar", SqlDbType.NVarChar, 100).Value = (object?)item.II_Barcode ?? DBNull.Value;
                    cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 200).Value = item.II_Name.Trim();
                    cmd.Parameters.Add("@Cat", SqlDbType.UniqueIdentifier).Value = item.II_CategoryId;
                    cmd.Parameters.Add("@Unit", SqlDbType.UniqueIdentifier).Value = item.II_UnitId;
                    cmd.Parameters.Add("@Brand", SqlDbType.UniqueIdentifier).Value = (object?)item.II_BrandId ?? DBNull.Value;
                    cmd.Parameters.Add("@Typ", SqlDbType.NVarChar, 20).Value = item.II_ItemType;
                    cmd.Parameters.Add("@Open", SqlDbType.Decimal).Value = item.II_OpeningStock;
                    cmd.Parameters.Add("@Reorder", SqlDbType.Decimal).Value = item.II_ReorderLevel;
                    cmd.Parameters.Add("@Max", SqlDbType.Decimal).Value = (object?)item.II_MaxLevel ?? DBNull.Value;
                    cmd.Parameters.Add("@Vend", SqlDbType.UniqueIdentifier).Value = (object?)item.II_DefaultVendorId ?? DBNull.Value;
                    cmd.Parameters.Add("@Store", SqlDbType.UniqueIdentifier).Value = (object?)item.II_DefaultStoreId ?? DBNull.Value;
                    cmd.Parameters.Add("@Pur", SqlDbType.Decimal).Value = item.II_PurchasePrice;
                    cmd.Parameters.Add("@Sell", SqlDbType.Decimal).Value = item.II_SellingPrice;
                    cmd.Parameters.Add("@Tax", SqlDbType.Decimal).Value = item.II_TaxRate;
                    cmd.Parameters.Add("@Strat", SqlDbType.NVarChar, 10).Value = item.II_PickStrategy;
                    cmd.Parameters.Add("@Dep", SqlDbType.Decimal).Value = item.II_DepreciationPercent;
                    cmd.Parameters.Add("@Rack", SqlDbType.NVarChar, 100).Value = (object?)item.II_LocationRack ?? DBNull.Value;
                    cmd.Parameters.Add("@Act", SqlDbType.Bit).Value = item.II_IsActive;
                    await cmd.ExecuteNonQueryAsync();
                }

                if (isNew && item.II_OpeningStock > 0 && item.II_DefaultStoreId.HasValue)
                {
                    await AddBatchAndLedgerInTranAsync(conn, tran, tenantId, item.II_DefaultStoreId.Value, item.II_Id,
                        $"OPEN-{DateTime.UtcNow:yyyy}", null, item.II_PurchasePrice, item.II_OpeningStock,
                        "OPENING", "OPENING", item.II_Id, item.II_Sku, "Opening stock balance", userId);
                }

                await ExpenseOpsDAL.InsertAuditAsync(conn, tran, tenantId, userId, isNew ? "ItemCreated" : "ItemUpdated", "InventoryItem", item.II_Id, null, JsonSerializer.Serialize(new { item.II_Sku, item.II_Name }));
                tran.Commit();
                return item.II_Id;
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<List<InventoryItem>> GetItemsWithStockAsync(
            Guid tenantId, Guid? storeId = null, string? itemType = null, bool lowStockOnly = false, string? search = null)
        {
            var sb = new StringBuilder(@"
SELECT ii.*, pc.PC_CategoryName, pu.PU_UnitName, pb.PB_BrandName, v.V_Name, st.IS_Name,
       ISNULL(stk.Qty, 0) AS CurrentStock, ISNULL(stk.Val, 0) AS StockVal
FROM dbo.InventoryItems_II ii
INNER JOIN dbo.ProductCategory_PC pc ON pc.PC_Id = ii.II_CategoryId
INNER JOIN dbo.ProductUnit_PU pu ON pu.PU_Id = ii.II_UnitId
LEFT JOIN dbo.ProductBrand_PB pb ON pb.PB_Id = ii.II_BrandId
LEFT JOIN dbo.Vendors_V v ON v.V_Id = ii.II_DefaultVendorId
LEFT JOIN dbo.InventoryStores_IS st ON st.IS_Id = ii.II_DefaultStoreId
OUTER APPLY (
    SELECT SUM(b.ISB_RemainingQty) AS Qty, SUM(b.ISB_RemainingQty * b.ISB_UnitCost) AS Val
    FROM dbo.InventoryStockBatches_ISB b
    WHERE b.ISB_TenantId = @T AND b.ISB_ItemId = ii.II_Id AND b.ISB_RemainingQty > 0
      AND (@StoreId IS NULL OR b.ISB_StoreId = @StoreId)
) stk
WHERE ii.II_TenantId = @T AND ii.II_IsActive = 1");

            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@StoreId", SqlDbType.UniqueIdentifier).Value = (object?)storeId ?? DBNull.Value;

            if (!string.IsNullOrWhiteSpace(itemType)) { sb.Append(" AND ii.II_ItemType = UPPER(@Typ)"); cmd.Parameters.Add("@Typ", SqlDbType.NVarChar, 20).Value = itemType.Trim(); }
            if (lowStockOnly) sb.Append(" AND ISNULL(stk.Qty, 0) <= ii.II_ReorderLevel");
            if (!string.IsNullOrWhiteSpace(search)) { sb.Append(" AND (ii.II_Name LIKE @Q OR ii.II_Sku LIKE @Q OR ii.II_Barcode LIKE @Q)"); cmd.Parameters.Add("@Q", SqlDbType.NVarChar, 150).Value = $"%{search.Trim()}%"; }

            sb.Append(" ORDER BY ii.II_Name;");
            cmd.CommandText = sb.ToString();

            var list = new List<InventoryItem>();
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(MapItem(r));
            return list;
        }

        public async Task<InventoryItem?> GetItemByIdAsync(Guid tenantId, Guid itemId, Guid? storeId = null)
        {
            var items = await GetItemsWithStockAsync(tenantId, storeId);
            return items.FirstOrDefault(x => x.II_Id == itemId);
        }

        public async Task<decimal> GetAvailableStockAsync(Guid tenantId, Guid storeId, Guid itemId)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT ISNULL(SUM(ISB_RemainingQty), 0) FROM dbo.InventoryStockBatches_ISB WHERE ISB_TenantId = @T AND ISB_StoreId = @S AND ISB_ItemId = @I AND ISB_RemainingQty > 0;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = storeId;
            cmd.Parameters.Add("@I", SqlDbType.UniqueIdentifier).Value = itemId;
            await conn.OpenAsync();
            return Convert.ToDecimal(await cmd.ExecuteScalarAsync());
        }

        public async Task<List<StockLedgerRowDto>> GetStockLedgerAsync(Guid tenantId, Guid? storeId = null, Guid? itemId = null)
        {
            var list = new List<StockLedgerRowDto>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 300 l.*, s.IS_Name AS StoreName, ii.II_Name AS ItemName, ii.II_Sku AS ItemSku
FROM dbo.InventoryStockLedger_ISL l
INNER JOIN dbo.InventoryStores_IS s ON s.IS_Id = l.ISL_StoreId
INNER JOIN dbo.InventoryItems_II ii ON ii.II_Id = l.ISL_ItemId
WHERE l.ISL_TenantId = @T
  AND (@S IS NULL OR l.ISL_StoreId = @S)
  AND (@I IS NULL OR l.ISL_ItemId = @I)
ORDER BY l.ISL_CreatedAt DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = (object?)storeId ?? DBNull.Value;
            cmd.Parameters.Add("@I", SqlDbType.UniqueIdentifier).Value = (object?)itemId ?? DBNull.Value;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new StockLedgerRowDto
                {
                    ISL_Id = (Guid)r["ISL_Id"],
                    StoreName = r["StoreName"].ToString() ?? string.Empty,
                    ItemName = r["ItemName"].ToString() ?? string.Empty,
                    ItemSku = r["ItemSku"].ToString() ?? string.Empty,
                    ISL_TxnType = r["ISL_TxnType"].ToString() ?? string.Empty,
                    ISL_QtyDelta = Convert.ToDecimal(r["ISL_QtyDelta"]),
                    ISL_UnitCost = Convert.ToDecimal(r["ISL_UnitCost"]),
                    ISL_TotalValue = Convert.ToDecimal(r["ISL_TotalValue"]),
                    ISL_BalanceAfter = Convert.ToDecimal(r["ISL_BalanceAfter"]),
                    ISL_ReferenceNumber = r["ISL_ReferenceNumber"] as string,
                    ISL_Remarks = r["ISL_Remarks"] as string,
                    ISL_CreatedAt = Convert.ToDateTime(r["ISL_CreatedAt"])
                });
            }
            return list;
        }

        // ─── Requisitions ───────────────────────────────────────────────────
        public async Task<(Guid Id, string Number)> CreateRequisitionAsync(Guid tenantId, RequisitionCreateRequest req, Guid userId, string userName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var id = Guid.NewGuid();
                var no = await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "REQ");
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = @"
INSERT INTO dbo.InventoryRequisitions_IR (IR_Id, IR_TenantId, IR_ReqNumber, IR_StoreId, IR_DepartmentId, IR_RequestedBy, IR_RequestedByName, IR_ReqDate, IR_Reason, IR_Status)
VALUES (@Id, @T, @No, @Store, @Dept, @By, @Name, CAST(SYSUTCDATETIME() AS DATE), @Reason, N'Pending');";
                    cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                    cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    cmd.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = no;
                    cmd.Parameters.Add("@Store", SqlDbType.UniqueIdentifier).Value = req.StoreId;
                    cmd.Parameters.Add("@Dept", SqlDbType.UniqueIdentifier).Value = (object?)req.DepartmentId ?? DBNull.Value;
                    cmd.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId;
                    cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 150).Value = userName;
                    cmd.Parameters.Add("@Reason", SqlDbType.NVarChar, 400).Value = (object?)req.Reason ?? DBNull.Value;
                    await cmd.ExecuteNonQueryAsync();
                }

                foreach (var ln in req.Lines.Where(l => l.Quantity > 0))
                {
                    using var lcmd = conn.CreateCommand();
                    lcmd.Transaction = tran;
                    lcmd.CommandText = "INSERT INTO dbo.InventoryRequisitionItems_IRI (IRI_Id, IRI_RequisitionId, IRI_ItemId, IRI_RequestedQty) VALUES (NEWID(), @Req, @Item, @Qty);";
                    lcmd.Parameters.Add("@Req", SqlDbType.UniqueIdentifier).Value = id;
                    lcmd.Parameters.Add("@Item", SqlDbType.UniqueIdentifier).Value = ln.ItemId;
                    lcmd.Parameters.Add("@Qty", SqlDbType.Decimal).Value = ln.Quantity;
                    await lcmd.ExecuteNonQueryAsync();
                }

                tran.Commit();
                return (id, no);
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<List<RequisitionDto>> GetRequisitionsAsync(Guid tenantId, Guid? requestedByFilter = null)
        {
            var map = new Dictionary<Guid, RequisitionDto>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT ir.*, s.IS_Name AS StoreName, d.D_Name AS DeptName
FROM dbo.InventoryRequisitions_IR ir
INNER JOIN dbo.InventoryStores_IS s ON s.IS_Id = ir.IR_StoreId
LEFT JOIN dbo.Departments_D d ON d.D_Id = ir.IR_DepartmentId
WHERE ir.IR_TenantId = @T AND (@By IS NULL OR ir.IR_RequestedBy = @By)
ORDER BY ir.IR_CreatedAt DESC;

SELECT iri.*, ii.II_Name, ii.II_Sku
FROM dbo.InventoryRequisitionItems_IRI iri
INNER JOIN dbo.InventoryRequisitions_IR ir ON ir.IR_Id = iri.IRI_RequisitionId
INNER JOIN dbo.InventoryItems_II ii ON ii.II_Id = iri.IRI_ItemId
WHERE ir.IR_TenantId = @T AND (@By IS NULL OR ir.IR_RequestedBy = @By);";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = (object?)requestedByFilter ?? DBNull.Value;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var id = (Guid)r["IR_Id"];
                map[id] = new RequisitionDto
                {
                    IR_Id = id,
                    IR_ReqNumber = r["IR_ReqNumber"].ToString() ?? string.Empty,
                    IR_StoreId = (Guid)r["IR_StoreId"],
                    StoreName = r["StoreName"].ToString() ?? string.Empty,
                    DepartmentName = r["DeptName"] as string,
                    IR_RequestedBy = (Guid)r["IR_RequestedBy"],
                    IR_RequestedByName = r["IR_RequestedByName"].ToString() ?? string.Empty,
                    IR_ReqDate = Convert.ToDateTime(r["IR_ReqDate"]),
                    IR_Reason = r["IR_Reason"] as string,
                    IR_Status = r["IR_Status"].ToString() ?? "Pending",
                    IR_RejectionReason = r["IR_RejectionReason"] as string
                };
            }
            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync())
                {
                    var reqId = (Guid)r["IRI_RequisitionId"];
                    if (map.TryGetValue(reqId, out var dto))
                    {
                        dto.Lines.Add(new RequisitionLineDto
                        {
                            IRI_Id = (Guid)r["IRI_Id"],
                            IRI_ItemId = (Guid)r["IRI_ItemId"],
                            ItemName = r["II_Name"].ToString() ?? string.Empty,
                            ItemSku = r["II_Sku"].ToString() ?? string.Empty,
                            IRI_RequestedQty = Convert.ToDecimal(r["IRI_RequestedQty"]),
                            IRI_ApprovedQty = Convert.ToDecimal(r["IRI_ApprovedQty"]),
                            IRI_IssuedQty = Convert.ToDecimal(r["IRI_IssuedQty"])
                        });
                    }
                }
            }
            return map.Values.ToList();
        }

        public async Task<bool> ApproveRejectRequisitionAsync(
            Guid tenantId, Guid reqId, bool approve, Dictionary<Guid, decimal>? approvedQtys, string? rejectReason, Guid actorId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                bool partial = false;
                if (approve)
                {
                    var lines = new List<(Guid LineId, Guid ItemId, decimal ReqQty)>();
                    using (var sel = conn.CreateCommand())
                    {
                        sel.Transaction = tran;
                        sel.CommandText = "SELECT IRI_Id, IRI_ItemId, IRI_RequestedQty FROM dbo.InventoryRequisitionItems_IRI WHERE IRI_RequisitionId = @Req;";
                        sel.Parameters.Add("@Req", SqlDbType.UniqueIdentifier).Value = reqId;
                        using var r = await sel.ExecuteReaderAsync();
                        while (await r.ReadAsync()) lines.Add(((Guid)r["IRI_Id"], (Guid)r["IRI_ItemId"], Convert.ToDecimal(r["IRI_RequestedQty"])));
                    }

                    foreach (var l in lines)
                    {
                        decimal appQty = l.ReqQty;
                        if (approvedQtys != null && approvedQtys.TryGetValue(l.LineId, out var custom))
                            appQty = Math.Clamp(custom, 0m, l.ReqQty);
                        else if (approvedQtys != null && approvedQtys.TryGetValue(l.ItemId, out var customByItem))
                            appQty = Math.Clamp(customByItem, 0m, l.ReqQty);

                        if (appQty < l.ReqQty) partial = true;
                        using var ul = conn.CreateCommand();
                        ul.Transaction = tran;
                        ul.CommandText = "UPDATE dbo.InventoryRequisitionItems_IRI SET IRI_ApprovedQty = @Qty WHERE IRI_Id = @Id;";
                        ul.Parameters.Add("@Qty", SqlDbType.Decimal).Value = appQty;
                        ul.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = l.LineId;
                        await ul.ExecuteNonQueryAsync();
                    }
                }

                using var upd = conn.CreateCommand();
                upd.Transaction = tran;
                upd.CommandText = @"
UPDATE dbo.InventoryRequisitions_IR
SET IR_Status = @Status, IR_ApprovedBy = @By, IR_ApprovedAt = SYSUTCDATETIME(), IR_RejectionReason = @Reason
WHERE IR_Id = @Id AND IR_TenantId = @T AND IR_Status = N'Pending';";
                upd.Parameters.Add("@Status", SqlDbType.NVarChar, 25).Value = !approve ? "Rejected" : (partial ? "PartialApproved" : "Approved");
                upd.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = actorId == Guid.Empty ? DBNull.Value : actorId;
                upd.Parameters.Add("@Reason", SqlDbType.NVarChar, 400).Value = (object?)rejectReason ?? DBNull.Value;
                upd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = reqId;
                upd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                int rows = await upd.ExecuteNonQueryAsync();
                if (rows == 0) { tran.Rollback(); return false; }

                await ExpenseOpsDAL.InsertAuditAsync(conn, tran, tenantId, actorId, approve ? "RequisitionApproved" : "RequisitionRejected", "Requisition", reqId, null, JsonSerializer.Serialize(new { approve, partial, rejectReason }));
                tran.Commit();
                return true;
            }
            catch { tran.Rollback(); throw; }
        }

        // ─── Purchase Orders, GRNs & Vendor Payments ────────────────────────
        public async Task<List<PurchaseOrderDto>> GetPurchaseOrdersAsync(Guid tenantId)
        {
            var map = new Dictionary<Guid, PurchaseOrderDto>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT po.*, v.V_Name AS VendorName, s.IS_Name AS StoreName
FROM dbo.PurchaseOrders_PO po
INNER JOIN dbo.Vendors_V v ON v.V_Id = po.PO_VendorId
INNER JOIN dbo.InventoryStores_IS s ON s.IS_Id = po.PO_StoreId
WHERE po.PO_TenantId = @T ORDER BY po.PO_CreatedAt DESC;

SELECT poi.*, ii.II_Name, ii.II_Sku
FROM dbo.PurchaseOrderItems_POI poi
INNER JOIN dbo.PurchaseOrders_PO po ON po.PO_Id = poi.POI_PurchaseOrderId
INNER JOIN dbo.InventoryItems_II ii ON ii.II_Id = poi.POI_ItemId
WHERE po.PO_TenantId = @T;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var id = (Guid)r["PO_Id"];
                map[id] = new PurchaseOrderDto
                {
                    PO_Id = id,
                    PO_PoNumber = r["PO_PoNumber"].ToString() ?? string.Empty,
                    PO_VendorId = (Guid)r["PO_VendorId"],
                    VendorName = r["VendorName"].ToString() ?? string.Empty,
                    PO_StoreId = (Guid)r["PO_StoreId"],
                    StoreName = r["StoreName"].ToString() ?? string.Empty,
                    PO_OrderDate = Convert.ToDateTime(r["PO_OrderDate"]),
                    PO_Subtotal = Convert.ToDecimal(r["PO_Subtotal"]),
                    PO_TaxAmount = Convert.ToDecimal(r["PO_TaxAmount"]),
                    PO_TotalAmount = Convert.ToDecimal(r["PO_TotalAmount"]),
                    PO_Status = r["PO_Status"].ToString() ?? "Issued"
                };
            }
            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync())
                {
                    var pid = (Guid)r["POI_PurchaseOrderId"];
                    if (map.TryGetValue(pid, out var dto))
                    {
                        dto.Lines.Add(new PoLineDto
                        {
                            POI_Id = (Guid)r["POI_Id"],
                            POI_ItemId = (Guid)r["POI_ItemId"],
                            ItemName = r["II_Name"].ToString() ?? string.Empty,
                            ItemSku = r["II_Sku"].ToString() ?? string.Empty,
                            POI_OrderedQty = Convert.ToDecimal(r["POI_OrderedQty"]),
                            POI_ReceivedQty = Convert.ToDecimal(r["POI_ReceivedQty"]),
                            POI_UnitPrice = Convert.ToDecimal(r["POI_UnitPrice"]),
                            POI_TaxRate = Convert.ToDecimal(r["POI_TaxRate"]),
                            POI_LineTotal = Convert.ToDecimal(r["POI_LineTotal"])
                        });
                    }
                }
            }
            return map.Values.ToList();
        }

        public async Task<(Guid Id, string Number)> CreatePurchaseOrderAsync(Guid tenantId, PurchaseOrderCreateRequest req, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var poId = Guid.NewGuid();
                var poNo = await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "PO");
                var ayId = req.AcademicYearId ?? await ExpenseOpsDAL.GetDefaultAcademicYearIdAsync(conn, tran, tenantId);
                decimal sub = 0m, tax = 0m;
                foreach (var l in req.Lines)
                {
                    var lineSub = Math.Round(l.OrderedQty * l.UnitPrice, 2);
                    var lineTax = Math.Round(lineSub * (l.TaxRate / 100m), 2);
                    sub += lineSub;
                    tax += lineTax;
                }
                decimal tot = sub + tax;

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = @"
INSERT INTO dbo.PurchaseOrders_PO (PO_Id, PO_TenantId, PO_PoNumber, PO_VendorId, PO_StoreId, PO_AcademicYearId, PO_OrderDate, PO_ExpectedDate, PO_Subtotal, PO_TaxAmount, PO_TotalAmount, PO_Status, PO_Notes, PO_CreatedBy)
VALUES (@Id, @T, @No, @V, @S, @Ay, CAST(SYSUTCDATETIME() AS DATE), @Exp, @Sub, @Tax, @Tot, N'Issued', @Notes, @By);";
                    cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = poId;
                    cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    cmd.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = poNo;
                    cmd.Parameters.Add("@V", SqlDbType.UniqueIdentifier).Value = req.VendorId;
                    cmd.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = req.StoreId;
                    cmd.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = ayId != Guid.Empty ? ayId : DBNull.Value;
                    cmd.Parameters.Add("@Exp", SqlDbType.Date).Value = (object?)req.ExpectedDate ?? DBNull.Value;
                    cmd.Parameters.Add("@Sub", SqlDbType.Decimal).Value = sub;
                    cmd.Parameters.Add("@Tax", SqlDbType.Decimal).Value = tax;
                    cmd.Parameters.Add("@Tot", SqlDbType.Decimal).Value = tot;
                    cmd.Parameters.Add("@Notes", SqlDbType.NVarChar, 500).Value = (object?)req.Notes ?? DBNull.Value;
                    cmd.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    await cmd.ExecuteNonQueryAsync();
                }

                foreach (var l in req.Lines.Where(x => x.OrderedQty > 0))
                {
                    var lineTotal = Math.Round(l.OrderedQty * l.UnitPrice * (1m + l.TaxRate / 100m), 2);
                    using var lc = conn.CreateCommand();
                    lc.Transaction = tran;
                    lc.CommandText = "INSERT INTO dbo.PurchaseOrderItems_POI (POI_Id, POI_PurchaseOrderId, POI_ItemId, POI_OrderedQty, POI_UnitPrice, POI_TaxRate, POI_LineTotal) VALUES (NEWID(), @Po, @Item, @Qty, @Price, @Tax, @Tot);";
                    lc.Parameters.Add("@Po", SqlDbType.UniqueIdentifier).Value = poId;
                    lc.Parameters.Add("@Item", SqlDbType.UniqueIdentifier).Value = l.ItemId;
                    lc.Parameters.Add("@Qty", SqlDbType.Decimal).Value = l.OrderedQty;
                    lc.Parameters.Add("@Price", SqlDbType.Decimal).Value = l.UnitPrice;
                    lc.Parameters.Add("@Tax", SqlDbType.Decimal).Value = l.TaxRate;
                    lc.Parameters.Add("@Tot", SqlDbType.Decimal).Value = lineTotal;
                    await lc.ExecuteNonQueryAsync();
                }

                tran.Commit();
                return (poId, poNo);
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<List<GrnRecordDto>> GetGrnsAsync(Guid tenantId)
        {
            var list = new List<GrnRecordDto>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT g.*, po.PO_PoNumber, v.V_Name AS VendorName, s.IS_Name AS StoreName
FROM dbo.GoodsReceipts_GRN g
LEFT JOIN dbo.PurchaseOrders_PO po ON po.PO_Id = g.GRN_PurchaseOrderId
INNER JOIN dbo.Vendors_V v ON v.V_Id = g.GRN_VendorId
INNER JOIN dbo.InventoryStores_IS s ON s.IS_Id = g.GRN_StoreId
WHERE g.GRN_TenantId = @T ORDER BY g.GRN_CreatedAt DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new GrnRecordDto
                {
                    GRN_Id = (Guid)r["GRN_Id"],
                    GRN_GrnNumber = r["GRN_GrnNumber"].ToString() ?? string.Empty,
                    PoNumber = r["PO_PoNumber"] as string,
                    GRN_VendorId = (Guid)r["GRN_VendorId"],
                    VendorName = r["VendorName"].ToString() ?? string.Empty,
                    StoreName = r["StoreName"].ToString() ?? string.Empty,
                    GRN_ReceivedDate = Convert.ToDateTime(r["GRN_ReceivedDate"]),
                    GRN_BillNumber = r["GRN_BillNumber"] as string,
                    GRN_Subtotal = Convert.ToDecimal(r["GRN_Subtotal"]),
                    GRN_TaxAmount = Convert.ToDecimal(r["GRN_TaxAmount"]),
                    GRN_TotalAmount = Convert.ToDecimal(r["GRN_TotalAmount"]),
                    GRN_PaidAmount = Convert.ToDecimal(r["GRN_PaidAmount"]),
                    GRN_LinkedExpenseId = r["GRN_LinkedExpenseId"] as Guid?
                });
            }
            return list;
        }

        public async Task<(Guid GrnId, string GrnNumber, Guid? LinkedExpenseId)> ReceiveGrnAsync(
            Guid tenantId, GrnCreateRequest req, Guid userId, string? userName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var grnId = Guid.NewGuid();
                var grnNo = await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "GRN");
                var ayId = req.AcademicYearId ?? await ExpenseOpsDAL.GetDefaultAcademicYearIdAsync(conn, tran, tenantId);
                var branchId = await ExpenseOpsDAL.GetDefaultBranchIdAsync(conn, tran, tenantId);

                decimal sub = 0m, tax = 0m;
                foreach (var l in req.Lines)
                {
                    var ls = Math.Round(l.ReceivedQty * l.UnitRate, 2);
                    var lt = Math.Round(ls * (l.TaxRate / 100m), 2);
                    sub += ls;
                    tax += lt;
                }
                decimal total = sub + tax;

                Guid? linkedExpId = null;
                if (req.CreateLinkedExpense && total > 0)
                {
                    Guid catId = req.ExpenseCategoryId ?? Guid.Empty;
                    if (catId == Guid.Empty)
                    {
                        using var catCmd = conn.CreateCommand();
                        catCmd.Transaction = tran;
                        catCmd.CommandText = "SELECT TOP 1 EC_Id FROM dbo.ExpenseCategories_EC WHERE EC_TenantId = @T AND EC_IsActive = 1 ORDER BY CASE WHEN EC_Code LIKE '%STAT%' THEN 0 ELSE 1 END;";
                        catCmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                        var catRes = await catCmd.ExecuteScalarAsync();
                        if (catRes != null && catRes != DBNull.Value) catId = (Guid)catRes;
                    }

                    if (catId != Guid.Empty)
                    {
                        linkedExpId = Guid.NewGuid();
                        var expNo = await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "EXP");
                        using var insExp = conn.CreateCommand();
                        insExp.Transaction = tran;
                        insExp.CommandText = @"
INSERT INTO dbo.Expenses_EXP
    (EXP_Id, EXP_TenantId, EXP_BranchId, EXP_ExpenseCategoryId, EXP_AcademicYearId, EXP_VendorId,
     EXP_ExpenseNumber, EXP_ExpenseDate, EXP_Amount, EXP_TaxAmount, EXP_TotalAmount, EXP_Description,
     EXP_BillNumber, EXP_PaymentModeCode, EXP_Status, EXP_ApprovedBy, EXP_ApprovedByName, EXP_ApprovedAt,
     EXP_SourceType, EXP_SourceId, EXP_CreatedBy)
VALUES
    (@Id, @T, @B, @Cat, @Ay, @Vend, @No, CAST(SYSUTCDATETIME() AS DATE), @Amt, @Tax, @Tot, @Desc,
     @Bill, N'Bank', N'Approved', @User, @UName, SYSUTCDATETIME(), N'GRN', @GrnId, @User);";
                        insExp.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = linkedExpId.Value;
                        insExp.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                        insExp.Parameters.Add("@B", SqlDbType.UniqueIdentifier).Value = branchId;
                        insExp.Parameters.Add("@Cat", SqlDbType.UniqueIdentifier).Value = catId;
                        insExp.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = ayId != Guid.Empty ? ayId : DBNull.Value;
                        insExp.Parameters.Add("@Vend", SqlDbType.UniqueIdentifier).Value = req.VendorId;
                        insExp.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = expNo;
                        insExp.Parameters.Add("@Amt", SqlDbType.Decimal).Value = sub;
                        insExp.Parameters.Add("@Tax", SqlDbType.Decimal).Value = tax;
                        insExp.Parameters.Add("@Tot", SqlDbType.Decimal).Value = total;
                        insExp.Parameters.Add("@Desc", SqlDbType.NVarChar, -1).Value = $"Auto-posted Purchase Expense for {grnNo} (Bill: {req.BillNumber ?? "-"})";
                        insExp.Parameters.Add("@Bill", SqlDbType.NVarChar, 80).Value = (object?)req.BillNumber ?? DBNull.Value;
                        insExp.Parameters.Add("@User", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? Guid.Empty : userId;
                        insExp.Parameters.Add("@UName", SqlDbType.NVarChar, 150).Value = (object?)userName ?? DBNull.Value;
                        insExp.Parameters.Add("@GrnId", SqlDbType.UniqueIdentifier).Value = grnId;
                        await insExp.ExecuteNonQueryAsync();
                    }
                }

                using (var insG = conn.CreateCommand())
                {
                    insG.Transaction = tran;
                    insG.CommandText = @"
INSERT INTO dbo.GoodsReceipts_GRN
    (GRN_Id, GRN_TenantId, GRN_GrnNumber, GRN_PurchaseOrderId, GRN_VendorId, GRN_StoreId, GRN_AcademicYearId,
     GRN_ReceivedDate, GRN_BillNumber, GRN_BillAttachment, GRN_Subtotal, GRN_TaxAmount, GRN_TotalAmount, GRN_LinkedExpenseId, GRN_Notes, GRN_ReceivedBy)
VALUES
    (@Id, @T, @No, @Po, @V, @S, @Ay, CAST(SYSUTCDATETIME() AS DATE), @Bill, @Att, @Sub, @Tax, @Tot, @ExpId, @Notes, @By);";
                    insG.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = grnId;
                    insG.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    insG.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = grnNo;
                    insG.Parameters.Add("@Po", SqlDbType.UniqueIdentifier).Value = (object?)req.PurchaseOrderId ?? DBNull.Value;
                    insG.Parameters.Add("@V", SqlDbType.UniqueIdentifier).Value = req.VendorId;
                    insG.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = req.StoreId;
                    insG.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = ayId != Guid.Empty ? ayId : DBNull.Value;
                    insG.Parameters.Add("@Bill", SqlDbType.NVarChar, 80).Value = (object?)req.BillNumber ?? DBNull.Value;
                    insG.Parameters.Add("@Att", SqlDbType.NVarChar, 500).Value = (object?)req.BillAttachmentUrl ?? DBNull.Value;
                    insG.Parameters.Add("@Sub", SqlDbType.Decimal).Value = sub;
                    insG.Parameters.Add("@Tax", SqlDbType.Decimal).Value = tax;
                    insG.Parameters.Add("@Tot", SqlDbType.Decimal).Value = total;
                    insG.Parameters.Add("@ExpId", SqlDbType.UniqueIdentifier).Value = (object?)linkedExpId ?? DBNull.Value;
                    insG.Parameters.Add("@Notes", SqlDbType.NVarChar, 500).Value = (object?)req.Notes ?? DBNull.Value;
                    insG.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    await insG.ExecuteNonQueryAsync();
                }

                foreach (var l in req.Lines.Where(x => x.ReceivedQty > 0))
                {
                    var batchNo = string.IsNullOrWhiteSpace(l.BatchNo) ? $"B-{grnNo}" : l.BatchNo.Trim();
                    var lineTot = Math.Round(l.ReceivedQty * l.UnitRate * (1m + l.TaxRate / 100m), 2);
                    var effectiveCost = l.UnitRate;

                    using (var gi = conn.CreateCommand())
                    {
                        gi.Transaction = tran;
                        gi.CommandText = @"
INSERT INTO dbo.GoodsReceiptItems_GRI (GRI_Id, GRI_GrnId, GRI_PoItemId, GRI_ItemId, GRI_OrderedQty, GRI_ReceivedQty, GRI_BatchNo, GRI_ExpiryDate, GRI_UnitRate, GRI_TaxRate, GRI_LineTotal)
VALUES (NEWID(), @Grn, @Poi, @Item, @Ord, @Rec, @Batch, @Exp, @Rate, @Tax, @Tot);";
                        gi.Parameters.Add("@Grn", SqlDbType.UniqueIdentifier).Value = grnId;
                        gi.Parameters.Add("@Poi", SqlDbType.UniqueIdentifier).Value = (object?)l.PoItemId ?? DBNull.Value;
                        gi.Parameters.Add("@Item", SqlDbType.UniqueIdentifier).Value = l.ItemId;
                        gi.Parameters.Add("@Ord", SqlDbType.Decimal).Value = l.OrderedQty;
                        gi.Parameters.Add("@Rec", SqlDbType.Decimal).Value = l.ReceivedQty;
                        gi.Parameters.Add("@Batch", SqlDbType.NVarChar, 80).Value = batchNo;
                        gi.Parameters.Add("@Exp", SqlDbType.Date).Value = (object?)l.ExpiryDate ?? DBNull.Value;
                        gi.Parameters.Add("@Rate", SqlDbType.Decimal).Value = effectiveCost;
                        gi.Parameters.Add("@Tax", SqlDbType.Decimal).Value = l.TaxRate;
                        gi.Parameters.Add("@Tot", SqlDbType.Decimal).Value = lineTot;
                        await gi.ExecuteNonQueryAsync();
                    }

                    // Update PO Line Received Qty if linked
                    if (req.PurchaseOrderId.HasValue)
                    {
                        using var upPoi = conn.CreateCommand();
                        upPoi.Transaction = tran;
                        upPoi.CommandText = l.PoItemId.HasValue
                            ? "UPDATE dbo.PurchaseOrderItems_POI SET POI_ReceivedQty = POI_ReceivedQty + @Rec WHERE POI_Id = @PoiId;"
                            : "UPDATE dbo.PurchaseOrderItems_POI SET POI_ReceivedQty = POI_ReceivedQty + @Rec WHERE POI_PurchaseOrderId = @PoId AND POI_ItemId = @ItemId;";
                        upPoi.Parameters.Add("@Rec", SqlDbType.Decimal).Value = l.ReceivedQty;
                        upPoi.Parameters.Add("@PoiId", SqlDbType.UniqueIdentifier).Value = l.PoItemId ?? Guid.Empty;
                        upPoi.Parameters.Add("@PoId", SqlDbType.UniqueIdentifier).Value = req.PurchaseOrderId.Value;
                        upPoi.Parameters.Add("@ItemId", SqlDbType.UniqueIdentifier).Value = l.ItemId;
                        await upPoi.ExecuteNonQueryAsync();
                    }

                    // Increase stock batch & immutable ledger
                    await AddBatchAndLedgerInTranAsync(conn, tran, tenantId, req.StoreId, l.ItemId,
                        batchNo, l.ExpiryDate, effectiveCost, l.ReceivedQty, "GRN_IN", "GRN", grnId, grnNo,
                        $"Received via {grnNo}", userId);
                }

                // Update PO Overall Status (PartialReceived vs Received)
                if (req.PurchaseOrderId.HasValue)
                {
                    using var uPo = conn.CreateCommand();
                    uPo.Transaction = tran;
                    uPo.CommandText = @"
DECLARE @AllRec BIT = CASE WHEN NOT EXISTS (SELECT 1 FROM dbo.PurchaseOrderItems_POI WHERE POI_PurchaseOrderId = @Po AND POI_ReceivedQty < POI_OrderedQty) THEN 1 ELSE 0 END;
UPDATE dbo.PurchaseOrders_PO SET PO_Status = CASE WHEN @AllRec = 1 THEN N'Received' ELSE N'PartialReceived' END WHERE PO_Id = @Po AND PO_TenantId = @T;";
                    uPo.Parameters.Add("@Po", SqlDbType.UniqueIdentifier).Value = req.PurchaseOrderId.Value;
                    uPo.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    await uPo.ExecuteNonQueryAsync();
                }

                await ExpenseOpsDAL.InsertAuditAsync(conn, tran, tenantId, userId, "GrnReceived", "GRN", grnId, null, JsonSerializer.Serialize(new { grnNo, total, linkedExpId }));
                tran.Commit();
                return (grnId, grnNo, linkedExpId);
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<(Guid PaymentId, string PaymentNo)> RecordVendorPaymentAsync(
            Guid tenantId, Guid vendorId, Guid? grnId, decimal amount, string mode, string? reference, string? notes, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var payId = Guid.NewGuid();
                var payNo = await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "VP");
                Guid? linkedExpId = null;

                using (var ins = conn.CreateCommand())
                {
                    ins.Transaction = tran;
                    ins.CommandText = @"
INSERT INTO dbo.VendorPayments_VP (VP_Id, VP_TenantId, VP_PaymentNumber, VP_VendorId, VP_GrnId, VP_PaymentDate, VP_Amount, VP_PaymentMode, VP_ReferenceNo, VP_Notes, VP_CreatedBy)
VALUES (@Id, @T, @No, @V, @Grn, CAST(SYSUTCDATETIME() AS DATE), @Amt, @Mode, @Ref, @Notes, @By);";
                    ins.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = payId;
                    ins.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    ins.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = payNo;
                    ins.Parameters.Add("@V", SqlDbType.UniqueIdentifier).Value = vendorId;
                    ins.Parameters.Add("@Grn", SqlDbType.UniqueIdentifier).Value = (object?)grnId ?? DBNull.Value;
                    ins.Parameters.Add("@Amt", SqlDbType.Decimal).Value = amount;
                    ins.Parameters.Add("@Mode", SqlDbType.NVarChar, 30).Value = mode;
                    ins.Parameters.Add("@Ref", SqlDbType.NVarChar, 120).Value = (object?)reference ?? DBNull.Value;
                    ins.Parameters.Add("@Notes", SqlDbType.NVarChar, 400).Value = (object?)notes ?? DBNull.Value;
                    ins.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    await ins.ExecuteNonQueryAsync();
                }

                if (grnId.HasValue)
                {
                    using (var updGrn = conn.CreateCommand())
                    {
                        updGrn.Transaction = tran;
                        updGrn.CommandText = @"
UPDATE dbo.GoodsReceipts_GRN SET GRN_PaidAmount = GRN_PaidAmount + @Amt WHERE GRN_Id = @Grn AND GRN_TenantId = @T;
SELECT GRN_LinkedExpenseId FROM dbo.GoodsReceipts_GRN WHERE GRN_Id = @Grn;";
                        updGrn.Parameters.Add("@Amt", SqlDbType.Decimal).Value = amount;
                        updGrn.Parameters.Add("@Grn", SqlDbType.UniqueIdentifier).Value = grnId.Value;
                        updGrn.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                        var res = await updGrn.ExecuteScalarAsync();
                        if (res != null && res != DBNull.Value) linkedExpId = (Guid)res;
                    }

                    if (linkedExpId.HasValue)
                    {
                        using var uExp = conn.CreateCommand();
                        uExp.Transaction = tran;
                        uExp.CommandText = "UPDATE dbo.Expenses_EXP SET EXP_Status = N'Paid', EXP_PaymentModeCode = @Mode, EXP_PaymentReference = @Ref, EXP_UpdatedAt = SYSUTCDATETIME() WHERE EXP_Id = @ExpId AND EXP_TenantId = @T;";
                        uExp.Parameters.Add("@Mode", SqlDbType.NVarChar, 30).Value = mode;
                        uExp.Parameters.Add("@Ref", SqlDbType.NVarChar, 150).Value = (object?)reference ?? payNo;
                        uExp.Parameters.Add("@ExpId", SqlDbType.UniqueIdentifier).Value = linkedExpId.Value;
                        uExp.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                        await uExp.ExecuteNonQueryAsync();
                    }
                }

                await ExpenseOpsDAL.InsertFinanceLedgerPairInTranAsync(conn, tran, tenantId, null, DateTime.UtcNow.Date,
                    "PAYABLE", "Vendor Payable / Stock Settlement",
                    string.Equals(mode, "Cash", StringComparison.OrdinalIgnoreCase) ? "CASH" : "BANK",
                    string.Equals(mode, "Cash", StringComparison.OrdinalIgnoreCase) ? "Cash Counter" : "School Bank Account",
                    amount, mode, reference ?? payNo, "VENDOR_PAYMENT", payId, $"Vendor payment {payNo}", userId);

                await ExpenseOpsDAL.InsertAuditAsync(conn, tran, tenantId, userId, "VendorPaymentRecorded", "VendorPayment", payId, null, JsonSerializer.Serialize(new { payNo, amount, grnId }));
                tran.Commit();
                return (payId, payNo);
            }
            catch { tran.Rollback(); throw; }
        }

        // ─── Issues, Transfers, Returns, Audits, Write-Offs ─────────────────
        public async Task<(bool Ok, string Message, Guid? IssueId, string? IssueNo)> IssueStockAsync(Guid tenantId, StockIssueRequest req, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var issueId = Guid.NewGuid();
                var issueNo = await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "ISS");

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = @"
INSERT INTO dbo.StockIssues_SI (SI_Id, SI_TenantId, SI_IssueNumber, SI_StoreId, SI_RequisitionId, SI_DepartmentId, SI_IssuedToType, SI_IssuedToName, SI_IssueDate, SI_Remarks, SI_IssuedBy)
VALUES (@Id, @T, @No, @Store, @Req, @Dept, @Typ, @ToName, @Dt, @Rem, @By);";
                    cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = issueId;
                    cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    cmd.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = issueNo;
                    cmd.Parameters.Add("@Store", SqlDbType.UniqueIdentifier).Value = req.StoreId;
                    cmd.Parameters.Add("@Req", SqlDbType.UniqueIdentifier).Value = (object?)req.RequisitionId ?? DBNull.Value;
                    cmd.Parameters.Add("@Dept", SqlDbType.UniqueIdentifier).Value = (object?)req.DepartmentId ?? DBNull.Value;
                    cmd.Parameters.Add("@Typ", SqlDbType.NVarChar, 30).Value = req.IssuedToType;
                    cmd.Parameters.Add("@ToName", SqlDbType.NVarChar, 150).Value = req.IssuedToName;
                    cmd.Parameters.Add("@Dt", SqlDbType.Date).Value = req.IssueDate.Date;
                    cmd.Parameters.Add("@Rem", SqlDbType.NVarChar, 400).Value = (object?)req.Remarks ?? DBNull.Value;
                    cmd.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    await cmd.ExecuteNonQueryAsync();
                }

                foreach (var l in req.Lines.Where(x => x.Quantity > 0))
                {
                    var (ok, err, consumed) = await DeductStockWithLockInTranAsync(
                        conn, tran, tenantId, req.StoreId, l.ItemId, l.Quantity,
                        "ISSUE_OUT", "ISSUE", issueId, issueNo, $"Issued to {req.IssuedToName}", userId);
                    if (!ok)
                    {
                        tran.Rollback();
                        return (false, err, null, null);
                    }

                    foreach (var c in consumed)
                    {
                        using var icmd = conn.CreateCommand();
                        icmd.Transaction = tran;
                        icmd.CommandText = "INSERT INTO dbo.StockIssueItems_SII (SII_Id, SII_IssueId, SII_ItemId, SII_BatchId, SII_IssuedQty, SII_UnitCost) VALUES (NEWID(), @Iss, @Item, @Batch, @Qty, @Cost);";
                        icmd.Parameters.Add("@Iss", SqlDbType.UniqueIdentifier).Value = issueId;
                        icmd.Parameters.Add("@Item", SqlDbType.UniqueIdentifier).Value = l.ItemId;
                        icmd.Parameters.Add("@Batch", SqlDbType.UniqueIdentifier).Value = c.BatchId;
                        icmd.Parameters.Add("@Qty", SqlDbType.Decimal).Value = c.Qty;
                        icmd.Parameters.Add("@Cost", SqlDbType.Decimal).Value = c.UnitCost;
                        await icmd.ExecuteNonQueryAsync();
                    }

                    if (req.RequisitionId.HasValue)
                    {
                        using var ur = conn.CreateCommand();
                        ur.Transaction = tran;
                        ur.CommandText = "UPDATE dbo.InventoryRequisitionItems_IRI SET IRI_IssuedQty = IRI_IssuedQty + @Qty WHERE IRI_RequisitionId = @Req AND IRI_ItemId = @Item;";
                        ur.Parameters.Add("@Qty", SqlDbType.Decimal).Value = l.Quantity;
                        ur.Parameters.Add("@Req", SqlDbType.UniqueIdentifier).Value = req.RequisitionId.Value;
                        ur.Parameters.Add("@Item", SqlDbType.UniqueIdentifier).Value = l.ItemId;
                        await ur.ExecuteNonQueryAsync();
                    }
                }

                if (req.RequisitionId.HasValue)
                {
                    using var mr = conn.CreateCommand();
                    mr.Transaction = tran;
                    mr.CommandText = "UPDATE dbo.InventoryRequisitions_IR SET IR_Status = N'Issued' WHERE IR_Id = @Req AND IR_TenantId = @T;";
                    mr.Parameters.Add("@Req", SqlDbType.UniqueIdentifier).Value = req.RequisitionId.Value;
                    mr.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    await mr.ExecuteNonQueryAsync();
                }

                await ExpenseOpsDAL.InsertAuditAsync(conn, tran, tenantId, userId, "StockIssued", "StockIssue", issueId, null, JsonSerializer.Serialize(new { issueNo, req.IssuedToName }));
                tran.Commit();
                return (true, $"Stock issued successfully ({issueNo}).", issueId, issueNo);
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<(bool Ok, string Message, Guid? TransferId, string? TransferNo)> InitiateTransferAsync(Guid tenantId, StockTransferRequest req, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var trfId = Guid.NewGuid();
                var trfNo = await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "TRF");

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = @"
INSERT INTO dbo.StockTransfers_STF (STF_Id, STF_TenantId, STF_TransferNumber, STF_FromStoreId, STF_ToStoreId, STF_TransferDate, STF_Status, STF_Remarks, STF_CreatedBy)
VALUES (@Id, @T, @No, @From, @To, CAST(SYSUTCDATETIME() AS DATE), N'InTransit', @Rem, @By);";
                    cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = trfId;
                    cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    cmd.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = trfNo;
                    cmd.Parameters.Add("@From", SqlDbType.UniqueIdentifier).Value = req.FromStoreId;
                    cmd.Parameters.Add("@To", SqlDbType.UniqueIdentifier).Value = req.ToStoreId;
                    cmd.Parameters.Add("@Rem", SqlDbType.NVarChar, 400).Value = (object?)req.Remarks ?? DBNull.Value;
                    cmd.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    await cmd.ExecuteNonQueryAsync();
                }

                foreach (var l in req.Lines.Where(x => x.Quantity > 0))
                {
                    var (ok, err, consumed) = await DeductStockWithLockInTranAsync(
                        conn, tran, tenantId, req.FromStoreId, l.ItemId, l.Quantity,
                        "TRANSFER_OUT", "TRANSFER", trfId, trfNo, "Transfer Out (In-Transit)", userId);
                    if (!ok) { tran.Rollback(); return (false, err, null, null); }

                    decimal avgCost = consumed.Sum(c => c.Qty * c.UnitCost) / l.Quantity;
                    using var li = conn.CreateCommand();
                    li.Transaction = tran;
                    li.CommandText = "INSERT INTO dbo.StockTransferItems_STI (STI_Id, STI_TransferId, STI_ItemId, STI_Quantity, STI_UnitCost) VALUES (NEWID(), @Trf, @Item, @Qty, @Cost);";
                    li.Parameters.Add("@Trf", SqlDbType.UniqueIdentifier).Value = trfId;
                    li.Parameters.Add("@Item", SqlDbType.UniqueIdentifier).Value = l.ItemId;
                    li.Parameters.Add("@Qty", SqlDbType.Decimal).Value = l.Quantity;
                    li.Parameters.Add("@Cost", SqlDbType.Decimal).Value = avgCost;
                    await li.ExecuteNonQueryAsync();
                }

                tran.Commit();
                return (true, $"Transfer {trfNo} initiated (In-Transit).", trfId, trfNo);
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<(bool Ok, string Message)> ReceiveTransferAsync(Guid tenantId, Guid transferId, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                Guid toStoreId;
                string trfNo;
                using (var sel = conn.CreateCommand())
                {
                    sel.Transaction = tran;
                    sel.CommandText = "SELECT STF_ToStoreId, STF_TransferNumber, STF_Status FROM dbo.StockTransfers_STF WITH (UPDLOCK, ROWLOCK) WHERE STF_Id = @Id AND STF_TenantId = @T;";
                    sel.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = transferId;
                    sel.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await sel.ExecuteReaderAsync();
                    if (!await r.ReadAsync()) { tran.Rollback(); return (false, "Transfer not found."); }
                    if (!string.Equals(r["STF_Status"].ToString(), "InTransit", StringComparison.OrdinalIgnoreCase))
                    { tran.Rollback(); return (false, "Transfer is already received or cancelled."); }
                    toStoreId = (Guid)r["STF_ToStoreId"];
                    trfNo = r["STF_TransferNumber"].ToString() ?? "TRF";
                }

                var items = new List<(Guid ItemId, decimal Qty, decimal Cost)>();
                using (var ls = conn.CreateCommand())
                {
                    ls.Transaction = tran;
                    ls.CommandText = "SELECT STI_ItemId, STI_Quantity, STI_UnitCost FROM dbo.StockTransferItems_STI WHERE STI_TransferId = @Id;";
                    ls.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = transferId;
                    using var r = await ls.ExecuteReaderAsync();
                    while (await r.ReadAsync()) items.Add(((Guid)r["STI_ItemId"], Convert.ToDecimal(r["STI_Quantity"]), Convert.ToDecimal(r["STI_UnitCost"])));
                }

                foreach (var it in items)
                {
                    await AddBatchAndLedgerInTranAsync(conn, tran, tenantId, toStoreId, it.ItemId,
                        $"TRF-{trfNo}", null, it.Cost, it.Qty, "TRANSFER_IN", "TRANSFER", transferId, trfNo, "Transfer Received", userId);
                }

                using (var upd = conn.CreateCommand())
                {
                    upd.Transaction = tran;
                    upd.CommandText = "UPDATE dbo.StockTransfers_STF SET STF_Status = N'Received', STF_ReceivedBy = @By, STF_ReceivedAt = SYSUTCDATETIME() WHERE STF_Id = @Id;";
                    upd.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    upd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = transferId;
                    await upd.ExecuteNonQueryAsync();
                }

                tran.Commit();
                return (true, $"Transfer {trfNo} received into destination store.");
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<(bool Ok, string Message, Guid? ReturnId, string? ReturnNo, string? DebitNoteNo)> ProcessReturnAsync(Guid tenantId, StockReturnRequest req, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var rtnId = Guid.NewGuid();
                var rtnNo = await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "RTN");
                bool toVendor = string.Equals(req.ReturnType, "TO_VENDOR", StringComparison.OrdinalIgnoreCase);
                string? debitNoteNo = toVendor ? await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "DN") : null;
                decimal total = Math.Round(req.Quantity * req.UnitCost, 2);

                if (toVendor)
                {
                    var (ok, err, _) = await DeductStockWithLockInTranAsync(conn, tran, tenantId, req.StoreId, req.ItemId, req.Quantity,
                        "RETURN_TO_VENDOR", "STOCK_RETURN", rtnId, rtnNo, $"Returned to vendor ({debitNoteNo}): {req.Reason}", userId);
                    if (!ok) { tran.Rollback(); return (false, err, null, null, null); }
                }
                else
                {
                    await AddBatchAndLedgerInTranAsync(conn, tran, tenantId, req.StoreId, req.ItemId,
                        $"RET-{rtnNo}", null, req.UnitCost, req.Quantity, "RETURN_FROM_USER", "STOCK_RETURN", rtnId, rtnNo, $"Returned by {req.PartyName}: {req.Reason}", userId);
                }

                using (var ins = conn.CreateCommand())
                {
                    ins.Transaction = tran;
                    ins.CommandText = @"
INSERT INTO dbo.StockReturns_SRN (SRN_Id, SRN_TenantId, SRN_ReturnNumber, SRN_ReturnType, SRN_StoreId, SRN_VendorId, SRN_ItemId, SRN_Quantity, SRN_UnitCost, SRN_TotalAmount, SRN_DebitNoteNo, SRN_PartyName, SRN_Reason, SRN_ReturnDate, SRN_CreatedBy)
VALUES (@Id, @T, @No, @Typ, @S, @V, @I, @Qty, @Cost, @Tot, @Dn, @Party, @Reason, CAST(SYSUTCDATETIME() AS DATE), @By);";
                    ins.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = rtnId;
                    ins.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    ins.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = rtnNo;
                    ins.Parameters.Add("@Typ", SqlDbType.NVarChar, 20).Value = toVendor ? "TO_VENDOR" : "FROM_USER";
                    ins.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = req.StoreId;
                    ins.Parameters.Add("@V", SqlDbType.UniqueIdentifier).Value = (object?)req.VendorId ?? DBNull.Value;
                    ins.Parameters.Add("@I", SqlDbType.UniqueIdentifier).Value = req.ItemId;
                    ins.Parameters.Add("@Qty", SqlDbType.Decimal).Value = req.Quantity;
                    ins.Parameters.Add("@Cost", SqlDbType.Decimal).Value = req.UnitCost;
                    ins.Parameters.Add("@Tot", SqlDbType.Decimal).Value = total;
                    ins.Parameters.Add("@Dn", SqlDbType.NVarChar, 60).Value = (object?)debitNoteNo ?? DBNull.Value;
                    ins.Parameters.Add("@Party", SqlDbType.NVarChar, 150).Value = (object?)req.PartyName ?? DBNull.Value;
                    ins.Parameters.Add("@Reason", SqlDbType.NVarChar, 400).Value = req.Reason;
                    ins.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    await ins.ExecuteNonQueryAsync();
                }

                tran.Commit();
                return (true, toVendor ? $"Return to vendor processed. Debit Note: {debitNoteNo}" : $"User return {rtnNo} added back to stock.", rtnId, rtnNo, debitNoteNo);
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<List<StockAuditDto>> GetAuditsAsync(Guid tenantId)
        {
            var list = new List<StockAuditDto>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT sa.*, s.IS_Name AS StoreName,
       (SELECT COUNT(1) FROM dbo.StockAuditItems_SAI sai WHERE sai.SAI_AuditId = sa.SA_Id) AS LineCount,
       ISNULL((SELECT SUM(sai.SAI_PhysicalQty - sai.SAI_SystemQty) FROM dbo.StockAuditItems_SAI sai WHERE sai.SAI_AuditId = sa.SA_Id), 0) AS NetVar
FROM dbo.StockAudits_SA sa
INNER JOIN dbo.InventoryStores_IS s ON s.IS_Id = sa.SA_StoreId
WHERE sa.SA_TenantId = @T ORDER BY sa.SA_CreatedAt DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new StockAuditDto
                {
                    SA_Id = (Guid)r["SA_Id"],
                    SA_AuditNumber = r["SA_AuditNumber"].ToString() ?? string.Empty,
                    StoreName = r["StoreName"].ToString() ?? string.Empty,
                    SA_AuditDate = Convert.ToDateTime(r["SA_AuditDate"]),
                    SA_Status = r["SA_Status"].ToString() ?? "Submitted",
                    SA_Reason = r["SA_Reason"] as string,
                    SA_CreatedBy = r["SA_CreatedBy"] as Guid?,
                    LineCount = Convert.ToInt32(r["LineCount"]),
                    NetVariance = Convert.ToDecimal(r["NetVar"])
                });
            }
            return list;
        }

        public async Task<(Guid AuditId, string AuditNo)> SubmitStockAuditAsync(Guid tenantId, StockAuditRequest req, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var saId = Guid.NewGuid();
                var saNo = await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "AUD");
                using (var ins = conn.CreateCommand())
                {
                    ins.Transaction = tran;
                    ins.CommandText = "INSERT INTO dbo.StockAudits_SA (SA_Id, SA_TenantId, SA_AuditNumber, SA_StoreId, SA_AuditDate, SA_Status, SA_Reason, SA_CreatedBy) VALUES (@Id, @T, @No, @S, CAST(SYSUTCDATETIME() AS DATE), N'Submitted', @Rem, @By);";
                    ins.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = saId;
                    ins.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    ins.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = saNo;
                    ins.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = req.StoreId;
                    ins.Parameters.Add("@Rem", SqlDbType.NVarChar, 400).Value = req.Reason;
                    ins.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    await ins.ExecuteNonQueryAsync();
                }

                foreach (var l in req.Lines)
                {
                    decimal sysQty;
                    using (var qc = conn.CreateCommand())
                    {
                        qc.Transaction = tran;
                        qc.CommandText = "SELECT ISNULL(SUM(ISB_RemainingQty), 0) FROM dbo.InventoryStockBatches_ISB WHERE ISB_TenantId = @T AND ISB_StoreId = @S AND ISB_ItemId = @I;";
                        qc.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                        qc.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = req.StoreId;
                        qc.Parameters.Add("@I", SqlDbType.UniqueIdentifier).Value = l.ItemId;
                        sysQty = Convert.ToDecimal(await qc.ExecuteScalarAsync());
                    }

                    using var li = conn.CreateCommand();
                    li.Transaction = tran;
                    li.CommandText = "INSERT INTO dbo.StockAuditItems_SAI (SAI_Id, SAI_AuditId, SAI_ItemId, SAI_SystemQty, SAI_PhysicalQty, SAI_Remarks) VALUES (NEWID(), @Aud, @Item, @Sys, @Phy, @Rem);";
                    li.Parameters.Add("@Aud", SqlDbType.UniqueIdentifier).Value = saId;
                    li.Parameters.Add("@Item", SqlDbType.UniqueIdentifier).Value = l.ItemId;
                    li.Parameters.Add("@Sys", SqlDbType.Decimal).Value = sysQty;
                    li.Parameters.Add("@Phy", SqlDbType.Decimal).Value = l.PhysicalQty;
                    li.Parameters.Add("@Rem", SqlDbType.NVarChar, 300).Value = (object?)l.Remarks ?? DBNull.Value;
                    await li.ExecuteNonQueryAsync();
                }

                tran.Commit();
                return (saId, saNo);
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<(bool Ok, string Message)> ApproveRejectAuditAsync(Guid tenantId, Guid auditId, bool approve, string? reason, Guid actorId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                Guid storeId;
                Guid? createdBy;
                string saNo;
                using (var sel = conn.CreateCommand())
                {
                    sel.Transaction = tran;
                    sel.CommandText = "SELECT SA_StoreId, SA_CreatedBy, SA_AuditNumber, SA_Status FROM dbo.StockAudits_SA WITH (UPDLOCK, ROWLOCK) WHERE SA_Id = @Id AND SA_TenantId = @T;";
                    sel.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = auditId;
                    sel.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await sel.ExecuteReaderAsync();
                    if (!await r.ReadAsync()) { tran.Rollback(); return (false, "Stock audit not found."); }
                    if (r["SA_Status"].ToString() != "Submitted") { tran.Rollback(); return (false, "Audit already finalized."); }
                    storeId = (Guid)r["SA_StoreId"];
                    createdBy = r["SA_CreatedBy"] as Guid?;
                    saNo = r["SA_AuditNumber"].ToString() ?? "AUD";
                }

                if (approve && createdBy.HasValue && createdBy.Value != Guid.Empty && createdBy.Value == actorId)
                {
                    tran.Rollback();
                    return (false, "Maker-checker violation: the creator of an adjustment cannot approve their own entry.");
                }

                if (approve)
                {
                    var lines = new List<(Guid ItemId, decimal Variance, decimal PurPrice)>();
                    using (var lc = conn.CreateCommand())
                    {
                        lc.Transaction = tran;
                        lc.CommandText = @"
SELECT sai.SAI_ItemId, (sai.SAI_PhysicalQty - sai.SAI_SystemQty) AS VarQty, ii.II_PurchasePrice
FROM dbo.StockAuditItems_SAI sai INNER JOIN dbo.InventoryItems_II ii ON ii.II_Id = sai.SAI_ItemId
WHERE sai.SAI_AuditId = @Id;";
                        lc.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = auditId;
                        using var r = await lc.ExecuteReaderAsync();
                        while (await r.ReadAsync()) lines.Add(((Guid)r["SAI_ItemId"], Convert.ToDecimal(r["VarQty"]), Convert.ToDecimal(r["II_PurchasePrice"])));
                    }

                    foreach (var l in lines.Where(x => x.Variance != 0))
                    {
                        if (l.Variance > 0)
                        {
                            await AddBatchAndLedgerInTranAsync(conn, tran, tenantId, storeId, l.ItemId,
                                $"ADJ-{saNo}", null, l.PurPrice, l.Variance, "ADJUSTMENT", "STOCK_AUDIT", auditId, saNo, $"Audit positive variance: {reason}", actorId);
                        }
                        else
                        {
                            var (ok, err, _) = await DeductStockWithLockInTranAsync(conn, tran, tenantId, storeId, l.ItemId, Math.Abs(l.Variance),
                                "ADJUSTMENT", "STOCK_AUDIT", auditId, saNo, $"Audit shrinkage variance: {reason}", actorId);
                            if (!ok) { tran.Rollback(); return (false, err); }
                        }
                    }
                }

                using (var upd = conn.CreateCommand())
                {
                    upd.Transaction = tran;
                    upd.CommandText = "UPDATE dbo.StockAudits_SA SET SA_Status = @St, SA_ApprovedBy = @By, SA_ApprovedAt = SYSUTCDATETIME(), SA_Reason = COALESCE(@Reason, SA_Reason) WHERE SA_Id = @Id;";
                    upd.Parameters.Add("@St", SqlDbType.NVarChar, 20).Value = approve ? "Approved" : "Rejected";
                    upd.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = actorId == Guid.Empty ? DBNull.Value : actorId;
                    upd.Parameters.Add("@Reason", SqlDbType.NVarChar, 400).Value = (object?)reason ?? DBNull.Value;
                    upd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = auditId;
                    await upd.ExecuteNonQueryAsync();
                }

                await ExpenseOpsDAL.InsertAuditAsync(conn, tran, tenantId, actorId, approve ? "StockAuditApproved" : "StockAuditRejected", "StockAudit", auditId, null, JsonSerializer.Serialize(new { approve, reason }));
                tran.Commit();
                return (true, approve ? $"Stock audit {saNo} approved and ledger adjusted." : $"Stock audit {saNo} rejected.");
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<(bool Ok, string Message, Guid? WriteOffId)> SubmitAndApproveWriteOffAsync(Guid tenantId, DamageWriteOffRequest req, bool autoApprove, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var dwoId = Guid.NewGuid();
                var dwoNo = await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "DWO");
                decimal unitCost = 0m;
                if (autoApprove)
                {
                    var (ok, err, consumed) = await DeductStockWithLockInTranAsync(conn, tran, tenantId, req.StoreId, req.ItemId, req.Quantity,
                        "DAMAGE_WRITEOFF", "WRITE_OFF", dwoId, dwoNo, $"{req.WriteOffType}: {req.Reason}", userId);
                    if (!ok) { tran.Rollback(); return (false, err, null); }
                    unitCost = consumed.Sum(c => c.Qty * c.UnitCost) / req.Quantity;
                }

                using (var ins = conn.CreateCommand())
                {
                    ins.Transaction = tran;
                    ins.CommandText = @"
INSERT INTO dbo.DamageWriteOffs_DWO (DWO_Id, DWO_TenantId, DWO_WriteOffNo, DWO_StoreId, DWO_ItemId, DWO_WriteOffType, DWO_Quantity, DWO_UnitCost, DWO_Reason, DWO_Status, DWO_CreatedBy, DWO_ApprovedBy, DWO_ApprovedAt)
VALUES (@Id, @T, @No, @S, @I, @Typ, @Qty, @Cost, @Reason, @St, @By, CASE WHEN @St=N'Approved' THEN @By ELSE NULL END, CASE WHEN @St=N'Approved' THEN SYSUTCDATETIME() ELSE NULL END);";
                    ins.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = dwoId;
                    ins.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    ins.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = dwoNo;
                    ins.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = req.StoreId;
                    ins.Parameters.Add("@I", SqlDbType.UniqueIdentifier).Value = req.ItemId;
                    ins.Parameters.Add("@Typ", SqlDbType.NVarChar, 20).Value = req.WriteOffType;
                    ins.Parameters.Add("@Qty", SqlDbType.Decimal).Value = req.Quantity;
                    ins.Parameters.Add("@Cost", SqlDbType.Decimal).Value = unitCost;
                    ins.Parameters.Add("@Reason", SqlDbType.NVarChar, 400).Value = req.Reason;
                    ins.Parameters.Add("@St", SqlDbType.NVarChar, 20).Value = autoApprove ? "Approved" : "Pending";
                    ins.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    await ins.ExecuteNonQueryAsync();
                }

                tran.Commit();
                return (true, $"Write-off {dwoNo} recorded ({(autoApprove ? "Approved & Deducted" : "Pending")}).", dwoId);
            }
            catch { tran.Rollback(); throw; }
        }

        // ─── Fixed Assets ───────────────────────────────────────────────────
        public async Task<List<FixedAssetDto>> GetFixedAssetsAsync(Guid tenantId)
        {
            var list = new List<FixedAssetDto>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT fa.*, ii.II_Name, st.IS_Name
FROM dbo.FixedAssets_FA fa
INNER JOIN dbo.InventoryItems_II ii ON ii.II_Id = fa.FA_ItemId
INNER JOIN dbo.InventoryStores_IS st ON st.IS_Id = fa.FA_StoreId
WHERE fa.FA_TenantId = @T ORDER BY fa.FA_CreatedAt DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var pDate = Convert.ToDateTime(r["FA_PurchaseDate"]);
                var cost = Convert.ToDecimal(r["FA_PurchaseCost"]);
                var res = Convert.ToDecimal(r["FA_ResidualValue"]);
                var life = Math.Max(1, Convert.ToInt32(r["FA_UsefulLifeYears"]));
                decimal yearsUsed = (decimal)((DateTime.UtcNow.Date - pDate.Date).TotalDays / 365.25);
                decimal annualDep = (cost - res) / life;
                decimal bookVal = Math.Max(res, Math.Round(cost - annualDep * yearsUsed, 2));

                list.Add(new FixedAssetDto
                {
                    FA_Id = (Guid)r["FA_Id"],
                    FA_AssetTag = r["FA_AssetTag"].ToString() ?? string.Empty,
                    FA_ItemId = (Guid)r["FA_ItemId"],
                    ItemName = r["II_Name"].ToString() ?? string.Empty,
                    FA_StoreId = (Guid)r["FA_StoreId"],
                    StoreName = r["IS_Name"].ToString() ?? string.Empty,
                    FA_SerialNumber = r["FA_SerialNumber"] as string,
                    FA_PurchaseDate = pDate,
                    FA_PurchaseCost = cost,
                    FA_ResidualValue = res,
                    FA_UsefulLifeYears = life,
                    FA_DepreciationRatePct = Convert.ToDecimal(r["FA_DepreciationRatePct"]),
                    FA_CustodianName = r["FA_CustodianName"] as string,
                    FA_CustodianType = r["FA_CustodianType"] as string,
                    FA_Location = r["FA_Location"] as string,
                    FA_Condition = r["FA_Condition"].ToString() ?? "Good",
                    FA_WarrantyExpiry = r["FA_WarrantyExpiry"] as DateTime?,
                    FA_Status = r["FA_Status"].ToString() ?? "Active",
                    BookValue = r["FA_Status"].ToString() == "Disposed" ? 0m : bookVal
                });
            }
            return list;
        }

        public async Task<(Guid Id, string Tag)> RegisterAssetAsync(Guid tenantId, FixedAssetDto asset, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var id = Guid.NewGuid();
                var tag = string.IsNullOrWhiteSpace(asset.FA_AssetTag)
                    ? await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "AST")
                    : asset.FA_AssetTag.Trim();

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = @"
INSERT INTO dbo.FixedAssets_FA
    (FA_Id, FA_TenantId, FA_AssetTag, FA_ItemId, FA_StoreId, FA_SerialNumber, FA_PurchaseDate, FA_PurchaseCost,
     FA_ResidualValue, FA_UsefulLifeYears, FA_DepreciationRatePct, FA_CustodianName, FA_CustodianType, FA_Location, FA_Condition, FA_WarrantyExpiry, FA_Status)
VALUES
    (@Id, @T, @Tag, @Item, @Store, @Ser, @PDt, @Cost, @Res, @Life, @Rate, @Cust, @CTyp, @Loc, @Cond, @War, N'Active');";
                    cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                    cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    cmd.Parameters.Add("@Tag", SqlDbType.NVarChar, 60).Value = tag;
                    cmd.Parameters.Add("@Item", SqlDbType.UniqueIdentifier).Value = asset.FA_ItemId;
                    cmd.Parameters.Add("@Store", SqlDbType.UniqueIdentifier).Value = asset.FA_StoreId;
                    cmd.Parameters.Add("@Ser", SqlDbType.NVarChar, 100).Value = (object?)asset.FA_SerialNumber ?? DBNull.Value;
                    cmd.Parameters.Add("@PDt", SqlDbType.Date).Value = asset.FA_PurchaseDate.Date;
                    cmd.Parameters.Add("@Cost", SqlDbType.Decimal).Value = asset.FA_PurchaseCost;
                    cmd.Parameters.Add("@Res", SqlDbType.Decimal).Value = asset.FA_ResidualValue;
                    cmd.Parameters.Add("@Life", SqlDbType.Int).Value = asset.FA_UsefulLifeYears;
                    cmd.Parameters.Add("@Rate", SqlDbType.Decimal).Value = asset.FA_DepreciationRatePct;
                    cmd.Parameters.Add("@Cust", SqlDbType.NVarChar, 150).Value = (object?)asset.FA_CustodianName ?? DBNull.Value;
                    cmd.Parameters.Add("@CTyp", SqlDbType.NVarChar, 20).Value = (object?)asset.FA_CustodianType ?? DBNull.Value;
                    cmd.Parameters.Add("@Loc", SqlDbType.NVarChar, 200).Value = (object?)asset.FA_Location ?? DBNull.Value;
                    cmd.Parameters.Add("@Cond", SqlDbType.NVarChar, 30).Value = asset.FA_Condition;
                    cmd.Parameters.Add("@War", SqlDbType.Date).Value = (object?)asset.FA_WarrantyExpiry ?? DBNull.Value;
                    await cmd.ExecuteNonQueryAsync();
                }

                if (!string.IsNullOrWhiteSpace(asset.FA_CustodianName))
                {
                    using var hist = conn.CreateCommand();
                    hist.Transaction = tran;
                    hist.CommandText = "INSERT INTO dbo.AssetAssignments_AAH (AAH_Id, AAH_AssetId, AAH_ToCustodian, AAH_ToLocation, AAH_ActionType, AAH_ActionBy) VALUES (NEWID(), @A, @To, @Loc, N'ASSIGNED', @By);";
                    hist.Parameters.Add("@A", SqlDbType.UniqueIdentifier).Value = id;
                    hist.Parameters.Add("@To", SqlDbType.NVarChar, 150).Value = asset.FA_CustodianName;
                    hist.Parameters.Add("@Loc", SqlDbType.NVarChar, 200).Value = (object?)asset.FA_Location ?? DBNull.Value;
                    hist.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    await hist.ExecuteNonQueryAsync();
                }

                tran.Commit();
                return (id, tag);
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<bool> TransferOrMaintainAssetAsync(Guid tenantId, Guid assetId, string actionType, string toCustodian, string toLocation, string? condition, string? remarks, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                string? prevCust;
                using (var sel = conn.CreateCommand())
                {
                    sel.Transaction = tran;
                    sel.CommandText = "SELECT FA_CustodianName FROM dbo.FixedAssets_FA WHERE FA_Id = @Id AND FA_TenantId = @T AND FA_Status <> N'Disposed';";
                    sel.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = assetId;
                    sel.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    var res = await sel.ExecuteScalarAsync();
                    if (res == null) { tran.Rollback(); return false; }
                    prevCust = res == DBNull.Value ? null : res.ToString();
                }

                using (var upd = conn.CreateCommand())
                {
                    upd.Transaction = tran;
                    upd.CommandText = @"
UPDATE dbo.FixedAssets_FA
SET FA_CustodianName = @To, FA_Location = @Loc, FA_Condition = COALESCE(@Cond, FA_Condition),
    FA_Status = CASE WHEN @Act = N'MAINTENANCE' THEN N'UnderMaintenance' ELSE N'Active' END
WHERE FA_Id = @Id AND FA_TenantId = @T;";
                    upd.Parameters.Add("@To", SqlDbType.NVarChar, 150).Value = toCustodian;
                    upd.Parameters.Add("@Loc", SqlDbType.NVarChar, 200).Value = toLocation;
                    upd.Parameters.Add("@Cond", SqlDbType.NVarChar, 30).Value = (object?)condition ?? DBNull.Value;
                    upd.Parameters.Add("@Act", SqlDbType.NVarChar, 30).Value = actionType;
                    upd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = assetId;
                    upd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    await upd.ExecuteNonQueryAsync();
                }

                using (var hist = conn.CreateCommand())
                {
                    hist.Transaction = tran;
                    hist.CommandText = "INSERT INTO dbo.AssetAssignments_AAH (AAH_Id, AAH_AssetId, AAH_FromCustodian, AAH_ToCustodian, AAH_ToLocation, AAH_ActionType, AAH_Remarks, AAH_ActionBy) VALUES (NEWID(), @A, @From, @To, @Loc, @Act, @Rem, @By);";
                    hist.Parameters.Add("@A", SqlDbType.UniqueIdentifier).Value = assetId;
                    hist.Parameters.Add("@From", SqlDbType.NVarChar, 150).Value = (object?)prevCust ?? DBNull.Value;
                    hist.Parameters.Add("@To", SqlDbType.NVarChar, 150).Value = toCustodian;
                    hist.Parameters.Add("@Loc", SqlDbType.NVarChar, 200).Value = toLocation;
                    hist.Parameters.Add("@Act", SqlDbType.NVarChar, 30).Value = actionType;
                    hist.Parameters.Add("@Rem", SqlDbType.NVarChar, 400).Value = (object?)remarks ?? DBNull.Value;
                    hist.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    await hist.ExecuteNonQueryAsync();
                }

                tran.Commit();
                return true;
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<bool> DisposeAssetAsync(Guid tenantId, Guid assetId, decimal disposalAmount, string remarks, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                using (var upd = conn.CreateCommand())
                {
                    upd.Transaction = tran;
                    upd.CommandText = @"
UPDATE dbo.FixedAssets_FA
SET FA_Status = N'Disposed', FA_Condition = N'Scrapped', FA_DisposalDate = CAST(SYSUTCDATETIME() AS DATE),
    FA_DisposalAmount = @Amt, FA_DisposalRemarks = @Rem
WHERE FA_Id = @Id AND FA_TenantId = @T AND FA_Status <> N'Disposed';";
                    upd.Parameters.Add("@Amt", SqlDbType.Decimal).Value = disposalAmount;
                    upd.Parameters.Add("@Rem", SqlDbType.NVarChar, 400).Value = remarks;
                    upd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = assetId;
                    upd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    if (await upd.ExecuteNonQueryAsync() == 0) { tran.Rollback(); return false; }
                }

                using (var hist = conn.CreateCommand())
                {
                    hist.Transaction = tran;
                    hist.CommandText = "INSERT INTO dbo.AssetAssignments_AAH (AAH_Id, AAH_AssetId, AAH_ToCustodian, AAH_ActionType, AAH_Remarks, AAH_ActionBy) VALUES (NEWID(), @A, N'Disposed', N'DISPOSED', @Rem, @By);";
                    hist.Parameters.Add("@A", SqlDbType.UniqueIdentifier).Value = assetId;
                    hist.Parameters.Add("@Rem", SqlDbType.NVarChar, 400).Value = remarks;
                    hist.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    await hist.ExecuteNonQueryAsync();
                }

                tran.Commit();
                return true;
            }
            catch { tran.Rollback(); throw; }
        }

        // ─── Saleable Items POS (Fee Master & Receipt Integration) ───────────
        public async Task<List<SaleableSaleDto>> GetSaleableSalesAsync(Guid tenantId)
        {
            var list = new List<SaleableSaleDto>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT sis.*, CONCAT(s.S_FirstName, N' ', s.S_LastName) AS StuName, s.S_AdmissionNumber AS AdmNo
FROM dbo.SaleableItemSales_SIS sis
INNER JOIN dbo.Students_S s ON s.S_Id = sis.SIS_StudentId
WHERE sis.SIS_TenantId = @T ORDER BY sis.SIS_CreatedAt DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new SaleableSaleDto
                {
                    SIS_Id = (Guid)r["SIS_Id"],
                    SIS_SaleNumber = r["SIS_SaleNumber"].ToString() ?? string.Empty,
                    StudentName = r["StuName"].ToString() ?? string.Empty,
                    AdmissionNo = r["AdmNo"] as string,
                    SIS_Subtotal = Convert.ToDecimal(r["SIS_Subtotal"]),
                    SIS_TaxAmount = Convert.ToDecimal(r["SIS_TaxAmount"]),
                    SIS_TotalAmount = Convert.ToDecimal(r["SIS_TotalAmount"]),
                    SIS_PaymentStatus = r["SIS_PaymentStatus"].ToString() ?? "Paid",
                    SIS_FeeInvoiceId = r["SIS_FeeInvoiceId"] as Guid?,
                    SIS_PaymentId = r["SIS_PaymentId"] as Guid?,
                    SIS_SaleDate = Convert.ToDateTime(r["SIS_SaleDate"])
                });
            }
            return list;
        }

        public async Task<(bool Ok, string Message, Guid? SaleId, string? SaleNo, Guid? InvoiceId, Guid? PaymentId)> SellSaleableItemsAsync(
            Guid tenantId, SaleableSaleRequest req, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var saleId = Guid.NewGuid();
                var saleNo = await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "POS");
                var ayId = req.AcademicYearId ?? await ExpenseOpsDAL.GetDefaultAcademicYearIdAsync(conn, tran, tenantId);

                // Resolve Fee Category from Fee Master (FC-INV-SALE)
                Guid feeCatId;
                using (var fcCmd = conn.CreateCommand())
                {
                    fcCmd.Transaction = tran;
                    fcCmd.CommandText = "SELECT TOP 1 FC_Id FROM dbo.FeeCategories_FC WHERE FC_TenantId = @T AND (FC_Code = N'FC-INV-SALE' OR FC_IsActive = 1) ORDER BY CASE WHEN FC_Code = N'FC-INV-SALE' THEN 0 ELSE 1 END;";
                    fcCmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    var res = await fcCmd.ExecuteScalarAsync();
                    if (res == null || res == DBNull.Value) { tran.Rollback(); return (false, "No active Fee Category found in Fee Master.", null, null, null, null); }
                    feeCatId = (Guid)res;
                }

                // Resolve Payment Method ID
                Guid pmId = req.PaymentMethodId ?? Guid.Empty;
                if (pmId == Guid.Empty)
                {
                    using var pmCmd = conn.CreateCommand();
                    pmCmd.Transaction = tran;
                    pmCmd.CommandText = "SELECT TOP 1 PM_Id FROM dbo.PaymentMethods_PM WHERE PM_TenantId = @T AND PM_IsActive = 1 ORDER BY CASE WHEN PM_Name LIKE N'%Cash%' THEN 0 ELSE 1 END;";
                    pmCmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    var pmRes = await pmCmd.ExecuteScalarAsync();
                    if (pmRes != null && pmRes != DBNull.Value) pmId = (Guid)pmRes;
                }

                decimal sub = 0m, tax = 0m;
                var prepared = new List<(Guid ItemId, string Name, decimal Qty, decimal UnitPrice, decimal TaxRate, decimal LineTotal)>();

                foreach (var ln in req.Lines.Where(l => l.Quantity > 0))
                {
                    string itemName;
                    string itemType;
                    decimal sellPrice, taxRate;

                    using (var icmd = conn.CreateCommand())
                    {
                        icmd.Transaction = tran;
                        icmd.CommandText = "SELECT II_Name, II_ItemType, II_SellingPrice, II_TaxRate FROM dbo.InventoryItems_II WHERE II_Id = @Id AND II_TenantId = @T AND II_IsActive = 1;";
                        icmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = ln.ItemId;
                        icmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                        using var r = await icmd.ExecuteReaderAsync();
                        if (!await r.ReadAsync()) { tran.Rollback(); return (false, "Selected item not found.", null, null, null, null); }
                        itemName = r["II_Name"].ToString() ?? "Item";
                        itemType = r["II_ItemType"].ToString() ?? "CONSUMABLE";
                        sellPrice = Convert.ToDecimal(r["II_SellingPrice"]);
                        taxRate = Convert.ToDecimal(r["II_TaxRate"]);
                    }

                    if (itemType != "SALEABLE" || sellPrice <= 0)
                    {
                        tran.Rollback();
                        return (false, $"Item '{itemName}' is not a saleable item with a configured selling price.", null, null, null, null);
                    }

                    var (ok, err, _) = await DeductStockWithLockInTranAsync(conn, tran, tenantId, req.StoreId, ln.ItemId, ln.Quantity,
                        "SALE_OUT", "SALE", saleId, saleNo, $"Sold to student via {saleNo}", userId);
                    if (!ok) { tran.Rollback(); return (false, err, null, null, null, null); }

                    decimal lineSub = Math.Round(ln.Quantity * sellPrice, 2);
                    decimal lineTax = Math.Round(lineSub * (taxRate / 100m), 2);
                    sub += lineSub;
                    tax += lineTax;
                    prepared.Add((ln.ItemId, itemName, ln.Quantity, sellPrice, taxRate, lineSub + lineTax));
                }

                decimal grandTotal = sub + tax;
                if (prepared.Count == 0 || grandTotal <= 0) { tran.Rollback(); return (false, "No valid saleable items selected.", null, null, null, null); }

                // Create Fee Invoice & Items via Existing Fee Master tables
                var invId = Guid.NewGuid();
                var invNo = await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "INV");
                var today = DateTime.UtcNow.Date;
                using (var insInv = conn.CreateCommand())
                {
                    insInv.Transaction = tran;
                    insInv.CommandText = @"
INSERT INTO dbo.FeeInvoices_FI
    (FI_Id, FI_TenantId, FI_StudentId, FI_InvoiceNumber, FI_InvoiceDate, FI_DueDate,
     FI_Subtotal, FI_DiscountAmount, FI_TaxAmount, FI_TotalAmount, FI_PaidAmount, FI_BalanceAmount,
     FI_Status, FI_Notes, FI_CreatedAt, FI_UpdatedAt, FI_InvoiceType, FI_BillingPeriod)
VALUES
    (@Id, @T, @Stu, @InvNo, @Dt, @Due,
     @Sub, 0, @Tax, @Tot, @Paid, @Bal,
     @St, @Notes, SYSUTCDATETIME(), SYSUTCDATETIME(), N'StoreSale', N'Counter');";
                    insInv.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = invId;
                    insInv.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    insInv.Parameters.Add("@Stu", SqlDbType.UniqueIdentifier).Value = req.StudentId;
                    insInv.Parameters.Add("@InvNo", SqlDbType.NVarChar, 50).Value = invNo;
                    insInv.Parameters.Add("@Dt", SqlDbType.Date).Value = today;
                    insInv.Parameters.Add("@Due", SqlDbType.Date).Value = today.AddDays(7);
                    insInv.Parameters.Add("@Sub", SqlDbType.Decimal).Value = sub;
                    insInv.Parameters.Add("@Tax", SqlDbType.Decimal).Value = tax;
                    insInv.Parameters.Add("@Tot", SqlDbType.Decimal).Value = grandTotal;
                    insInv.Parameters.Add("@Paid", SqlDbType.Decimal).Value = req.CollectNow ? grandTotal : 0m;
                    insInv.Parameters.Add("@Bal", SqlDbType.Decimal).Value = req.CollectNow ? 0m : grandTotal;
                    insInv.Parameters.Add("@St", SqlDbType.NVarChar, 20).Value = req.CollectNow ? "Paid" : "unpaid";
                    insInv.Parameters.Add("@Notes", SqlDbType.NVarChar, -1).Value = $"Store Sale {saleNo}";
                    await insInv.ExecuteNonQueryAsync();
                }

                foreach (var p in prepared)
                {
                    decimal pTax = Math.Round(p.Qty * p.UnitPrice * (p.TaxRate / 100m), 2);
                    using var fii = conn.CreateCommand();
                    fii.Transaction = tran;
                    fii.CommandText = @"
INSERT INTO dbo.FeeInvoiceItems_FII (FII_Id, FII_InvoiceId, FII_FeeCategoryId, FII_Description, FII_Quantity, FII_UnitAmount, FII_DiscountAmount, FII_TaxAmount, FII_TotalAmount)
VALUES (NEWID(), @Inv, @Cat, @Desc, @Qty, @Unit, 0, @Tax, @Tot);";
                    fii.Parameters.Add("@Inv", SqlDbType.UniqueIdentifier).Value = invId;
                    fii.Parameters.Add("@Cat", SqlDbType.UniqueIdentifier).Value = feeCatId;
                    fii.Parameters.Add("@Desc", SqlDbType.NVarChar, 255).Value = $"{p.Name} ({saleNo})";
                    fii.Parameters.Add("@Qty", SqlDbType.Decimal).Value = p.Qty;
                    fii.Parameters.Add("@Unit", SqlDbType.Decimal).Value = p.UnitPrice;
                    fii.Parameters.Add("@Tax", SqlDbType.Decimal).Value = pTax;
                    fii.Parameters.Add("@Tot", SqlDbType.Decimal).Value = p.LineTotal;
                    await fii.ExecuteNonQueryAsync();
                }

                Guid? paymentId = null;
                if (req.CollectNow)
                {
                    paymentId = Guid.NewGuid();
                    var payNo = await ExpenseOpsDAL.NextDocNumberInTranAsync(conn, tran, tenantId, "RCP");
                    using var insPay = conn.CreateCommand();
                    insPay.Transaction = tran;
                    insPay.CommandText = @"
INSERT INTO dbo.Payments_PAY (PAY_Id, PAY_TenantId, PAY_StudentId, PAY_PaymentNumber, PAY_PaymentDate, PAY_Amount, PAY_PaymentMethodId, PAY_Status, PAY_Notes, PAY_CreatedBy, PAY_CreatedAt, PAY_UpdatedAt)
VALUES (@Id, @T, @Stu, @No, SYSUTCDATETIME(), @Amt, @Pm, N'Completed', @Notes, @By, SYSUTCDATETIME(), SYSUTCDATETIME());
INSERT INTO dbo.PaymentAllocations_PA (PA_Id, PA_PaymentId, PA_InvoiceId, PA_AllocatedAmount, PA_CreatedAt)
VALUES (NEWID(), @Id, @Inv, @Amt, SYSUTCDATETIME());";
                    insPay.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = paymentId.Value;
                    insPay.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    insPay.Parameters.Add("@Stu", SqlDbType.UniqueIdentifier).Value = req.StudentId;
                    insPay.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = payNo;
                    insPay.Parameters.Add("@Amt", SqlDbType.Decimal).Value = grandTotal;
                    insPay.Parameters.Add("@Pm", SqlDbType.UniqueIdentifier).Value = pmId;
                    insPay.Parameters.Add("@Notes", SqlDbType.NVarChar, -1).Value = $"Store Counter Sale {saleNo}";
                    insPay.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? Guid.NewGuid() : userId;
                    insPay.Parameters.Add("@Inv", SqlDbType.UniqueIdentifier).Value = invId;
                    await insPay.ExecuteNonQueryAsync();

                    await ExpenseOpsDAL.InsertFinanceLedgerPairInTranAsync(conn, tran, tenantId, ayId, today,
                        string.Equals(req.PaymentMode, "Cash", StringComparison.OrdinalIgnoreCase) ? "CASH" : "BANK",
                        string.Equals(req.PaymentMode, "Cash", StringComparison.OrdinalIgnoreCase) ? "Cash Counter" : "School Bank Account",
                        "INCOME", "Uniform & Book Counter Sales",
                        grandTotal, req.PaymentMode, payNo, "SALEABLE_SALE", saleId, $"Sale {saleNo} Receipt {payNo}", userId);
                }

                // Persist Sale Header & Lines
                using (var insSale = conn.CreateCommand())
                {
                    insSale.Transaction = tran;
                    insSale.CommandText = @"
INSERT INTO dbo.SaleableItemSales_SIS (SIS_Id, SIS_TenantId, SIS_SaleNumber, SIS_StudentId, SIS_AcademicYearId, SIS_StoreId, SIS_FeeInvoiceId, SIS_PaymentId, SIS_Subtotal, SIS_TaxAmount, SIS_TotalAmount, SIS_PaymentStatus, SIS_SaleDate, SIS_CreatedBy)
VALUES (@Id, @T, @No, @Stu, @Ay, @Store, @Inv, @Pay, @Sub, @Tax, @Tot, @St, @Dt, @By);";
                    insSale.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = saleId;
                    insSale.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    insSale.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = saleNo;
                    insSale.Parameters.Add("@Stu", SqlDbType.UniqueIdentifier).Value = req.StudentId;
                    insSale.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = ayId != Guid.Empty ? ayId : DBNull.Value;
                    insSale.Parameters.Add("@Store", SqlDbType.UniqueIdentifier).Value = req.StoreId;
                    insSale.Parameters.Add("@Inv", SqlDbType.UniqueIdentifier).Value = invId;
                    insSale.Parameters.Add("@Pay", SqlDbType.UniqueIdentifier).Value = (object?)paymentId ?? DBNull.Value;
                    insSale.Parameters.Add("@Sub", SqlDbType.Decimal).Value = sub;
                    insSale.Parameters.Add("@Tax", SqlDbType.Decimal).Value = tax;
                    insSale.Parameters.Add("@Tot", SqlDbType.Decimal).Value = grandTotal;
                    insSale.Parameters.Add("@St", SqlDbType.NVarChar, 20).Value = req.CollectNow ? "Paid" : "LedgerDue";
                    insSale.Parameters.Add("@Dt", SqlDbType.Date).Value = today;
                    insSale.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    await insSale.ExecuteNonQueryAsync();
                }

                foreach (var p in prepared)
                {
                    using var lnCmd = conn.CreateCommand();
                    lnCmd.Transaction = tran;
                    lnCmd.CommandText = "INSERT INTO dbo.SaleableItemSaleLines_SISL (SISL_Id, SISL_SaleId, SISL_ItemId, SISL_Quantity, SISL_UnitPrice, SISL_TaxRate, SISL_LineTotal) VALUES (NEWID(), @Sale, @Item, @Qty, @Price, @Tax, @Tot);";
                    lnCmd.Parameters.Add("@Sale", SqlDbType.UniqueIdentifier).Value = saleId;
                    lnCmd.Parameters.Add("@Item", SqlDbType.UniqueIdentifier).Value = p.ItemId;
                    lnCmd.Parameters.Add("@Qty", SqlDbType.Decimal).Value = p.Qty;
                    lnCmd.Parameters.Add("@Price", SqlDbType.Decimal).Value = p.UnitPrice;
                    lnCmd.Parameters.Add("@Tax", SqlDbType.Decimal).Value = p.TaxRate;
                    lnCmd.Parameters.Add("@Tot", SqlDbType.Decimal).Value = p.LineTotal;
                    await lnCmd.ExecuteNonQueryAsync();
                }

                tran.Commit();
                return (true, $"Sale {saleNo} completed via Fee Master ({(req.CollectNow ? "Receipt generated" : "Posted to Student Fee Ledger")}).", saleId, saleNo, invId, paymentId);
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<(bool Ok, string Message)> ReturnSaleableSaleAsync(Guid tenantId, Guid saleId, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                Guid storeId;
                Guid? invId;
                string saleNo;
                using (var sel = conn.CreateCommand())
                {
                    sel.Transaction = tran;
                    sel.CommandText = "SELECT SIS_StoreId, SIS_FeeInvoiceId, SIS_SaleNumber, SIS_PaymentStatus FROM dbo.SaleableItemSales_SIS WITH (UPDLOCK, ROWLOCK) WHERE SIS_Id = @Id AND SIS_TenantId = @T;";
                    sel.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = saleId;
                    sel.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await sel.ExecuteReaderAsync();
                    if (!await r.ReadAsync()) { tran.Rollback(); return (false, "Sale record not found."); }
                    if (r["SIS_PaymentStatus"].ToString() == "Returned") { tran.Rollback(); return (false, "Sale has already been returned."); }
                    storeId = (Guid)r["SIS_StoreId"];
                    invId = r["SIS_FeeInvoiceId"] as Guid?;
                    saleNo = r["SIS_SaleNumber"].ToString() ?? "POS";
                }

                var lines = new List<(Guid ItemId, decimal Qty, decimal Price)>();
                using (var ls = conn.CreateCommand())
                {
                    ls.Transaction = tran;
                    ls.CommandText = "SELECT SISL_ItemId, SISL_Quantity, SISL_UnitPrice FROM dbo.SaleableItemSaleLines_SISL WHERE SISL_SaleId = @Id;";
                    ls.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = saleId;
                    using var r = await ls.ExecuteReaderAsync();
                    while (await r.ReadAsync()) lines.Add(((Guid)r["SISL_ItemId"], Convert.ToDecimal(r["SISL_Quantity"]), Convert.ToDecimal(r["SISL_UnitPrice"])));
                }

                foreach (var l in lines)
                {
                    await AddBatchAndLedgerInTranAsync(conn, tran, tenantId, storeId, l.ItemId,
                        $"SRET-{saleNo}", null, l.Price, l.Qty, "SALE_RETURN", "SALE_RETURN", saleId, saleNo, $"Sale return for {saleNo}", userId);
                }

                using (var u = conn.CreateCommand())
                {
                    u.Transaction = tran;
                    u.CommandText = "UPDATE dbo.SaleableItemSales_SIS SET SIS_PaymentStatus = N'Returned' WHERE SIS_Id = @Id;";
                    u.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = saleId;
                    await u.ExecuteNonQueryAsync();
                }

                if (invId.HasValue)
                {
                    using var uInv = conn.CreateCommand();
                    uInv.Transaction = tran;
                    uInv.CommandText = "UPDATE dbo.FeeInvoices_FI SET FI_Status = N'Cancelled', FI_BalanceAmount = 0, FI_UpdatedAt = SYSUTCDATETIME() WHERE FI_Id = @Inv AND FI_PaidAmount = 0;";
                    uInv.Parameters.Add("@Inv", SqlDbType.UniqueIdentifier).Value = invId.Value;
                    await uInv.ExecuteNonQueryAsync();
                }

                tran.Commit();
                return (true, $"Sale {saleNo} returned and stock restored cleanly.");
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<(decimal BatchTotal, decimal LedgerSum)> GetStockReconciliationAsync(Guid tenantId, Guid storeId, Guid itemId)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT
    ISNULL((SELECT SUM(ISB_RemainingQty) FROM dbo.InventoryStockBatches_ISB WHERE ISB_TenantId = @T AND ISB_StoreId = @S AND ISB_ItemId = @I), 0) AS BatchTotal,
    ISNULL((SELECT SUM(ISL_QtyDelta) FROM dbo.InventoryStockLedger_ISL WHERE ISL_TenantId = @T AND ISL_StoreId = @S AND ISL_ItemId = @I), 0) AS LedgerSum;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = storeId;
            cmd.Parameters.Add("@I", SqlDbType.UniqueIdentifier).Value = itemId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            await r.ReadAsync();
            return (Convert.ToDecimal(r["BatchTotal"]), Convert.ToDecimal(r["LedgerSum"]));
        }

        // ─── Core Concurrency-Locked Ledger & FIFO/FEFO Engine ──────────────
        private static async Task AddBatchAndLedgerInTranAsync(
            SqlConnection conn, SqlTransaction tran, Guid tenantId, Guid storeId, Guid itemId,
            string batchNo, DateTime? expiryDate, decimal unitCost, decimal qty,
            string txnType, string refType, Guid refId, string refNo, string remarks, Guid? userId)
        {
            var batchId = Guid.NewGuid();
            using (var insB = conn.CreateCommand())
            {
                insB.Transaction = tran;
                insB.CommandText = @"
INSERT INTO dbo.InventoryStockBatches_ISB
    (ISB_Id, ISB_TenantId, ISB_StoreId, ISB_ItemId, ISB_BatchNo, ISB_ExpiryDate, ISB_UnitCost, ISB_ReceivedQty, ISB_RemainingQty, ISB_SourceGrnId)
VALUES
    (@Id, @T, @S, @I, @Batch, @Exp, @Cost, @Qty, @Qty, @Src);";
                insB.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = batchId;
                insB.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                insB.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = storeId;
                insB.Parameters.Add("@I", SqlDbType.UniqueIdentifier).Value = itemId;
                insB.Parameters.Add("@Batch", SqlDbType.NVarChar, 80).Value = batchNo;
                insB.Parameters.Add("@Exp", SqlDbType.Date).Value = (object?)expiryDate ?? DBNull.Value;
                insB.Parameters.Add("@Cost", SqlDbType.Decimal).Value = unitCost;
                insB.Parameters.Add("@Qty", SqlDbType.Decimal).Value = qty;
                insB.Parameters.Add("@Src", SqlDbType.UniqueIdentifier).Value = refType == "GRN" ? refId : DBNull.Value;
                await insB.ExecuteNonQueryAsync();
            }

            decimal balAfter = await ComputeStoreItemBalanceInTranAsync(conn, tran, tenantId, storeId, itemId);
            await AppendLedgerInTranAsync(conn, tran, tenantId, storeId, itemId, batchId, txnType, qty, unitCost, balAfter, refType, refId, refNo, remarks, userId);
        }

        private static async Task<(bool Ok, string Error, List<(Guid BatchId, decimal Qty, decimal UnitCost)> Consumed)> DeductStockWithLockInTranAsync(
            SqlConnection conn, SqlTransaction tran, Guid tenantId, Guid storeId, Guid itemId, decimal qtyNeeded,
            string txnType, string refType, Guid refId, string refNo, string remarks, Guid? userId)
        {
            var consumed = new List<(Guid, decimal, decimal)>();

            // Lock the InventoryItem row first to serialize concurrent issues for the same SKU cleanly
            string strategy = "FIFO";
            string itemName = "Item";
            using (var lkItem = conn.CreateCommand())
            {
                lkItem.Transaction = tran;
                lkItem.CommandText = "SELECT II_Name, II_PickStrategy FROM dbo.InventoryItems_II WITH (UPDLOCK, ROWLOCK) WHERE II_Id = @I AND II_TenantId = @T;";
                lkItem.Parameters.Add("@I", SqlDbType.UniqueIdentifier).Value = itemId;
                lkItem.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                using var r = await lkItem.ExecuteReaderAsync();
                if (!await r.ReadAsync()) return (false, "Inventory item not found.", consumed);
                itemName = r["II_Name"].ToString() ?? "Item";
                strategy = r["II_PickStrategy"].ToString() ?? "FIFO";
            }

            bool fefo = string.Equals(strategy, "FEFO", StringComparison.OrdinalIgnoreCase);
            var batches = new List<(Guid BatchId, decimal RemQty, decimal UnitCost)>();

            using (var selB = conn.CreateCommand())
            {
                selB.Transaction = tran;
                selB.CommandText = $@"
SELECT ISB_Id, ISB_RemainingQty, ISB_UnitCost
FROM dbo.InventoryStockBatches_ISB WITH (UPDLOCK, ROWLOCK)
WHERE ISB_TenantId = @T AND ISB_StoreId = @S AND ISB_ItemId = @I AND ISB_RemainingQty > 0
ORDER BY {(fefo ? "CASE WHEN ISB_ExpiryDate IS NULL THEN 1 ELSE 0 END, ISB_ExpiryDate ASC," : "")} ISB_ReceivedAt ASC;";
                selB.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                selB.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = storeId;
                selB.Parameters.Add("@I", SqlDbType.UniqueIdentifier).Value = itemId;
                using var r = await selB.ExecuteReaderAsync();
                while (await r.ReadAsync()) batches.Add(((Guid)r["ISB_Id"], Convert.ToDecimal(r["ISB_RemainingQty"]), Convert.ToDecimal(r["ISB_UnitCost"])));
            }

            decimal totalAvail = batches.Sum(b => b.RemQty);
            if (totalAvail < qtyNeeded)
            {
                return (false, $"Only {totalAvail:0.##} units of {itemName} available. Cannot issue {qtyNeeded:0.##}.", consumed);
            }

            decimal remainingToDeduct = qtyNeeded;
            decimal runningBalance = totalAvail;

            foreach (var b in batches)
            {
                if (remainingToDeduct <= 0) break;
                decimal take = Math.Min(b.RemQty, remainingToDeduct);

                using (var ub = conn.CreateCommand())
                {
                    ub.Transaction = tran;
                    ub.CommandText = "UPDATE dbo.InventoryStockBatches_ISB SET ISB_RemainingQty = ISB_RemainingQty - @Take WHERE ISB_Id = @Id;";
                    ub.Parameters.Add("@Take", SqlDbType.Decimal).Value = take;
                    ub.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = b.BatchId;
                    await ub.ExecuteNonQueryAsync();
                }

                runningBalance -= take;
                remainingToDeduct -= take;
                consumed.Add((b.BatchId, take, b.UnitCost));

                await AppendLedgerInTranAsync(conn, tran, tenantId, storeId, itemId, b.BatchId, txnType, -take, b.UnitCost, runningBalance, refType, refId, refNo, remarks, userId);
            }

            return (true, string.Empty, consumed);
        }

        private static async Task<decimal> ComputeStoreItemBalanceInTranAsync(SqlConnection conn, SqlTransaction tran, Guid tenantId, Guid storeId, Guid itemId)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandText = "SELECT ISNULL(SUM(ISB_RemainingQty), 0) FROM dbo.InventoryStockBatches_ISB WHERE ISB_TenantId = @T AND ISB_StoreId = @S AND ISB_ItemId = @I;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = storeId;
            cmd.Parameters.Add("@I", SqlDbType.UniqueIdentifier).Value = itemId;
            return Convert.ToDecimal(await cmd.ExecuteScalarAsync());
        }

        private static async Task AppendLedgerInTranAsync(
            SqlConnection conn, SqlTransaction tran, Guid tenantId, Guid storeId, Guid itemId, Guid? batchId,
            string txnType, decimal qtyDelta, decimal unitCost, decimal balAfter, string refType, Guid refId, string refNo, string remarks, Guid? userId)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandText = @"
INSERT INTO dbo.InventoryStockLedger_ISL
    (ISL_Id, ISL_TenantId, ISL_StoreId, ISL_ItemId, ISL_BatchId, ISL_TxnType, ISL_QtyDelta, ISL_UnitCost, ISL_TotalValue, ISL_BalanceAfter, ISL_ReferenceType, ISL_ReferenceId, ISL_ReferenceNumber, ISL_Remarks, ISL_CreatedBy)
VALUES
    (NEWID(), @T, @S, @I, @B, @Typ, @Delta, @Cost, @Tot, @Bal, @RTyp, @RId, @RNo, @Rem, @By);";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = storeId;
            cmd.Parameters.Add("@I", SqlDbType.UniqueIdentifier).Value = itemId;
            cmd.Parameters.Add("@B", SqlDbType.UniqueIdentifier).Value = (object?)batchId ?? DBNull.Value;
            cmd.Parameters.Add("@Typ", SqlDbType.NVarChar, 30).Value = txnType;
            cmd.Parameters.Add("@Delta", SqlDbType.Decimal).Value = qtyDelta;
            cmd.Parameters.Add("@Cost", SqlDbType.Decimal).Value = unitCost;
            cmd.Parameters.Add("@Tot", SqlDbType.Decimal).Value = Math.Round(qtyDelta * unitCost, 2);
            cmd.Parameters.Add("@Bal", SqlDbType.Decimal).Value = balAfter;
            cmd.Parameters.Add("@RTyp", SqlDbType.NVarChar, 40).Value = refType;
            cmd.Parameters.Add("@RId", SqlDbType.UniqueIdentifier).Value = refId;
            cmd.Parameters.Add("@RNo", SqlDbType.NVarChar, 60).Value = refNo;
            cmd.Parameters.Add("@Rem", SqlDbType.NVarChar, 400).Value = (object?)remarks ?? DBNull.Value;
            cmd.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = (object?)userId ?? DBNull.Value;
            await cmd.ExecuteNonQueryAsync();
        }

        private static InventoryItem MapItem(SqlDataReader r) => new()
        {
            II_Id = (Guid)r["II_Id"],
            II_Sku = r["II_Sku"].ToString() ?? string.Empty,
            II_Barcode = r["II_Barcode"] as string,
            II_Name = r["II_Name"].ToString() ?? string.Empty,
            II_CategoryId = (Guid)r["II_CategoryId"],
            CategoryName = r["PC_CategoryName"] as string,
            II_UnitId = (Guid)r["II_UnitId"],
            UnitName = r["PU_UnitName"] as string,
            II_BrandId = r["II_BrandId"] as Guid?,
            BrandName = r["PB_BrandName"] as string,
            II_ItemType = r["II_ItemType"].ToString() ?? "CONSUMABLE",
            II_OpeningStock = Convert.ToDecimal(r["II_OpeningStock"]),
            II_ReorderLevel = Convert.ToDecimal(r["II_ReorderLevel"]),
            II_MaxLevel = r["II_MaxLevel"] as decimal?,
            II_DefaultVendorId = r["II_DefaultVendorId"] as Guid?,
            VendorName = r["V_Name"] as string,
            II_DefaultStoreId = r["II_DefaultStoreId"] as Guid?,
            StoreName = r["IS_Name"] as string,
            II_PurchasePrice = Convert.ToDecimal(r["II_PurchasePrice"]),
            II_SellingPrice = Convert.ToDecimal(r["II_SellingPrice"]),
            II_TaxRate = Convert.ToDecimal(r["II_TaxRate"]),
            II_PickStrategy = r["II_PickStrategy"].ToString() ?? "FIFO",
            II_DepreciationPercent = Convert.ToDecimal(r["II_DepreciationPercent"]),
            II_LocationRack = r["II_LocationRack"] as string,
            II_PhotoUrl = r["II_PhotoUrl"] as string,
            II_IsActive = Convert.ToBoolean(r["II_IsActive"]),
            CurrentStock = Convert.ToDecimal(r["CurrentStock"]),
            StockValuation = Convert.ToDecimal(r["StockVal"])
        };
    }
}
