using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Text.Json;
using System.Threading.Tasks;
using IMS.Models.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace IMS.Web.Extensions
{
    public static class ControllerAlertExtensions
    {
        public const string FlashTempDataKey = "IMS_FLASH_ALERT";

        public static IActionResult JsonAlertSuccess(this Controller controller, string message, object? id = null, object? data = null)
            => controller.Json(ApiAlertResponse.Ok(message, id, data));

        public static IActionResult JsonAlertWarning(this Controller controller, string message, int statusCode = StatusCodes.Status400BadRequest, Dictionary<string, string>? errors = null)
        {
            controller.Response.StatusCode = statusCode;
            return controller.Json(ApiAlertResponse.Warn(message, errors));
        }

        public static IActionResult JsonAlertError(this Controller controller, string message, int statusCode = StatusCodes.Status400BadRequest, Dictionary<string, string>? errors = null)
        {
            controller.Response.StatusCode = statusCode;
            return controller.Json(ApiAlertResponse.Fail(message, errors));
        }

        public static IActionResult JsonAlertValidation(this Controller controller, Dictionary<string, string> errors, string? message = null)
            => controller.JsonAlertWarning(message ?? AlertMessages.Validation, StatusCodes.Status422UnprocessableEntity, errors);

        public static IActionResult JsonFromSqlException(this Controller controller, SqlException ex, string entityName, string? fallbackMessage = null)
        {
            var msg = ex.Message ?? string.Empty;
            if (ex.Number == 547 || msg.Contains("in use", StringComparison.OrdinalIgnoreCase) || msg.Contains("assigned to students", StringComparison.OrdinalIgnoreCase))
            {
                return controller.JsonAlertWarning(AlertMessages.InUse(entityName), StatusCodes.Status409Conflict);
            }
            if (ex.Number is 2601 or 2627 || msg.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                return controller.JsonAlertWarning(AlertMessages.Duplicate(entityName), StatusCodes.Status409Conflict);
            }
            if (ex.Number == 50000 && !string.IsNullOrWhiteSpace(msg) &&
                !msg.Contains("SELECT ", StringComparison.OrdinalIgnoreCase) &&
                !msg.Contains("UPDATE ", StringComparison.OrdinalIgnoreCase) &&
                !msg.Contains("DELETE ", StringComparison.OrdinalIgnoreCase))
            {
                return controller.JsonAlertWarning(msg, StatusCodes.Status409Conflict);
            }

            return controller.JsonAlertError(fallbackMessage ?? AlertMessages.Failed, StatusCodes.Status500InternalServerError);
        }

        public static void SetFlashAlert(this Controller controller, string status, string message, string? title = null)
        {
            controller.TempData[FlashTempDataKey] = JsonSerializer.Serialize(new FlashAlertModel
            {
                Status = status,
                Message = message,
                Title = title
            });
        }

        public static bool IsAjaxOrJsonRequest(HttpRequest request)
        {
            if (request == null) return false;
            var xrw = request.Headers["X-Requested-With"].ToString();
            var accept = request.Headers["Accept"].ToString();
            var contentType = request.ContentType ?? string.Empty;
            var path = request.Path.Value ?? string.Empty;

            return string.Equals(xrw, "XMLHttpRequest", StringComparison.OrdinalIgnoreCase)
                || accept.Contains("application/json", StringComparison.OrdinalIgnoreCase)
                || contentType.Contains("application/json", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/Master/", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/Dropdown/", StringComparison.OrdinalIgnoreCase);
        }
    }

    public class GlobalApiExceptionMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<GlobalApiExceptionMiddleware> _logger;

        public GlobalApiExceptionMiddleware(RequestDelegate next, ILogger<GlobalApiExceptionMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled exception while processing {Method} {Path}",
                    context.Request.Method, context.Request.Path);

                if (context.Response.HasStarted)
                    throw;

                if (ControllerAlertExtensions.IsAjaxOrJsonRequest(context.Request))
                {
                    context.Response.Clear();
                    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                    context.Response.ContentType = "application/json; charset=utf-8";
                    var payload = JsonSerializer.Serialize(ApiAlertResponse.Fail(AlertMessages.Failed));
                    await context.Response.WriteAsync(payload);
                    return;
                }

                throw;
            }
        }
    }

    public static class AlertMiddlewareExtensions
    {
        public static IApplicationBuilder UseGlobalApiAlerts(this IApplicationBuilder app)
            => app.UseMiddleware<GlobalApiExceptionMiddleware>();
    }
}
