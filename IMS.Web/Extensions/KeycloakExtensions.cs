using IMS.Services.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;


namespace IMS.Web.Extensions
{
    public static class KeycloakExtensions
    {
        public static IServiceCollection AddKeycloakAuth(this IServiceCollection services, IConfiguration config)
        {
            var keycloak = config.GetSection("Keycloak");

            services.AddAuthentication(options =>
            {
                options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
            })
            .AddCookie(options =>
            {
                options.AccessDeniedPath = "/Home/AccessDenied";
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = true;
                options.Events = new CookieAuthenticationEvents
                {
                    OnValidatePrincipal = async context => await TryRefreshTokenAsync(context, keycloak),
                    OnRedirectToLogin = async context =>
                    {
                        if (ControllerAlertExtensions.IsAjaxOrJsonRequest(context.Request))
                        {
                            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                            context.Response.ContentType = "application/json; charset=utf-8";
                            await context.Response.WriteAsync(JsonSerializer.Serialize(
                                IMS.Models.Common.ApiAlertResponse.Fail(IMS.Models.Common.AlertMessages.SessionExpired)));
                            return;
                        }
                        context.Response.Redirect(context.RedirectUri);
                    },
                    OnRedirectToAccessDenied = async context =>
                    {
                        if (ControllerAlertExtensions.IsAjaxOrJsonRequest(context.Request))
                        {
                            context.Response.StatusCode = StatusCodes.Status403Forbidden;
                            context.Response.ContentType = "application/json; charset=utf-8";
                            await context.Response.WriteAsync(JsonSerializer.Serialize(
                                IMS.Models.Common.ApiAlertResponse.Warn(IMS.Models.Common.AlertMessages.Forbidden)));
                            return;
                        }
                        context.Response.Redirect(context.RedirectUri);
                    }
                };
            })
            .AddOpenIdConnect(options =>
            {
                options.Authority = keycloak["Authority"];
                options.ClientId = keycloak["ClientId"];
                options.ClientSecret = keycloak["ClientSecret"];
                options.MapInboundClaims = false;

                options.ResponseType = "code";
                options.SaveTokens = true;
                options.UseTokenLifetime = false;
                options.RequireHttpsMetadata = false;

                //  LOGIN CALLBACK
                options.CallbackPath = "/signin-oidc";

                //  LOGOUT CALLBACK 
                options.SignedOutCallbackPath = "/signout-oidc";

                options.GetClaimsFromUserInfoEndpoint = true;

                options.Scope.Clear();
                options.Scope.Add("openid");
                options.Scope.Add("profile");
                options.Scope.Add("email");
                options.Scope.Add("roles");

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    NameClaimType = "preferred_username",
                    RoleClaimType = "roles"
                };

                options.Events = new OpenIdConnectEvents
                {
                    // STORE USER + ROLES IN REDIS (and verify tenant match)
                    OnTokenValidated = async context =>
                    {
                        var sessionService = context.HttpContext.RequestServices.GetRequiredService<IUserSessionService>();
                        var accessToken = context.TokenEndpointResponse?.AccessToken;
                        await sessionService.StoreUserSessionAsync(context.Principal, accessToken);

                        if (context.Principal?.HasClaim("tenant_mismatch", "true") == true)
                        {
                            context.Response.Redirect("/Home/AccessDenied?reason=tenant_mismatch");
                            context.HandleResponse();
                            return;
                        }
                    },

                    // FIXED LOGOUT 
                    OnRedirectToIdentityProviderForSignOut = async context =>
                    {
                        var request = context.HttpContext.Request;
                        var idToken = await context.HttpContext.GetTokenAsync("id_token");
                        if (string.IsNullOrEmpty(idToken))
                        {
                            idToken = context.Properties?.GetTokenValue("id_token");
                        }

                        var postLogoutUri = $"{request.Scheme}://{request.Host}/Home/Index";

                        var logoutUrl =
                            $"{context.Options.Authority}/protocol/openid-connect/logout" +
                            $"?client_id={context.Options.ClientId}" +
                            $"&post_logout_redirect_uri={Uri.EscapeDataString(postLogoutUri)}";

                        // Only add id_token_hint if available
                        if (!string.IsNullOrEmpty(idToken))
                        {
                            logoutUrl += $"&id_token_hint={idToken}";
                        }
                        // FORCE Keycloak logout
                        context.Response.Redirect(logoutUrl);
                        context.HandleResponse();
                    }
                };
            })
            .AddCookie("StudentPortalAuth", options =>
            {
                options.LoginPath = "/Student/Login";
                options.LogoutPath = "/StudentPortal/Auth/LogoutGet";
                options.AccessDeniedPath = "/StudentPortal/Auth/AccessDenied";
                options.Cookie.Name = "IMS.StudentPortalAuth";
                options.ExpireTimeSpan = TimeSpan.FromDays(7);
                options.SlidingExpiration = true;
            })
            .AddCookie("PortalAuth", options =>
            {
                options.LoginPath = "/Student/Login";
                options.LogoutPath = "/StudentPortal/Auth/LogoutGet";
                options.AccessDeniedPath = "/StudentPortal/Auth/AccessDenied";
                options.Cookie.Name = "IMS.StudentPortalAuth";
                options.ExpireTimeSpan = TimeSpan.FromDays(7);
                options.SlidingExpiration = true;
            });

            services.AddAuthorization();
            return services;
        }
        private static readonly SemaphoreSlim[] RefreshLocks =
            Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

        private sealed record CachedRefreshedTokens(string AccessToken, string RefreshToken, string ExpiresAt);

        private static async Task TryRefreshTokenAsync(CookieValidatePrincipalContext context, IConfigurationSection keycloak)
        {
            var expiresAtValue = context.Properties.GetTokenValue("expires_at");
            if (string.IsNullOrEmpty(expiresAtValue)) return;

            if (!DateTimeOffset.TryParse(expiresAtValue, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expiresAt))
                return;

            // Refresh a little early (60s buffer) rather than racing the exact expiry moment.
            if (expiresAt > DateTimeOffset.UtcNow.AddSeconds(60)) return;

            var refreshToken = context.Properties.GetTokenValue("refresh_token");
            if (string.IsNullOrEmpty(refreshToken))
            {
                context.RejectPrincipal();
                context.HttpContext.Response.Cookies.Delete(CookieAuthenticationDefaults.AuthenticationScheme);
                return;
            }

            var services = context.HttpContext.RequestServices;
            var cache = services.GetService<IMemoryCache>();
            var logger = services.GetService<ILoggerFactory>()?.CreateLogger("IMS.Web.KeycloakTokenRefresh");

            var tokenHashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken));
            var cacheKey = "oidc_refresh_" + Convert.ToHexString(tokenHashBytes);
            var lockObj = RefreshLocks[tokenHashBytes[0] & 63];

            await lockObj.WaitAsync();
            try
            {
                // Deduplicate concurrent requests arriving with the same pre-refresh cookie
                if (cache != null && cache.TryGetValue(cacheKey, out CachedRefreshedTokens? cached) && cached != null)
                {
                    context.Properties.UpdateTokenValue("access_token", cached.AccessToken);
                    context.Properties.UpdateTokenValue("refresh_token", cached.RefreshToken);
                    context.Properties.UpdateTokenValue("expires_at", cached.ExpiresAt);
                    context.ShouldRenew = true;
                    return;
                }

                var httpClientFactory = services.GetRequiredService<IHttpClientFactory>();
                var client = httpClientFactory.CreateClient();
                var tokenEndpoint = $"{keycloak["Authority"]}/protocol/openid-connect/token";

                HttpResponseMessage response;
                try
                {
                    response = await client.PostAsync(tokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["grant_type"] = "refresh_token",
                        ["client_id"] = keycloak["ClientId"] ?? string.Empty,
                        ["client_secret"] = keycloak["ClientSecret"] ?? string.Empty,
                        ["refresh_token"] = refreshToken
                    }));
                }
                catch (Exception ex)
                {
                    // Network/Keycloak unreachable - don't kill the session over a transient
                    // blip; let the request proceed with the (possibly stale) existing token.
                    logger?.LogWarning(ex, "Keycloak token refresh network error — keeping existing session");
                    return;
                }

                if (!response.IsSuccessStatusCode)
                {
                    var errorBody = await response.Content.ReadAsStringAsync();
                    logger?.LogWarning(
                        "Keycloak token refresh rejected with {StatusCode}: {Body}",
                        (int)response.StatusCode,
                        errorBody);

                    // Refresh token itself is expired/revoked - force a real re-login.
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    return;
                }

                var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
                var newAccessToken = payload.TryGetProperty("access_token", out var atProp)
                    ? atProp.GetString()
                    : null;
                if (string.IsNullOrEmpty(newAccessToken))
                {
                    logger?.LogWarning("Keycloak token refresh response missing access_token");
                    return;
                }

                var newRefreshToken = payload.TryGetProperty("refresh_token", out var rtProp) && !string.IsNullOrEmpty(rtProp.GetString())
                    ? rtProp.GetString()!
                    : refreshToken;
                var expiresIn = payload.TryGetProperty("expires_in", out var expProp) && expProp.TryGetInt32(out var expSec)
                    ? expSec
                    : 300;
                var newExpiresAt = DateTimeOffset.UtcNow.AddSeconds(expiresIn).ToString("o", CultureInfo.InvariantCulture);

                cache?.Set(cacheKey, new CachedRefreshedTokens(newAccessToken, newRefreshToken, newExpiresAt), TimeSpan.FromSeconds(60));

                context.Properties.UpdateTokenValue("access_token", newAccessToken);
                context.Properties.UpdateTokenValue("refresh_token", newRefreshToken);
                context.Properties.UpdateTokenValue("expires_at", newExpiresAt);

                context.ShouldRenew = true; // re-issues the cookie with the updated tokens
            }
            finally
            {
                lockObj.Release();
            }
        }
    }
}