//using Microsoft.Extensions.Logging;
//using Microsoft.Extensions.Options;
//using System;
//using System.Collections.Generic;
//using System.Linq;
//using System.Net.Http;
//using System.Text;
//using System.Text.Json;
//using System.Threading.Tasks;
//using IMS.Helpers.Options;
//using IMS.Models.Auth;
//using IMS.Models.Common;
//using IMS.Services.Interfaces;

//namespace IMS.Services
//{
//    public class UserApiService : IUserApiService
//    {
//        private readonly IHttpClientFactory _httpClientFactory;
//        private readonly ILogger<UserApiService> _logger;
//        private readonly UserApiSettings _userApiSettings;
//        public UserApiService(IHttpClientFactory httpClientFactory, IOptions<ApiOptions> apiOptions, ILogger<UserApiService> logger)
//        {
//            _httpClientFactory = httpClientFactory;
//            _userApiSettings = apiOptions.Value.UserApi;
//            _logger = logger;
//        }

//        public async Task<UserProfileModel> GetMyProfileAsync(string accessToken)
//        {
//            if (string.IsNullOrEmpty(accessToken))
//            {
//                _logger.LogWarning("Cannot fetch profile — access token is missing");
//                return null;
//            }
//            var url = $"{_userApiSettings.BaseUrl}{_userApiSettings.Endpoints.MyProfile}";
//            try
//            {
//                var httpClient = _httpClientFactory.CreateClient();
//                httpClient.DefaultRequestHeaders.Authorization =new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

//                var response = await httpClient.GetAsync(url);
//                var body = await response.Content.ReadAsStringAsync();

//                if (!response.IsSuccessStatusCode)
//                {
//                    _logger.LogWarning("my-profile API returned {StatusCode}: {Body}", response.StatusCode, body);
//                    return null;
//                }

//                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
//                var parsed = JsonSerializer.Deserialize<ApiResponseModel<UserProfileModel>>(body, options);

//                if (parsed?.Status != "success" || parsed.Data == null)
//                {
//                    _logger.LogWarning("my-profile API returned non-success status: {Status}", parsed?.Status);
//                    return null;
//                }

//                return parsed.Data;
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(ex, "Error calling my-profile API");
//                return null;
//            }
//        }
//    }
//}

using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using IMS.Helpers.Options;
using IMS.Models.Auth;
using IMS.Models.Common;
using IMS.Services.Interfaces;
using IMS.Models.TenantUser;

namespace IMS.Services
{
    public class UserApiService : IUserApiService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<UserApiService> _logger;
        private readonly UserApiSettings _userApiSettings;
        private readonly IMemoryCache? _cache;
        private static readonly TimeSpan ApiCacheTtl = TimeSpan.FromMinutes(3);
        private static readonly ConcurrentDictionary<string, CancellationTokenSource> TenantResetTokens = new();

        // camelCase so outgoing JSON matches the API's expected body shape
        // (email, firstName, customRoleId, ... not Email, FirstName, ...)
        private static readonly JsonSerializerOptions SerializeOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private static readonly JsonSerializerOptions DeserializeOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        public UserApiService(
            IHttpClientFactory httpClientFactory,
            IOptions<ApiOptions> apiOptions,
            ILogger<UserApiService> logger,
            IMemoryCache? cache = null)
        {
            _httpClientFactory = httpClientFactory;
            _userApiSettings = apiOptions.Value.UserApi;
            _logger = logger;
            _cache = cache;
        }

        public async Task<UserProfileModel> GetMyProfileAsync(string accessToken)
        {
            if (string.IsNullOrEmpty(accessToken))
            {
                _logger.LogWarning("Cannot fetch profile — access token is missing");
                return null;
            }

            var url = $"{_userApiSettings.BaseUrl}{_userApiSettings.Endpoints.MyProfile}";
            try
            {
                var httpClient = CreateAuthorizedClient(accessToken);
                var response = await httpClient.GetAsync(url);
                var body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("my-profile API returned {StatusCode}: {Body}", response.StatusCode, body);
                    return null;
                }

                var parsed = JsonSerializer.Deserialize<ApiResponseModel<UserProfileModel>>(body, DeserializeOptions);
                if (parsed?.Status != "success" || parsed.Data == null)
                {
                    _logger.LogWarning("my-profile API returned non-success status: {Status}", parsed?.Status);
                    return null;
                }

                return parsed.Data;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling my-profile API");
                return null;
            }
        }

        // ------------------------------------------------------------------
        // Tenant user (Teacher) management
        // ------------------------------------------------------------------

        public async Task<PagedResult<TenantUserModel>> GetTenantUsersAsync(int page, int limit, string accessToken)
        {
            if (string.IsNullOrEmpty(accessToken))
            {
                _logger.LogWarning("Cannot list tenant users — access token is missing");
                return new PagedResult<TenantUserModel>();
            }

            var tenantScope = ExtractTenantScope(accessToken);
            var cacheKey = $"ims:userapi:users:{tenantScope}:{page}:{limit}";
            if (_cache != null && _cache.TryGetValue(cacheKey, out PagedResult<TenantUserModel>? cached) && cached != null)
            {
                return cached;
            }

            var url = $"{_userApiSettings.BaseUrl}{_userApiSettings.Endpoints.TenantUsers}?page={page}&limit={limit}";
            try
            {
                var httpClient = CreateAuthorizedClient(accessToken);
                var response = await httpClient.GetAsync(url);
                var body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("users/tenant list API returned {StatusCode}: {Body}", response.StatusCode, body);
                    return new PagedResult<TenantUserModel>();
                }

                var parsed = JsonSerializer.Deserialize<ApiResponseModel<PagedResult<TenantUserModel>>>(body, DeserializeOptions);
                var result = parsed?.Data ?? new PagedResult<TenantUserModel>();

                if (_cache != null && response.IsSuccessStatusCode)
                {
                    _cache.Set(cacheKey, result, CreateTenantCacheOptions(tenantScope));
                    if (result.Docs != null)
                    {
                        foreach (var user in result.Docs)
                        {
                            if (!string.IsNullOrEmpty(user?.Id))
                            {
                                _cache.Set($"ims:userapi:user:{tenantScope}:{user.Id}", user, CreateTenantCacheOptions(tenantScope));
                            }
                        }
                    }
                }

                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling users/tenant list API");
                return new PagedResult<TenantUserModel>();
            }
        }

        public async Task<TenantUserModel> GetTenantUserByIdAsync(string id, string accessToken)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(accessToken))
                return null;

            var tenantScope = ExtractTenantScope(accessToken);
            var cacheKey = $"ims:userapi:user:{tenantScope}:{id}";
            if (_cache != null && _cache.TryGetValue(cacheKey, out TenantUserModel? cached) && cached != null)
            {
                return cached;
            }

            var path = _userApiSettings.Endpoints.TenantUserById.Replace("{id}", id);
            var url = $"{_userApiSettings.BaseUrl}{path}";
            try
            {
                var httpClient = CreateAuthorizedClient(accessToken);
                var response = await httpClient.GetAsync(url);
                var body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("users/tenant/{Id} GET returned {StatusCode}: {Body}", id, response.StatusCode, body);
                    return null;
                }

                var parsed = JsonSerializer.Deserialize<ApiResponseModel<TenantUserModel>>(body, DeserializeOptions);
                if (_cache != null && parsed?.Data != null)
                {
                    _cache.Set(cacheKey, parsed.Data, CreateTenantCacheOptions(tenantScope));
                }

                return parsed?.Data;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling users/tenant/{Id} GET", id);
                return null;
            }
        }

        public async Task<ApiResult<TenantUserModel>> CreateTenantUserAsync(CreateTenantUserRequest request, string accessToken)
        {
            if (request == null || string.IsNullOrEmpty(accessToken))
                return ApiResult<TenantUserModel>.Fail("Invalid request.");

            var url = $"{_userApiSettings.BaseUrl}{_userApiSettings.Endpoints.TenantUsers}";
            try
            {
                var httpClient = CreateAuthorizedClient(accessToken);
                var json = JsonSerializer.Serialize(request, SerializeOptions);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await httpClient.PostAsync(url, content);
                var body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("users/tenant POST returned {StatusCode}: {Body}", response.StatusCode, body);
                    return ApiResult<TenantUserModel>.Fail(ExtractFriendlyErrorMessage(body, response.StatusCode));
                }

                var parsed = JsonSerializer.Deserialize<ApiResponseModel<TenantUserModel>>(body, DeserializeOptions);
                InvalidateTenantCache(ExtractTenantScope(accessToken));
                return ApiResult<TenantUserModel>.Ok(parsed?.Data);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling users/tenant POST");
                return ApiResult<TenantUserModel>.Fail("Could not reach the account service. Please try again.");
            }
        }

        public async Task<ApiResult<TenantUserModel>> UpdateTenantUserAsync(string id, UpdateTenantUserRequest request, string accessToken)
        {
            if (string.IsNullOrEmpty(id) || request == null || string.IsNullOrEmpty(accessToken))
                return ApiResult<TenantUserModel>.Fail("Invalid request.");

            var path = _userApiSettings.Endpoints.TenantUserById.Replace("{id}", id);
            var url = $"{_userApiSettings.BaseUrl}{path}";
            try
            {
                var httpClient = CreateAuthorizedClient(accessToken);
                var json = JsonSerializer.Serialize(request, SerializeOptions);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var httpRequest = new HttpRequestMessage(new HttpMethod("PATCH"), url) { Content = content };
                var response = await httpClient.SendAsync(httpRequest);
                var body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("users/tenant/{Id} PATCH returned {StatusCode}: {Body}", id, response.StatusCode, body);
                    return ApiResult<TenantUserModel>.Fail(ExtractFriendlyErrorMessage(body, response.StatusCode));
                }

                var parsed = JsonSerializer.Deserialize<ApiResponseModel<TenantUserModel>>(body, DeserializeOptions);
                InvalidateTenantCache(ExtractTenantScope(accessToken));
                return ApiResult<TenantUserModel>.Ok(parsed?.Data);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling users/tenant/{Id} PATCH", id);
                return ApiResult<TenantUserModel>.Fail("Could not reach the account service. Please try again.");
            }
        }
        public async Task<bool> DeleteTenantUserAsync(string id, string accessToken)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(accessToken))
                return false;

            var path = _userApiSettings.Endpoints.TenantUserById.Replace("{id}", id);
            var url = $"{_userApiSettings.BaseUrl}{path}";
            try
            {
                var httpClient = CreateAuthorizedClient(accessToken);
                var response = await httpClient.DeleteAsync(url);
                var body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("users/tenant/{Id} DELETE returned {StatusCode}: {Body}", id, response.StatusCode, body);
                    return false;
                }

                InvalidateTenantCache(ExtractTenantScope(accessToken));
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling users/tenant/{Id} DELETE", id);
                return false;
            }
        }
        public async Task<ApiResult<UserProfileModel>> UpdateMyProfileAsync(string userId, UpdateMyProfileRequest request, string accessToken)
        {
            if (string.IsNullOrEmpty(userId) || request == null || string.IsNullOrEmpty(accessToken))
                return ApiResult<UserProfileModel>.Fail("Invalid request.");

            var path = _userApiSettings.Endpoints.UpdateMyProfile.Replace("{id}", userId);
            var url = $"{_userApiSettings.BaseUrl}{path}";
            try
            {
                var httpClient = CreateAuthorizedClient(accessToken);
                var json = JsonSerializer.Serialize(request, SerializeOptions);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await httpClient.PutAsync(url, content);
                var body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("users/{Id}/profile PUT returned {StatusCode}: {Body}", userId, response.StatusCode, body);
                    return ApiResult<UserProfileModel>.Fail(ExtractFriendlyErrorMessage(body, response.StatusCode));
                }

                var parsed = JsonSerializer.Deserialize<ApiResponseModel<UserProfileModel>>(body, DeserializeOptions);
                return ApiResult<UserProfileModel>.Ok(parsed?.Data);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling users/{Id}/profile PUT", userId);
                return ApiResult<UserProfileModel>.Fail("Could not reach the account service. Please try again.");
            }
        }
        private HttpClient CreateAuthorizedClient(string accessToken)
        {
            var httpClient = _httpClientFactory.CreateClient();
            httpClient.Timeout = TimeSpan.FromSeconds(10);
            httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            return httpClient;
        }

        private static MemoryCacheEntryOptions CreateTenantCacheOptions(string tenantScope)
        {
            var cts = TenantResetTokens.GetOrAdd(tenantScope, _ => new CancellationTokenSource());
            return new MemoryCacheEntryOptions()
                .SetAbsoluteExpiration(ApiCacheTtl)
                .AddExpirationToken(new CancellationChangeToken(cts.Token));
        }

        private static void InvalidateTenantCache(string tenantScope)
        {
            if (TenantResetTokens.TryRemove(tenantScope, out var oldCts))
            {
                try { oldCts.Cancel(); oldCts.Dispose(); } catch { }
            }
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
        private static string ExtractFriendlyErrorMessage(string body, System.Net.HttpStatusCode statusCode)
        {
            string rawMessage = null;
            try
            {
                var parsed = JsonSerializer.Deserialize<ApiResponseModel<object>>(body, DeserializeOptions);
                rawMessage = parsed?.Message;
            }
            catch (JsonException)
            {
                // body wasn't valid JSON — fall through to a generic message below
            }

            var looksLikeConflict = statusCode == System.Net.HttpStatusCode.Conflict
                || (rawMessage?.IndexOf("409", StringComparison.OrdinalIgnoreCase) >= 0)
                || (rawMessage?.IndexOf("conflict", StringComparison.OrdinalIgnoreCase) >= 0);

            if (looksLikeConflict)
                return "This email address is already registered. Please use a different email.";

            return string.IsNullOrWhiteSpace(rawMessage)
                ? "The account service rejected this request. Please check the details and try again."
                : rawMessage;
        }

    }
}