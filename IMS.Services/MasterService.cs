// IMS.Services/MasterService.cs
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Net.Mail;
using System.Text.Json;
using System.Text.RegularExpressions;
using IMS.DAL.Interfaces;
using IMS.Models.Common;
using IMS.Models.Common.Master;
using IMS.Services.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace IMS.Services
{
    /// <summary>
    /// Generic service layer for all master/lookup entities.
    /// Applies field-level & cross-field validation driven by MasterConfig,
    /// produces standardized alert results, and logs database exceptions cleanly.
    /// </summary>
    public class MasterService : IMasterService
    {
        private readonly IMasterDAL _masterDAL;
        private readonly ILogger<MasterService> _logger;
        private static readonly Regex PhonePattern = new(@"^[\+\d\s\-\(\)]{6,25}$", RegexOptions.Compiled);

        public MasterService(IMasterDAL masterDAL, ILogger<MasterService>? logger = null)
        {
            _masterDAL = masterDAL;
            _logger = logger ?? NullLogger<MasterService>.Instance;
        }

        public List<Dictionary<string, object>> GetAll(string entityType, Guid? tenantId = null)
        {
            var config = MasterConfigRegistry.GetByEntityType(entityType);
            if (config == null) return new List<Dictionary<string, object>>();
            return _masterDAL.GetAll(config, tenantId);
        }

        public Dictionary<string, object>? GetById(string entityType, Guid id, Guid? tenantId = null)
        {
            var config = MasterConfigRegistry.GetByEntityType(entityType);
            if (config == null) return null;
            return _masterDAL.GetById(config, id, tenantId);
        }

        public (bool Success, string Message, Guid Id) Create(string entityType, Dictionary<string, object> values, Guid tenantId, Guid createdBy)
        {
            var res = CreateWithAlert(entityType, values, tenantId, createdBy);
            return (res.Success, res.Message, res.Id);
        }

        public (bool Success, string Message) Update(string entityType, Guid id, Dictionary<string, object> values, Guid tenantId, Guid updatedBy)
        {
            var res = UpdateWithAlert(entityType, id, values, tenantId, updatedBy);
            return (res.Success, res.Message);
        }

        public (bool Success, string Message) Delete(string entityType, Guid id)
        {
            var res = DeleteWithAlert(entityType, id);
            return (res.Success, res.Message);
        }

        public MasterOperationResult CreateWithAlert(string entityType, Dictionary<string, object> values, Guid tenantId, Guid createdBy)
        {
            var config = GetConfigOrThrow(entityType);
            var errors = Validate(config, values, excludeId: null, tenantId);
            if (errors.Count > 0)
            {
                bool hasDup = errors.Values.Any(v => v.Contains("already exists", StringComparison.OrdinalIgnoreCase));
                return new MasterOperationResult
                {
                    Success = false,
                    Status = AlertStatus.Warning,
                    Message = errors.Count == 1 ? errors.Values.First() : AlertMessages.Validation,
                    Errors = errors,
                    IsConflict = hasDup,
                    IsValidationFailure = true
                };
            }

            try
            {
                var newId = _masterDAL.Insert(config, values, tenantId, createdBy);
                return new MasterOperationResult
                {
                    Success = true,
                    Status = AlertStatus.Success,
                    Message = AlertMessages.Created(config.DisplayName),
                    Id = newId
                };
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error creating {EntityType} for tenant {TenantId}", entityType, tenantId);
                return MapSqlFailure(ex, config.DisplayName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error creating {EntityType} for tenant {TenantId}", entityType, tenantId);
                return new MasterOperationResult { Success = false, Status = AlertStatus.Error, Message = AlertMessages.Failed };
            }
        }

        public MasterOperationResult UpdateWithAlert(string entityType, Guid id, Dictionary<string, object> values, Guid tenantId, Guid updatedBy)
        {
            var config = GetConfigOrThrow(entityType);
            var existing = _masterDAL.GetById(config, id, tenantId);
            if (existing == null)
            {
                return new MasterOperationResult
                {
                    Success = false,
                    Status = AlertStatus.Warning,
                    Message = $"{config.DisplayName} not found.",
                    IsNotFound = true
                };
            }

            var errors = Validate(config, values, excludeId: id, tenantId);
            if (errors.Count > 0)
            {
                bool hasDup = errors.Values.Any(v => v.Contains("already exists", StringComparison.OrdinalIgnoreCase));
                return new MasterOperationResult
                {
                    Success = false,
                    Status = AlertStatus.Warning,
                    Message = errors.Count == 1 ? errors.Values.First() : AlertMessages.Validation,
                    Errors = errors,
                    IsConflict = hasDup,
                    IsValidationFailure = true
                };
            }

            try
            {
                _masterDAL.Update(config, id, values, tenantId, updatedBy);
                return new MasterOperationResult
                {
                    Success = true,
                    Status = AlertStatus.Success,
                    Message = AlertMessages.Updated(config.DisplayName),
                    Id = id
                };
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error updating {EntityType} {Id} for tenant {TenantId}", entityType, id, tenantId);
                return MapSqlFailure(ex, config.DisplayName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error updating {EntityType} {Id}", entityType, id);
                return new MasterOperationResult { Success = false, Status = AlertStatus.Error, Message = AlertMessages.Failed };
            }
        }

        public MasterOperationResult DeleteWithAlert(string entityType, Guid id, Guid? tenantId = null)
        {
            var config = GetConfigOrThrow(entityType);
            var existing = _masterDAL.GetById(config, id, tenantId);
            if (existing == null)
            {
                return new MasterOperationResult
                {
                    Success = false,
                    Status = AlertStatus.Warning,
                    Message = $"{config.DisplayName} not found.",
                    IsNotFound = true
                };
            }

            try
            {
                var deleted = _masterDAL.Delete(config, id, tenantId);
                if (!deleted)
                {
                    return new MasterOperationResult
                    {
                        Success = false,
                        Status = AlertStatus.Error,
                        Message = $"Unable to delete {config.DisplayName}."
                    };
                }

                return new MasterOperationResult
                {
                    Success = true,
                    Status = AlertStatus.Success,
                    Message = config.SoftDelete
                        ? AlertMessages.Deactivated(config.DisplayName)
                        : AlertMessages.Deleted(config.DisplayName),
                    Id = id
                };
            }
            catch (SqlException ex)
            {
                _logger.LogWarning(ex, "SQL delete conflict/error for {EntityType} {Id}", entityType, id);
                return MapSqlFailure(ex, config.DisplayName, isDelete: true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error deleting {EntityType} {Id}", entityType, id);
                return new MasterOperationResult { Success = false, Status = AlertStatus.Error, Message = AlertMessages.Failed };
            }
        }

        public MasterOperationResult ToggleStatusWithAlert(string entityType, Guid id, Guid? tenantId = null)
        {
            var config = GetConfigOrThrow(entityType);
            var existing = _masterDAL.GetById(config, id, tenantId);
            if (existing == null)
            {
                return new MasterOperationResult
                {
                    Success = false,
                    Status = AlertStatus.Warning,
                    Message = $"{config.DisplayName} not found.",
                    IsNotFound = true
                };
            }

            try
            {
                var ok = _masterDAL.ToggleActive(config, id, tenantId);
                if (!ok)
                    return new MasterOperationResult { Success = false, Status = AlertStatus.Error, Message = AlertMessages.Failed };

                var updated = _masterDAL.GetById(config, id, tenantId);
                bool nowActive = true;
                if (updated != null && !string.IsNullOrEmpty(config.IsActiveColumn) && updated.TryGetValue(config.IsActiveColumn, out var val) && val != null)
                {
                    nowActive = Convert.ToBoolean(val);
                }

                return new MasterOperationResult
                {
                    Success = true,
                    Status = AlertStatus.Success,
                    Message = nowActive ? AlertMessages.Activated(config.DisplayName) : AlertMessages.Deactivated(config.DisplayName),
                    Id = id
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error toggling status for {EntityType} {Id}", entityType, id);
                return new MasterOperationResult { Success = false, Status = AlertStatus.Error, Message = AlertMessages.Failed };
            }
        }

        private static MasterOperationResult MapSqlFailure(SqlException ex, string entityDisplayName, bool isDelete = false)
        {
            if (ex.Number == 547 || (ex.Number == 50000 && (ex.Message.Contains("in use", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("cannot be deleted", StringComparison.OrdinalIgnoreCase))))
            {
                var msg = ex.Number == 50000 ? ex.Message : AlertMessages.InUse(entityDisplayName);
                return new MasterOperationResult { Success = false, Status = AlertStatus.Warning, Message = msg, IsConflict = true };
            }
            if (ex.Number == 2601 || ex.Number == 2627)
            {
                return new MasterOperationResult { Success = false, Status = AlertStatus.Warning, Message = AlertMessages.Duplicate(entityDisplayName), IsConflict = true };
            }
            if (ex.Number == 50000 && !string.IsNullOrWhiteSpace(ex.Message))
            {
                return new MasterOperationResult { Success = false, Status = AlertStatus.Warning, Message = ex.Message, IsValidationFailure = true };
            }
            return new MasterOperationResult
            {
                Success = false,
                Status = AlertStatus.Error,
                Message = isDelete ? $"Unable to delete {entityDisplayName}." : AlertMessages.Failed
            };
        }

        private static MasterConfig GetConfigOrThrow(string entityType)
        {
            var config = MasterConfigRegistry.GetByEntityType(entityType);
            if (config == null)
                throw new ArgumentException($"No master configuration found for entity type '{entityType}'.");
            return config;
        }

        private static string? ExtractStringValue(Dictionary<string, object> values, string columnName)
        {
            if (!values.TryGetValue(columnName, out var rawValue) || rawValue == null || rawValue == DBNull.Value)
                return null;

            if (rawValue is JsonElement je)
            {
                return je.ValueKind switch
                {
                    JsonValueKind.Null or JsonValueKind.Undefined => null,
                    JsonValueKind.String => je.GetString(),
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    _ => je.ToString()
                };
            }
            return rawValue.ToString();
        }

        private Dictionary<string, string> Validate(MasterConfig config, Dictionary<string, object> values, Guid? excludeId, Guid? tenantId)
        {
            var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var field in config.Fields)
            {
                var stringValue = ExtractStringValue(values, field.ColumnName)?.Trim();

                if (field.IsRequired && string.IsNullOrWhiteSpace(stringValue))
                {
                    errors[field.ColumnName] = $"{field.DisplayName} is required.";
                    continue;
                }

                if (string.IsNullOrWhiteSpace(stringValue))
                    continue;

                if (field.MaxLength.HasValue && stringValue.Length > field.MaxLength.Value)
                {
                    errors[field.ColumnName] = $"{field.DisplayName} must not exceed {field.MaxLength.Value} characters.";
                    continue;
                }

                if (field.FieldType == MasterFieldType.Number)
                {
                    if (!decimal.TryParse(stringValue, NumberStyles.Any, CultureInfo.InvariantCulture, out var num))
                    {
                        errors[field.ColumnName] = $"Please enter a valid number for {field.DisplayName}.";
                        continue;
                    }
                    if (field.MinValue.HasValue && num < field.MinValue.Value)
                    {
                        errors[field.ColumnName] = $"{field.DisplayName} must be at least {field.MinValue.Value}.";
                        continue;
                    }
                    if (field.MaxValue.HasValue && num > field.MaxValue.Value)
                    {
                        errors[field.ColumnName] = $"{field.DisplayName} must not exceed {field.MaxValue.Value}.";
                        continue;
                    }
                }

                if (string.Equals(field.Format, "email", StringComparison.OrdinalIgnoreCase))
                {
                    try { _ = new MailAddress(stringValue); }
                    catch
                    {
                        errors[field.ColumnName] = $"Please enter a valid email address for {field.DisplayName}.";
                        continue;
                    }
                }

                if (string.Equals(field.Format, "phone", StringComparison.OrdinalIgnoreCase) && !PhonePattern.IsMatch(stringValue))
                {
                    errors[field.ColumnName] = $"Please enter a valid phone number for {field.DisplayName}.";
                    continue;
                }

                if (field.FieldType == MasterFieldType.Date)
                {
                    if (!DateTime.TryParse(stringValue, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
                    {
                        errors[field.ColumnName] = $"Please enter a valid date for {field.DisplayName}.";
                        continue;
                    }
                    if (field.MinDate.HasValue && parsedDate < field.MinDate.Value)
                    {
                        errors[field.ColumnName] = $"{field.DisplayName} cannot be before {field.MinDate.Value:dd/MM/yyyy}.";
                        continue;
                    }
                    if (field.MaxDate.HasValue && parsedDate > field.MaxDate.Value)
                    {
                        errors[field.ColumnName] = $"{field.DisplayName} cannot be after {field.MaxDate.Value:dd/MM/yyyy}.";
                        continue;
                    }
                    if (!field.AllowFutureDates && parsedDate > DateTime.Today)
                    {
                        errors[field.ColumnName] = $"{field.DisplayName} cannot be a future date.";
                        continue;
                    }
                    if (!field.AllowPastDates && parsedDate < DateTime.Today)
                    {
                        errors[field.ColumnName] = $"{field.DisplayName} cannot be a past date.";
                        continue;
                    }
                }

                if (field.IsUnique && _masterDAL.ExistsByField(config, field.ColumnName, stringValue, excludeId, tenantId))
                {
                    errors[field.ColumnName] = AlertMessages.Duplicate($"{field.DisplayName} '{stringValue}'");
                }
            }

            // Date range validation
            foreach (var field in config.Fields.Where(f => f.FieldType == MasterFieldType.Date && !string.IsNullOrEmpty(f.DateRangeStartField) && !string.IsNullOrEmpty(f.DateRangeEndField)))
            {
                var startStr = ExtractStringValue(values, field.DateRangeStartField);
                var endStr = ExtractStringValue(values, field.DateRangeEndField);
                if (!string.IsNullOrWhiteSpace(startStr) && !string.IsNullOrWhiteSpace(endStr)
                    && DateTime.TryParse(startStr, CultureInfo.InvariantCulture, DateTimeStyles.None, out var startDate)
                    && DateTime.TryParse(endStr, CultureInfo.InvariantCulture, DateTimeStyles.None, out var endDate)
                    && endDate < startDate)
                {
                    errors[field.DateRangeEndField] = "End Date cannot be before Start Date.";
                }
            }

            // Cross-field Subject PassMarks <= MaxMarks
            if (config.EntityType.Equals("Subject", StringComparison.OrdinalIgnoreCase))
            {
                if (decimal.TryParse(ExtractStringValue(values, "SB_MaxMarks"), NumberStyles.Any, CultureInfo.InvariantCulture, out var maxM)
                    && decimal.TryParse(ExtractStringValue(values, "SB_PassMarks"), NumberStyles.Any, CultureInfo.InvariantCulture, out var passM)
                    && passM > maxM)
                {
                    errors["SB_PassMarks"] = "Pass Marks cannot exceed Maximum Marks.";
                }
            }

            // Cross-field Discount Percentage <= 100
            if (config.EntityType.Equals("Discount", StringComparison.OrdinalIgnoreCase))
            {
                var dType = ExtractStringValue(values, "DIS_DiscountType");
                if (string.Equals(dType, "percentage", StringComparison.OrdinalIgnoreCase)
                    && decimal.TryParse(ExtractStringValue(values, "DIS_Value"), NumberStyles.Any, CultureInfo.InvariantCulture, out var pctVal)
                    && pctVal > 100m)
                {
                    errors["DIS_Value"] = "Percentage discount cannot exceed 100%.";
                }
            }

            // Cross-field NotificationTemplate Email requires Subject
            if (config.EntityType.Equals("NotificationTemplate", StringComparison.OrdinalIgnoreCase))
            {
                var channel = ExtractStringValue(values, "NT_Channel");
                var subject = ExtractStringValue(values, "NT_Subject");
                if (string.Equals(channel, "Email", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(subject))
                {
                    errors["NT_Subject"] = "Email Subject Line is required for Email templates.";
                }
            }

            return errors;
        }
    }
}
