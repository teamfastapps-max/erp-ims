// IMS.DAL/Common/MasterDAL.cs
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using IMS.DAL.Interfaces;
using IMS.Models.Common.Master;

namespace IMS.DAL.Common
{
    /// <summary>
    /// Generic DAL for all master/lookup tables. Each entity has ONE
    /// multi-action stored procedure (USP_{EntityName}) handling
    /// GetAll/GetById/Insert/Update/ToggleActive/Delete/Deactivate.
    /// </summary>
    public class MasterDAL : IMasterDAL
    {
        private readonly DBHelper _dbHelper;

        public MasterDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }

        public List<Dictionary<string, object>> GetAll(MasterConfig config, Guid? tenantId = null)
        {
            var parameters = new Dictionary<string, object> { { "@Action", "GetAll" } };
            if (config.HasAuditColumns && tenantId.HasValue && tenantId.Value != Guid.Empty)
                parameters["@TenantId"] = tenantId.Value;

            var table = _dbHelper.ExecuteStoredProcedure(config.SpName, parameters);
            return ToDictionaryList(table);
        }

        public Dictionary<string, object>? GetById(MasterConfig config, Guid id, Guid? tenantId = null)
        {
            var parameters = new Dictionary<string, object>
            {
                { "@Action", "GetById" },
                { "@" + config.KeyColumn, id }
            };
            if (config.HasAuditColumns && tenantId.HasValue && tenantId.Value != Guid.Empty)
                parameters["@TenantId"] = tenantId.Value;

            var table = _dbHelper.ExecuteStoredProcedure(config.SpName, parameters);
            return ToDictionaryList(table).FirstOrDefault();
        }

        public bool Update(MasterConfig config, Guid id, Dictionary<string, object> values, Guid tenantId, Guid updatedBy)
        {
            var parameters = BuildFieldParameters(config, values);
            parameters["@Action"] = "Update";
            parameters["@" + config.KeyColumn] = id;

            if (config.HasAuditColumns)
            {
                parameters["@TenantId"] = tenantId;
                parameters["@UpdatedBy"] = updatedBy;
            }

            return _dbHelper.ExecuteStoredProcedureNonQuery(config.SpName, parameters) != 0;
        }

        public bool Delete(MasterConfig config, Guid id, Guid? tenantId = null)
        {
            var parameters = new Dictionary<string, object>
            {
                { "@Action", config.SoftDelete ? "Deactivate" : "Delete" },
                { "@" + config.KeyColumn, id }
            };
            if (config.HasAuditColumns && tenantId.HasValue && tenantId.Value != Guid.Empty)
                parameters["@TenantId"] = tenantId.Value;

            var rows = _dbHelper.ExecuteStoredProcedureNonQuery(config.SpName, parameters);
            return rows != 0;
        }

        public bool ToggleActive(MasterConfig config, Guid id, Guid? tenantId = null)
        {
            var parameters = new Dictionary<string, object>
            {
                { "@Action", "ToggleActive" },
                { "@" + config.KeyColumn, id }
            };
            if (config.HasAuditColumns && tenantId.HasValue && tenantId.Value != Guid.Empty)
                parameters["@TenantId"] = tenantId.Value;

            var rows = _dbHelper.ExecuteStoredProcedureNonQuery(config.SpName, parameters);
            return rows != 0;
        }

        public Guid Insert(MasterConfig config, Dictionary<string, object> values, Guid tenantId, Guid createdBy)
        {
            var parameters = BuildFieldParameters(config, values);
            parameters["@Action"] = "Insert";
            parameters["@NewId"] = DBNull.Value;

            if (config.HasAuditColumns)
            {
                parameters["@TenantId"] = tenantId;
                parameters["@CreatedBy"] = createdBy;
            }

            var outputVal = _dbHelper.ExecuteStoredProcedureWithOutput(config.SpName, parameters, "@NewId");
            return Guid.TryParse(outputVal?.ToString(), out var newGuid) ? newGuid : Guid.Empty;
        }

        public bool ExistsByField(MasterConfig config, string columnName, object value, Guid? excludeId = null, Guid? tenantId = null)
        {
            var sql = $"SELECT COUNT(1) FROM {config.TableName} WHERE [{columnName}] = @Value";

            if (config.HasAuditColumns && tenantId.HasValue && tenantId.Value != Guid.Empty && !string.IsNullOrEmpty(config.TenantColumn))
            {
                sql += $" AND [{config.TenantColumn}] = @TenantId";
            }

            if (config.TableName.EndsWith("_B") || config.TableName.EndsWith("_C"))
            {
                var prefix = config.KeyColumn.Split('_')[0];
                sql += $" AND [{prefix}_DeletedAt] IS NULL";
            }

            var parameters = new Dictionary<string, object>
            {
                { "@Value", UnwrapScalarAsString(value) ?? (object)DBNull.Value }
            };

            if (config.HasAuditColumns && tenantId.HasValue && tenantId.Value != Guid.Empty && !string.IsNullOrEmpty(config.TenantColumn))
                parameters["@TenantId"] = tenantId.Value;

            if (excludeId.HasValue)
            {
                sql += $" AND [{config.KeyColumn}] <> @ExcludeId";
                parameters["@ExcludeId"] = excludeId.Value;
            }

            var result = _dbHelper.ExecuteScalar(sql, parameters);
            return Convert.ToInt32(result) > 0;
        }

        private static string? UnwrapScalarAsString(object? raw)
        {
            if (raw == null || raw == DBNull.Value) return null;
            if (raw is JsonElement je)
            {
                return je.ValueKind switch
                {
                    JsonValueKind.String => je.GetString()?.Trim(),
                    JsonValueKind.Null or JsonValueKind.Undefined => null,
                    _ => je.ToString().Trim()
                };
            }
            return raw.ToString()?.Trim();
        }

        private Dictionary<string, object> BuildFieldParameters(MasterConfig config, Dictionary<string, object> values)
        {
            var parameters = new Dictionary<string, object>();

            foreach (var field in config.Fields)
            {
                if (!values.ContainsKey(field.ColumnName)) continue;

                var rawValue = values[field.ColumnName];
                var convertedValue = ConvertValueForFieldType(field, rawValue);
                parameters["@" + field.ColumnName] = convertedValue;
            }

            return parameters;
        }

        /// <summary>
        /// Converts a raw value (from JSON or .NET dictionary) to the exact CLR type matching MasterFieldType.
        /// Explicitly preserves Text/TextArea values as strings so numeric codes like "001" or "700001" are never mangled.
        /// </summary>
        internal static object ConvertValueForFieldType(MasterFieldConfig field, object? rawValue)
        {
            if (rawValue == null || rawValue == DBNull.Value)
                return DBNull.Value;

            if (rawValue is JsonElement je)
            {
                switch (je.ValueKind)
                {
                    case JsonValueKind.Null:
                    case JsonValueKind.Undefined:
                        return DBNull.Value;
                    case JsonValueKind.True:
                        rawValue = true;
                        break;
                    case JsonValueKind.False:
                        rawValue = false;
                        break;
                    case JsonValueKind.Number:
                        rawValue = je.TryGetDecimal(out var dec) ? dec : je.GetDouble();
                        break;
                    case JsonValueKind.String:
                        rawValue = je.GetString();
                        break;
                    default:
                        rawValue = je.ToString();
                        break;
                }
            }

            if (rawValue == null)
                return DBNull.Value;

            var stringValue = rawValue.ToString();
            if (string.IsNullOrWhiteSpace(stringValue))
                return DBNull.Value;

            switch (field.FieldType)
            {
                case MasterFieldType.Text:
                case MasterFieldType.TextArea:
                    return stringValue.Trim();

                case MasterFieldType.Date:
                case MasterFieldType.DateTime:
                    if (rawValue is DateTime dt) return dt;
                    if (DateTime.TryParse(stringValue, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateVal))
                        return dateVal;
                    return DBNull.Value;

                case MasterFieldType.Number:
                    if (rawValue is decimal d) return d;
                    if (rawValue is int i) return i;
                    if (decimal.TryParse(stringValue, NumberStyles.Any, CultureInfo.InvariantCulture, out var numVal))
                        return numVal;
                    return DBNull.Value;

                case MasterFieldType.Boolean:
                    if (rawValue is bool b) return b;
                    if (bool.TryParse(stringValue, out var boolVal)) return boolVal;
                    if (stringValue == "1") return true;
                    if (stringValue == "0") return false;
                    return DBNull.Value;

                case MasterFieldType.Dropdown:
                    if (rawValue is Guid g) return g;
                    if (Guid.TryParse(stringValue, out var guidVal)) return guidVal;
                    return stringValue.Trim();

                default:
                    return stringValue;
            }
        }

        private List<Dictionary<string, object>> ToDictionaryList(DataTable table)
        {
            var list = new List<Dictionary<string, object>>();
            if (table == null) return list;

            foreach (DataRow row in table.Rows)
            {
                var dict = new Dictionary<string, object>();
                foreach (DataColumn col in table.Columns)
                {
                    dict[col.ColumnName] = row[col] == DBNull.Value ? null : row[col];
                }
                list.Add(dict);
            }
            return list;
        }
    }
}
