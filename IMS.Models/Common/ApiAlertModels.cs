using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace IMS.Models.Common
{
    public static class AlertStatus
    {
        public const string Success = "success";
        public const string Error = "error";
        public const string Warning = "warning";
        public const string Info = "info";
    }

    /// <summary>
    /// Standardized default messages shared across controllers, services, and UI helpers.
    /// </summary>
    public static class AlertMessages
    {
        public static string Created(string entity) => $"{entity} created successfully.";
        public static string Updated(string entity) => $"{entity} updated successfully.";
        public static string Deleted(string entity) => $"{entity} deleted successfully.";
        public static string Activated(string entity) => $"{entity} activated successfully.";
        public static string Deactivated(string entity) => $"{entity} deactivated successfully.";
        public static string Duplicate(string entity) => $"{entity} already exists.";
        public static string InUse(string entity) => $"This {entity.ToLowerInvariant()} is in use and cannot be deleted.";

        public const string Failed = "Something went wrong. Please try again.";
        public const string Validation = "Please correct the highlighted fields.";
        public const string Forbidden = "You do not have permission to perform this action.";
        public const string NotFound = "The requested record could not be found.";
        public const string SessionExpired = "Your session has expired. Please log in again.";
    }

    /// <summary>
    /// Uniform JSON/flash response payload emitted by backend APIs and MVC controllers.
    /// Includes both 'status' and backward-compatible 'success' flags.
    /// </summary>
    public class ApiAlertResponse
    {
        [JsonPropertyName("status")]
        public string Status { get; set; } = AlertStatus.Success;

        [JsonPropertyName("success")]
        public bool Success => Status == AlertStatus.Success;

        [JsonPropertyName("message")]
        public string Message { get; set; } = string.Empty;

        [JsonPropertyName("errors")]
        public Dictionary<string, string> Errors { get; set; } = new();

        [JsonPropertyName("id")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public object? Id { get; set; }

        [JsonPropertyName("data")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public object? Data { get; set; }

        public static ApiAlertResponse Ok(string message, object? id = null, object? data = null) => new()
        {
            Status = AlertStatus.Success,
            Message = message,
            Id = id,
            Data = data
        };

        public static ApiAlertResponse Warn(string message, Dictionary<string, string>? errors = null) => new()
        {
            Status = AlertStatus.Warning,
            Message = message,
            Errors = errors ?? new()
        };

        public static ApiAlertResponse Fail(string message, Dictionary<string, string>? errors = null) => new()
        {
            Status = AlertStatus.Error,
            Message = message,
            Errors = errors ?? new()
        };
    }

    public class FlashAlertModel
    {
        public string Status { get; set; } = AlertStatus.Info;
        public string Message { get; set; } = string.Empty;
        public string? Title { get; set; }
    }
}
