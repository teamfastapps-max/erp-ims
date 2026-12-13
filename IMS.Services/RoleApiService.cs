using IMS.Helpers.Options;
using IMS.Models.Common;
using IMS.Models.TenantUser;
using IMS.Services.Interfaces;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace IMS.Services
{
    //public class RoleApiService : IRoleApiService
    //{
    //    private readonly IHttpClientFactory _httpClientFactory;
    //    private readonly SystemApiSettings _settings;
    //    private readonly ILogger<RoleApiService> _logger;

    //    public RoleApiService(IHttpClientFactory httpClientFactory,IOptions<ApiOptions> apiOptions,ILogger<RoleApiService> logger)
    //    {
    //        _httpClientFactory = httpClientFactory;
    //        _settings = apiOptions.Value.SystemApi;
    //        _logger = logger;
    //    }

    //    public async Task<List<string>> GetRolePermissionsAsync(string roleId, string accessToken)
    //    {
    //        if (string.IsNullOrEmpty(roleId) || string.IsNullOrEmpty(accessToken))
    //            return new List<string>();

    //        var path = _settings.Endpoints.RolePermissions.Replace("{roleId}", roleId);
    //        var url = $"{_settings.BaseUrl}{path}";

    //        try
    //        {
    //            var httpClient = _httpClientFactory.CreateClient();
    //            httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

    //            var response = await httpClient.GetAsync(url);
    //            var body = await response.Content.ReadAsStringAsync();

    //            if (!response.IsSuccessStatusCode)
    //            {
    //                _logger.LogWarning("GetRolePermissions failed for role {RoleId}: {Status} - {Body}", roleId, response.StatusCode, body);
    //                return new List<string>();
    //            }

    //            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
    //            var parsed = JsonSerializer.Deserialize<ApiResponseModel<List<string>>>(body, options);
    //            return parsed?.Data ?? new List<string>();
    //        }
    //        catch (Exception ex)
    //        {
    //            _logger.LogError(ex, "Error calling GetRolePermissions for role {RoleId}", roleId);
    //            return new List<string>();
    //        }
    //    }
    //}

    public class RoleApiService : IRoleApiService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly SystemApiSettings _systemApiSettings;
        private readonly UserApiSettings _userApiSettings;
        private readonly ILogger<RoleApiService> _logger;
        private readonly IMemoryCache? _cache;
        private static readonly TimeSpan RolesCacheTtl = TimeSpan.FromMinutes(5);

        private static readonly JsonSerializerOptions DeserializeOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        public RoleApiService(
            IHttpClientFactory httpClientFactory,
            IOptions<ApiOptions> apiOptions,
            ILogger<RoleApiService> logger,
            IMemoryCache? cache = null)
        {
            _httpClientFactory = httpClientFactory;
            _systemApiSettings = apiOptions.Value.SystemApi;
            _userApiSettings = apiOptions.Value.UserApi;
            _logger = logger;
            _cache = cache;
        }

        public async Task<List<string>> GetRolePermissionsAsync(string roleId, string accessToken)
        {
            if (string.IsNullOrEmpty(roleId) || string.IsNullOrEmpty(accessToken))
                return new List<string>();

            var path = _systemApiSettings.Endpoints.RolePermissions.Replace("{roleId}", roleId);
            var url = $"{_systemApiSettings.BaseUrl}{path}";
            try
            {
                var httpClient = CreateAuthorizedClient(accessToken);
                var response = await httpClient.GetAsync(url);
                var body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("GetRolePermissions failed for role {RoleId}: {Status} - {Body}", roleId, response.StatusCode, body);
                    return new List<string>();
                }

                var parsed = JsonSerializer.Deserialize<ApiResponseModel<List<string>>>(body, DeserializeOptions);
                return parsed?.Data ?? new List<string>();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling GetRolePermissions for role {RoleId}", roleId);
                return new List<string>();
            }
        }

        public async Task<List<TenantRoleModel>> GetTenantRolesAsync(string accessToken)
        {
            if (string.IsNullOrEmpty(accessToken))
            {
                _logger.LogWarning("Cannot fetch tenant roles — access token is missing");
                return new List<TenantRoleModel>();
            }

            var tenantScope = ExtractTenantScope(accessToken);
            var cacheKey = $"ims:roleapi:tenantroles:{tenantScope}";
            if (_cache != null && _cache.TryGetValue(cacheKey, out List<TenantRoleModel>? cached) && cached != null)
            {
                return cached;
            }

            var url = $"{_userApiSettings.BaseUrl}{_userApiSettings.Endpoints.TenantRoles}";
            try
            {
                var httpClient = CreateAuthorizedClient(accessToken);
                var response = await httpClient.GetAsync(url);
                var body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("roles/tenant GET returned {StatusCode}: {Body}", response.StatusCode, body);
                    return new List<TenantRoleModel>();
                }

                List<TenantRoleModel> roles = null;
                // NOTE: response shape for this endpoint was not confirmed against a real
                // sample. Tries { data: [...] } first, then falls back to { data: { docs: [...] } }.
                try
                {
                    var parsedList = JsonSerializer.Deserialize<ApiResponseModel<List<TenantRoleModel>>>(body, DeserializeOptions);
                    if (parsedList?.Data != null) roles = parsedList.Data;
                }
                catch (JsonException)
                {
                    // fall through to try the paged shape
                }

                if (roles == null)
                {
                    var parsedPaged = JsonSerializer.Deserialize<ApiResponseModel<PagedResult<TenantRoleModel>>>(body, DeserializeOptions);
                    roles = parsedPaged?.Data?.Docs ?? new List<TenantRoleModel>();
                }

                if (_cache != null && roles.Count > 0)
                {
                    _cache.Set(cacheKey, roles, RolesCacheTtl);
                }
                return roles;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling roles/tenant GET");
                return new List<TenantRoleModel>();
            }
        }

        private HttpClient CreateAuthorizedClient(string accessToken)
        {
            var httpClient = _httpClientFactory.CreateClient();
            httpClient.Timeout = TimeSpan.FromSeconds(10);
            httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            return httpClient;
        }

        private static string ExtractTenantScope(string accessToken)
        {
            try
            {
                var parts = accessToken.Split('.');
                if (parts.Length >= 2)
                {
                    var payload = parts[1].Replace('-', '+').Replace('_', '/');
                    switch (payload.Length % 4)
                    {
                        case 2: payload += "=="; break;
                        case 3: payload += "="; break;
                    }
                    var bytes = Convert.FromBase64String(payload);
                    using var doc = JsonDocument.Parse(bytes);
                    if (doc.RootElement.TryGetProperty("tenant_id", out var tid))
                    {
                        var val = tid.GetString();
                        if (!string.IsNullOrWhiteSpace(val)) return val;
                    }
                }
            }
            catch { }

            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(accessToken));
            return Convert.ToHexString(hash)[..16];
        }
    }

}
