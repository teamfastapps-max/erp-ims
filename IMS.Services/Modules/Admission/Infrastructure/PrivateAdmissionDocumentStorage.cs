using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace IMS.Services.Modules.Admission.Infrastructure
{
    public interface IPrivateAdmissionDocumentStorage
    {
        Task<(bool Ok, string Message, string? StoredRelativePath, string? SafeFileName)> SaveAsync(
            Guid tenantId, Guid applicationId, string docTypeCode, IFormFile file);
        string? ResolvePhysicalPath(string? storedRelativePath);
        string CreateApplicationDocUrl(Guid tenantId, Guid applicationId, string docTypeCode, TimeSpan? ttl = null);
        bool TryValidateAppDocToken(string? token, out Guid tenantId, out Guid applicationId, out string docTypeCode);
        void DeletePhysicalFileIfExists(string? storedRelativePath);
    }

    /// <summary>
    /// Stores applicant documents outside wwwroot under App_Data/admissions with strict
    /// extension/size/magic-header validation and HMAC-SHA256 expiring download links.
    /// </summary>
    public class PrivateAdmissionDocumentStorage : IPrivateAdmissionDocumentStorage
    {
        private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".png", ".jpg", ".jpeg", ".webp"
        };

        private const long MaxFileSizeBytes = 5 * 1024 * 1024;
        private readonly string _baseRoot;
        private readonly byte[] _hmacSecret;

        public PrivateAdmissionDocumentStorage(IConfiguration configuration, string? contentRootOverride = null)
        {
            var root = contentRootOverride
                ?? configuration["Admission:PrivateStorageRoot"]
                ?? Directory.GetCurrentDirectory();
            _baseRoot = Path.GetFullPath(Path.Combine(root, "App_Data", "admissions"));
            Directory.CreateDirectory(_baseRoot);

            var secretRaw = configuration["Admission:SignedUrlSecret"]
                ?? configuration["Jwt:Key"]
                ?? "IMS-Admission-CleanArch-Private-Doc-HMAC-Key-2026!";
            _hmacSecret = SHA256.HashData(Encoding.UTF8.GetBytes(secretRaw));
        }

        public async Task<(bool Ok, string Message, string? StoredRelativePath, string? SafeFileName)> SaveAsync(
            Guid tenantId, Guid applicationId, string docTypeCode, IFormFile file)
        {
            if (file == null || file.Length == 0)
                return (false, "Please select a non-empty file to upload.", null, null);

            if (file.Length > MaxFileSizeBytes)
                return (false, "File exceeds maximum allowed size of 5 MB.", null, null);

            var ext = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
            if (!AllowedExtensions.Contains(ext))
                return (false, "Invalid file type. Allowed formats: PDF, PNG, JPG, JPEG, WEBP.", null, null);

            var cleanType = Regex.Replace(docTypeCode ?? "Document", "[^A-Za-z0-9_-]", "");
            if (string.IsNullOrWhiteSpace(cleanType)) cleanType = "Document";

            var rawBaseName = Path.GetFileNameWithoutExtension(file.FileName ?? "file");
            var safeBaseName = Regex.Replace(rawBaseName, "[^A-Za-z0-9_.-]", "_");
            if (safeBaseName.Length > 60) safeBaseName = safeBaseName[..60];
            if (string.IsNullOrWhiteSpace(safeBaseName)) safeBaseName = "upload";

            var safeFileName = $"{cleanType}_{safeBaseName}{ext}";
            var relFolder = Path.Combine(tenantId.ToString("N"), applicationId.ToString("N"));
            var physicalFolder = Path.GetFullPath(Path.Combine(_baseRoot, relFolder));

            if (!physicalFolder.StartsWith(_baseRoot, StringComparison.OrdinalIgnoreCase))
                return (false, "Invalid storage path.", null, null);

            Directory.CreateDirectory(physicalFolder);

            var diskName = $"{cleanType}_{Guid.NewGuid():N}{ext}";
            var fullPath = Path.GetFullPath(Path.Combine(physicalFolder, diskName));
            if (!fullPath.StartsWith(physicalFolder, StringComparison.OrdinalIgnoreCase))
                return (false, "Invalid target filename.", null, null);

            await using (var src = file.OpenReadStream())
            {
                var header = new byte[Math.Min(16, (int)file.Length)];
                int read = await src.ReadAsync(header, 0, header.Length);
                if (!HasValidMagicHeader(ext, header, read))
                    return (false, "File content does not match the allowed image/PDF format.", null, null);

                src.Position = 0;
                await using var dst = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                await src.CopyToAsync(dst);
            }

            var relPath = Path.Combine(relFolder, diskName).Replace('\\', '/');
            return (true, "File uploaded securely.", relPath, safeFileName);
        }

        public string? ResolvePhysicalPath(string? storedRelativePath)
        {
            if (string.IsNullOrWhiteSpace(storedRelativePath)) return null;
            var normalized = storedRelativePath.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
            var candidate = Path.GetFullPath(Path.Combine(_baseRoot, normalized));
            if (!candidate.StartsWith(_baseRoot, StringComparison.OrdinalIgnoreCase))
                return null;
            return File.Exists(candidate) ? candidate : null;
        }

        public void DeletePhysicalFileIfExists(string? storedRelativePath)
        {
            var path = ResolvePhysicalPath(storedRelativePath);
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                try { File.Delete(path); } catch { }
            }
        }

        public string CreateApplicationDocUrl(Guid tenantId, Guid applicationId, string docTypeCode, TimeSpan? ttl = null)
        {
            long expires = DateTimeOffset.UtcNow.Add(ttl ?? TimeSpan.FromMinutes(30)).ToUnixTimeSeconds();
            string payload = $"{tenantId:N}|{applicationId:N}|{docTypeCode}|{expires}";
            string payloadB64 = Base64UrlEncode(Encoding.UTF8.GetBytes(payload));
            string sig = ComputeSig(payloadB64);
            return $"/Admissions/DownloadDocument?token={Uri.EscapeDataString($"{payloadB64}.{sig}")}";
        }

        public bool TryValidateAppDocToken(string? token, out Guid tenantId, out Guid applicationId, out string docTypeCode)
        {
            tenantId = Guid.Empty;
            applicationId = Guid.Empty;
            docTypeCode = string.Empty;
            if (string.IsNullOrWhiteSpace(token)) return false;

            var parts = token.Split('.');
            if (parts.Length != 2) return false;

            var expectedSig = ComputeSig(parts[0]);
            if (!CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(parts[1]),
                Encoding.ASCII.GetBytes(expectedSig)))
                return false;

            try
            {
                var raw = Encoding.UTF8.GetString(Base64UrlDecode(parts[0]));
                var fields = raw.Split('|');
                if (fields.Length != 4) return false;
                if (!Guid.TryParseExact(fields[0], "N", out tenantId)) return false;
                if (!Guid.TryParseExact(fields[1], "N", out applicationId)) return false;
                docTypeCode = fields[2];
                if (!long.TryParse(fields[3], out var exp)) return false;
                return DateTimeOffset.UtcNow.ToUnixTimeSeconds() <= exp;
            }
            catch
            {
                return false;
            }
        }

        private string ComputeSig(string payloadB64)
        {
            using var h = new HMACSHA256(_hmacSecret);
            return Base64UrlEncode(h.ComputeHash(Encoding.UTF8.GetBytes(payloadB64)));
        }

        private static string Base64UrlEncode(byte[] bytes)
            => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static byte[] Base64UrlDecode(string s)
        {
            string padded = s.Replace('-', '+').Replace('_', '/');
            switch (padded.Length % 4)
            {
                case 2: padded += "=="; break;
                case 3: padded += "="; break;
            }
            return Convert.FromBase64String(padded);
        }

        private static bool HasValidMagicHeader(string ext, byte[] buf, int len)
        {
            if (len < 4) return false;
            return ext switch
            {
                ".pdf" => buf[0] == 0x25 && buf[1] == 0x50 && buf[2] == 0x44 && buf[3] == 0x46,
                ".png" => buf[0] == 0x89 && buf[1] == 0x50 && buf[2] == 0x4E && buf[3] == 0x47,
                ".jpg" or ".jpeg" => buf[0] == 0xFF && buf[1] == 0xD8 && buf[2] == 0xFF,
                ".webp" => len >= 12 && buf[0] == 0x52 && buf[1] == 0x49 && buf[2] == 0x46 && buf[3] == 0x46,
                _ => false
            };
        }
    }
}
