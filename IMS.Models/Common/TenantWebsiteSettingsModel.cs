using System;
using System.Collections.Generic;

namespace IMS.Models.Common
{
    public class TenantWebsiteSettingsModel
    {
        public Guid TWS_Id { get; set; }
        public Guid TWS_TenantId { get; set; }

        // Branding & Hero
        public string TWS_SchoolName { get; set; } = string.Empty;
        public string? TWS_ShortName { get; set; }
        public string? TWS_Tagline { get; set; }
        public string? TWS_LogoUrl { get; set; }
        public string? TWS_HeroBadge { get; set; }
        public string? TWS_HeroTitle { get; set; }
        public string? TWS_HeroSubtitle { get; set; }
        public string? TWS_HeroImageUrl { get; set; }

        // About & Key Stats
        public string? TWS_AboutLabel { get; set; }
        public string? TWS_AboutTitle { get; set; }
        public string? TWS_AboutDescription { get; set; }

        public string? TWS_Stat1Value { get; set; }
        public string? TWS_Stat1Label { get; set; }
        public string? TWS_Stat2Value { get; set; }
        public string? TWS_Stat2Label { get; set; }
        public string? TWS_Stat3Value { get; set; }
        public string? TWS_Stat3Label { get; set; }
        public string? TWS_Stat4Value { get; set; }
        public string? TWS_Stat4Label { get; set; }

        // Location & Contacts
        public string? TWS_Address { get; set; }
        public string? TWS_CityStatePin { get; set; }
        public string? TWS_OfficeHours { get; set; }
        public string? TWS_PrimaryPhone { get; set; }
        public string? TWS_SecondaryPhone { get; set; }
        public string? TWS_PrimaryEmail { get; set; }
        public string? TWS_AdmissionsEmail { get; set; }
        public string? TWS_MapEmbedUrl { get; set; }
        public string? TWS_MapLocationLabel { get; set; }

        // Social Links & Campus Tour Video
        public string? TWS_FacebookUrl { get; set; }
        public string? TWS_InstagramUrl { get; set; }
        public string? TWS_YoutubeUrl { get; set; }
        public string? TWS_LinkedInUrl { get; set; }
        public string? TWS_CampusVideoUrl { get; set; }
        public bool TWS_ShowCampusVideo { get; set; }

        // Gallery & Call to Action
        public string? TWS_GalleryJson { get; set; }
        public string? TWS_CtaTitle { get; set; }
        public string? TWS_CtaSubtitle { get; set; }
        public bool TWS_IsActive { get; set; } = true;
        public DateTime? TWS_UpdatedAt { get; set; }

        public List<WebsiteGalleryItem> GalleryItems { get; set; } = new();
    }

    public class WebsiteGalleryItem
    {
        public string Title { get; set; } = string.Empty;
        public string Category { get; set; } = "Campus";
        public string ImageUrl { get; set; } = string.Empty;
    }

    public class PublicNoticeItem
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public string? Category { get; set; }
        public DateTime? PublishedAt { get; set; }
    }

    public class PublicWebsiteHomeViewModel
    {
        public TenantWebsiteSettingsModel Settings { get; set; } = new();
        public List<PublicNoticeItem> Notices { get; set; } = new();
    }

    public class PublicCourseItem
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Code { get; set; }
        public string? Description { get; set; }
    }

    public class PublicSubjectItem
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Code { get; set; }
        public string? Description { get; set; }
    }

    public class PublicWebsiteAcademicsViewModel
    {
        public TenantWebsiteSettingsModel Settings { get; set; } = new();
        public string AcademicYearName { get; set; } = "Current Session";
        public List<PublicCourseItem> Courses { get; set; } = new();
        public List<PublicSubjectItem> Subjects { get; set; } = new();
    }
}
