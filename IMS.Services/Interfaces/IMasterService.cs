// IMS.Services/Interfaces/IMasterService.cs
using System;
using System.Collections.Generic;
using IMS.Models.Common;

namespace IMS.Services.Interfaces
{
    public class MasterOperationResult
    {
        public bool Success { get; set; }
        public string Status { get; set; } = AlertStatus.Error;
        public string Message { get; set; } = string.Empty;
        public Dictionary<string, string> Errors { get; set; } = new();
        public Guid Id { get; set; }
        public bool IsNotFound { get; set; }
        public bool IsConflict { get; set; }
        public bool IsValidationFailure { get; set; }

        public ApiAlertResponse ToApiResponse(object? data = null) => new()
        {
            Status = Status,
            Message = Message,
            Errors = Errors,
            Id = Id == Guid.Empty ? null : Id,
            Data = data
        };
    }

    public interface IMasterService
    {
        List<Dictionary<string, object>> GetAll(string entityType, Guid? tenantId = null);
        Dictionary<string, object>? GetById(string entityType, Guid id, Guid? tenantId = null);
        (bool Success, string Message, Guid Id) Create(string entityType, Dictionary<string, object> values, Guid tenantId, Guid createdBy);
        (bool Success, string Message) Update(string entityType, Guid id, Dictionary<string, object> values, Guid tenantId, Guid updatedBy);
        (bool Success, string Message) Delete(string entityType, Guid id);

        MasterOperationResult CreateWithAlert(string entityType, Dictionary<string, object> values, Guid tenantId, Guid createdBy);
        MasterOperationResult UpdateWithAlert(string entityType, Guid id, Dictionary<string, object> values, Guid tenantId, Guid updatedBy);
        MasterOperationResult DeleteWithAlert(string entityType, Guid id, Guid? tenantId = null);
        MasterOperationResult ToggleStatusWithAlert(string entityType, Guid id, Guid? tenantId = null);
    }
}
