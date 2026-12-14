using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Models.Common;
using IMS.Services.Interfaces;
using Microsoft.Extensions.Caching.Memory;

namespace IMS.Services
{
    public class TenantWebsiteService : ITenantWebsiteService
    {
        private readonly ITenantWebsiteDAL _dal;
        private readonly IMemoryCache _cache;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

        public TenantWebsiteService(ITenantWebsiteDAL dal, IMemoryCache cache)
        {
            _dal = dal;
            _cache = cache;
        }

        public async Task<TenantWebsiteSettingsModel> GetByTenantIdAsync(Guid tenantId)
        {
            var key = GetSettingsCacheKey(tenantId);
            if (_cache.TryGetValue(key, out TenantWebsiteSettingsModel? cached) && cached != null)
            {
                return cached;
            }

            var model = await _dal.GetByTenantIdAsync(tenantId);
            _cache.Set(key, model, CacheDuration);
            return model;
        }

        public async Task<PublicWebsiteHomeViewModel> GetPublicHomeDataAsync(Guid tenantId)
        {
            var key = GetHomeCacheKey(tenantId);
            if (_cache.TryGetValue(key, out PublicWebsiteHomeViewModel? cached) && cached != null)
            {
                return cached;
            }

            var vm = await _dal.GetPublicHomeDataAsync(tenantId);
            _cache.Set(key, vm, TimeSpan.FromMinutes(2));
            _cache.Set(GetSettingsCacheKey(tenantId), vm.Settings, CacheDuration);
            return vm;
        }

        public async Task<PublicWebsiteHomeViewModel> GetPublicNoticesAsync(Guid tenantId)
        {
            return await _dal.GetPublicNoticesAsync(tenantId);
        }

        public async Task<PublicWebsiteAcademicsViewModel> GetPublicAcademicsAsync(Guid tenantId)
        {
            return await _dal.GetPublicAcademicsAsync(tenantId);
        }

        public async Task<(bool Success, string Message)> SaveAsync(TenantWebsiteSettingsModel model)
        {
            if (model == null || model.TWS_TenantId == Guid.Empty)
                return (false, "Invalid tenant identifier.");

            if (string.IsNullOrWhiteSpace(model.TWS_SchoolName))
                return (false, "School name is required.");

            model.TWS_SchoolName = model.TWS_SchoolName.Trim();
            model.TWS_ShortName = model.TWS_ShortName?.Trim();
            model.TWS_Tagline = model.TWS_Tagline?.Trim();

            var cleanGallery = new List<WebsiteGalleryItem>();
            if (model.GalleryItems != null)
            {
                foreach (var g in model.GalleryItems)
                {
                    if (!string.IsNullOrWhiteSpace(g?.ImageUrl))
                    {
                        cleanGallery.Add(new WebsiteGalleryItem
                        {
                            Title = string.IsNullOrWhiteSpace(g.Title) ? "Campus" : g.Title.Trim(),
                            Category = string.IsNullOrWhiteSpace(g.Category) ? "Campus" : g.Category.Trim(),
                            ImageUrl = g.ImageUrl.Trim()
                        });
                    }
                }
            }
            model.TWS_GalleryJson = JsonSerializer.Serialize(cleanGallery);

            var ok = await _dal.UpsertAsync(model);
            if (!ok) return (false, "Failed to save website settings.");

            _cache.Remove(GetSettingsCacheKey(model.TWS_TenantId));
            _cache.Remove(GetHomeCacheKey(model.TWS_TenantId));
            return (true, "School website settings updated successfully.");
        }

        private static string GetSettingsCacheKey(Guid tenantId) => $"tws_settings_{tenantId:N}";
        private static string GetHomeCacheKey(Guid tenantId) => $"tws_home_{tenantId:N}";
    }
}
