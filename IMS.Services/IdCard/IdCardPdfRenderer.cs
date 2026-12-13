using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using IMS.Models.IdCard;
using QRCoder;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Processing;
using SkiaSharp;

namespace IMS.Services.IdCard
{
    public class IdCardRenderItem
    {
        public IdCardPersonRow Person { get; set; } = new();
        public IdCardPrintRecord Record { get; set; } = new();
    }

    public class IdCardPdfRenderer
    {
        private const float MmToPt = 72f / 25.4f;
        private const float A4WidthMm = 210f;
        private const float A4HeightMm = 297f;
        private const int PrintDpi = 300;
        private const int MaxUploadDimension = 4096;
        private const long MaxUploadBytes = 2 * 1024 * 1024;

        private readonly ConcurrentDictionary<string, SKTypeface> _typefaceCache = new(StringComparer.OrdinalIgnoreCase);

        public (byte[]? CleanBytes, string? Error) ValidateAndSanitizeImageUpload(Stream inputStream, string fileName, long length)
        {
            if (length <= 0 || length > MaxUploadBytes)
                return (null, "Image file size must be between 1 byte and 2 MB.");

            var ext = Path.GetExtension(fileName)?.ToLowerInvariant();
            if (ext is not (".png" or ".jpg" or ".jpeg" or ".webp"))
                return (null, "Only PNG, JPG, JPEG, or WEBP images are allowed.");

            try
            {
                using var ms = new MemoryStream();
                inputStream.CopyTo(ms);
                ms.Position = 0;

                var info = Image.Identify(ms);
                if (info == null)
                    return (null, "Uploaded file is not a valid image.");

                if (info.Width <= 0 || info.Height <= 0 || info.Width > MaxUploadDimension || info.Height > MaxUploadDimension)
                    return (null, $"Image dimensions must not exceed {MaxUploadDimension}x{MaxUploadDimension} pixels.");

                ms.Position = 0;
                using var image = Image.Load(ms);
                image.Mutate(x => x.AutoOrient());
                if (image.Width > 1800 || image.Height > 1800)
                {
                    image.Mutate(x => x.Resize(new ResizeOptions
                    {
                        Size = new Size(1800, 1800),
                        Mode = ResizeMode.Max
                    }));
                }

                // Re-encode to strip all EXIF/metadata payloads
                using var outMs = new MemoryStream();
                if (ext == ".png")
                    image.Save(outMs, new PngEncoder());
                else
                    image.Save(outMs, new JpegEncoder { Quality = 90 });

                return (outMs.ToArray(), null);
            }
            catch
            {
                return (null, "Invalid or corrupted image file.");
            }
        }

        public byte[] RenderSinglePdf(
            IReadOnlyList<IdCardRenderItem> items,
            IdCardTemplate template,
            IdCardSchoolProfile school,
            string sideMode,
            string paperLayout,
            bool includeCropMarks,
            decimal bleedMm,
            string verifyBaseUrl,
            string webRootPath)
        {
            using var ms = new MemoryStream();
            RenderToPdfStream(items, template, school, sideMode, paperLayout, includeCropMarks, bleedMm, verifyBaseUrl, webRootPath, ms);
            return ms.ToArray();
        }

        public string RenderBatchToStorage(
            Guid tenantId,
            Guid batchId,
            IReadOnlyList<IdCardRenderItem> items,
            IdCardTemplate template,
            IdCardSchoolProfile school,
            string sideMode,
            string paperLayout,
            bool includeCropMarks,
            decimal bleedMm,
            string verifyBaseUrl,
            string webRootPath,
            string privateStorageRoot,
            Action<int>? onChunkCompleted = null)
        {
            var tenantFolder = Path.Combine(privateStorageRoot, tenantId.ToString("N"));
            Directory.CreateDirectory(tenantFolder);

            const int chunkSize = 50;
            if (items.Count <= 100)
            {
                var relPath = Path.Combine(tenantId.ToString("N"), $"{batchId:N}.pdf");
                var fullPath = Path.Combine(privateStorageRoot, relPath);
                using (var fs = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    RenderToPdfStream(items, template, school, sideMode, paperLayout, includeCropMarks, bleedMm, verifyBaseUrl, webRootPath, fs);
                }
                onChunkCompleted?.Invoke(items.Count);
                return relPath;
            }
            else
            {
                var relPath = Path.Combine(tenantId.ToString("N"), $"{batchId:N}.zip");
                var fullPath = Path.Combine(privateStorageRoot, relPath);
                using (var fs = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: false))
                {
                    int processed = 0;
                    int part = 1;
                    for (int i = 0; i < items.Count; i += chunkSize)
                    {
                        var slice = items.Skip(i).Take(chunkSize).ToList();
                        var entry = zip.CreateEntry($"id-cards-part-{part:D3}.pdf", CompressionLevel.Fastest);
                        using var entryStream = entry.Open();
                        RenderToPdfStream(slice, template, school, sideMode, paperLayout, includeCropMarks, bleedMm, verifyBaseUrl, webRootPath, entryStream);
                        processed += slice.Count;
                        part++;
                        onChunkCompleted?.Invoke(processed);
                    }
                }
                return relPath;
            }
        }

        public void RenderToPdfStream(
            IReadOnlyList<IdCardRenderItem> items,
            IdCardTemplate template,
            IdCardSchoolProfile school,
            string sideMode,
            string paperLayout,
            bool includeCropMarks,
            decimal bleedMm,
            string verifyBaseUrl,
            string webRootPath,
            Stream outputStream)
        {
            if (items.Count == 0)
                throw new InvalidOperationException("Cannot render empty ID card batch.");

            var frontSpec = ParseSideSpec(template.ICT_FrontLayoutJson, true);
            var backSpec = ParseSideSpec(template.ICT_BackLayoutJson, false);

            var (cardWmm, cardHmm) = ResolveCardDimensionsMm(template);
            float bleedPt = Math.Max(0f, (float)bleedMm) * MmToPt;

            using var doc = SKDocument.CreatePdf(outputStream, new SKDocumentPdfMetadata
            {
                Title = $"{template.ICT_Name} - ID Cards",
                Creator = "IMS Bulk ID Card Engine",
                Producer = "SkiaSharp"
            });

            var logoImg = LoadSafeSkBitmap(template.ICT_LogoUrl ?? school.LogoUrl, webRootPath, 400, 400);
            var sigImg = LoadSafeSkBitmap(template.ICT_SignatureUrl ?? school.SignatureUrl, webRootPath, 400, 160);
            var frontBgImg = LoadSafeSkBitmap(template.ICT_FrontBgUrl, webRootPath, 1200, 1200);
            var backBgImg = LoadSafeSkBitmap(template.ICT_BackBgUrl, webRootPath, 1200, 1200);

            try
            {
                bool renderFront = sideMode is IdCardSides.Front or IdCardSides.Both;
                bool renderBack = sideMode is IdCardSides.Back or IdCardSides.Both;

                if (string.Equals(paperLayout, IdCardPaperLayouts.SingleCr80, StringComparison.OrdinalIgnoreCase))
                {
                    float pageW = cardWmm * MmToPt + bleedPt * 2f;
                    float pageH = cardHmm * MmToPt + bleedPt * 2f;
                    var cardW = cardWmm * MmToPt;
                    var cardH = cardHmm * MmToPt;
                    var trimRect = SKRect.Create(bleedPt, bleedPt, cardW, cardH);

                    foreach (var item in items)
                    {
                        if (renderFront)
                        {
                            using var page = doc.BeginPage(pageW, pageH);
                            DrawCardSide(page, trimRect, bleedPt, true, item, template, school, frontSpec, backSpec,
                                logoImg, sigImg, frontBgImg, backBgImg, verifyBaseUrl, webRootPath, includeCropMarks);
                            doc.EndPage();
                        }
                        if (renderBack)
                        {
                            using var page = doc.BeginPage(pageW, pageH);
                            DrawCardSide(page, trimRect, bleedPt, false, item, template, school, frontSpec, backSpec,
                                logoImg, sigImg, frontBgImg, backBgImg, verifyBaseUrl, webRootPath, includeCropMarks);
                            doc.EndPage();
                        }
                    }
                }
                else
                {
                    bool eightUp = string.Equals(paperLayout, IdCardPaperLayouts.A4EightUp, StringComparison.OrdinalIgnoreCase);
                    int cols = 2;
                    int rows = eightUp ? 4 : 5;
                    int perSheet = cols * rows;

                    float sheetW = A4WidthMm * MmToPt;
                    float sheetH = A4HeightMm * MmToPt;

                    float maxCellW = (A4WidthMm - 16f) / cols;
                    float maxCellH = (A4HeightMm - (eightUp ? 24f : 16f)) / rows;
                    float scale = Math.Min(1f, Math.Min(maxCellW / cardWmm, maxCellH / cardHmm));
                    float slotW = cardWmm * scale * MmToPt;
                    float slotH = cardHmm * scale * MmToPt;

                    float gutterX = (sheetW - cols * slotW) / (cols + 1);
                    float gutterY = (sheetH - rows * slotH) / (rows + 1);

                    for (int offset = 0; offset < items.Count; offset += perSheet)
                    {
                        var sheetItems = items.Skip(offset).Take(perSheet).ToList();

                        if (renderFront)
                        {
                            using var fPage = doc.BeginPage(sheetW, sheetH);
                            fPage.Clear(SKColors.White);
                            for (int i = 0; i < sheetItems.Count; i++)
                            {
                                int r = i / cols;
                                int c = i % cols;
                                float x = gutterX + c * (slotW + gutterX);
                                float y = gutterY + r * (slotH + gutterY);
                                var trim = SKRect.Create(x, y, slotW, slotH);
                                DrawCardSide(fPage, trim, Math.Min(bleedPt, gutterX / 2f), true, sheetItems[i], template, school, frontSpec, backSpec,
                                    logoImg, sigImg, frontBgImg, backBgImg, verifyBaseUrl, webRootPath, includeCropMarks);
                            }
                            doc.EndPage();
                        }

                        if (renderBack)
                        {
                            using var bPage = doc.BeginPage(sheetW, sheetH);
                            bPage.Clear(SKColors.White);
                            for (int i = 0; i < sheetItems.Count; i++)
                            {
                                int r = i / cols;
                                int c = i % cols;
                                // Duplex alignment: mirror columns horizontally so Back aligns behind Front
                                int mirroredCol = (cols - 1) - c;
                                float x = gutterX + mirroredCol * (slotW + gutterX);
                                float y = gutterY + r * (slotH + gutterY);
                                var trim = SKRect.Create(x, y, slotW, slotH);
                                DrawCardSide(bPage, trim, Math.Min(bleedPt, gutterX / 2f), false, sheetItems[i], template, school, frontSpec, backSpec,
                                    logoImg, sigImg, frontBgImg, backBgImg, verifyBaseUrl, webRootPath, includeCropMarks);
                            }
                            doc.EndPage();
                        }
                    }
                }

                doc.Close();
            }
            finally
            {
                logoImg?.Dispose();
                sigImg?.Dispose();
                frontBgImg?.Dispose();
                backBgImg?.Dispose();
            }
        }

        private void DrawCardSide(
            SKCanvas canvas,
            SKRect trimRect,
            float bleedPt,
            bool isFront,
            IdCardRenderItem item,
            IdCardTemplate template,
            IdCardSchoolProfile school,
            IdCardLayoutSideSpec frontSpec,
            IdCardLayoutSideSpec backSpec,
            SKBitmap? logoImg,
            SKBitmap? sigImg,
            SKBitmap? frontBgImg,
            SKBitmap? backBgImg,
            string verifyBaseUrl,
            string webRootPath,
            bool includeCropMarks)
        {
            var spec = isFront ? frontSpec : backSpec;
            var bgColor = ParseColor(spec.BodyBg, SKColors.White);
            var headerBg = ParseColor(spec.HeaderBg, new SKColor(15, 42, 74));
            var accent = ParseColor(spec.AccentColor, new SKColor(37, 99, 235));
            var textColor = ParseColor(spec.TextColor, new SKColor(15, 23, 42));
            var mutedColor = ParseColor(spec.MutedColor, new SKColor(71, 85, 105));

            var bleedRect = new SKRect(trimRect.Left - bleedPt, trimRect.Top - bleedPt, trimRect.Right + bleedPt, trimRect.Bottom + bleedPt);

            canvas.Save();
            canvas.ClipRect(bleedRect);

            // Base background + optional uploaded background image
            using (var bgPaint = new SKPaint { Color = bgColor, IsAntialias = true })
                canvas.DrawRect(bleedRect, bgPaint);

            var customBg = isFront ? frontBgImg : backBgImg;
            if (customBg != null)
            {
                canvas.DrawBitmap(customBg, bleedRect);
            }

            // Clip inner content cleanly to bleed box
            float pad = 5.5f;
            bool isPortrait = trimRect.Height > trimRect.Width;

            if (isFront)
            {
                // Header strip
                float headerH = isPortrait ? 38f : 33f;
                var headerRect = SKRect.Create(bleedRect.Left, bleedRect.Top, bleedRect.Width, headerH + bleedPt);
                using (var hp = new SKPaint { Color = headerBg, IsAntialias = true })
                    canvas.DrawRect(headerRect, hp);

                using (var ap = new SKPaint { Color = accent, IsAntialias = true })
                    canvas.DrawRect(SKRect.Create(trimRect.Left, trimRect.Top + headerH - 2f, trimRect.Width, 2.2f), ap);

                float textLeft = trimRect.Left + pad;
                if (spec.ShowLogo && logoImg != null)
                {
                    float lSize = 22f;
                    canvas.DrawBitmap(logoImg, SKRect.Create(trimRect.Left + pad, trimRect.Top + 5f, lSize, lSize));
                    textLeft += lSize + 5f;
                }
                else if (spec.ShowLogo)
                {
                    // Clean badge emblem when school hasn't uploaded custom logo yet
                    float r = 9.5f;
                    float cx = trimRect.Left + pad + r;
                    float cy = trimRect.Top + 16f;
                    using var badgeP = new SKPaint { Color = accent, IsAntialias = true };
                    canvas.DrawCircle(cx, cy, r, badgeP);
                    DrawSingleLine(canvas, string.IsNullOrEmpty(school.SchoolName) ? "IMS" : school.SchoolName[..1].ToUpperInvariant(),
                        cx - 3.5f, cy + 3.5f, 9f, SKColors.White, true, r * 2);
                    textLeft += r * 2 + 5f;
                }

                float headerTextMaxW = trimRect.Right - pad - textLeft;
                DrawSingleLine(canvas, school.SchoolName.ToUpperInvariant(), textLeft, trimRect.Top + 12.5f, 7.6f, SKColors.White, true, headerTextMaxW);
                if (!string.IsNullOrWhiteSpace(school.Address))
                    DrawSingleLine(canvas, school.Address, textLeft, trimRect.Top + 21f, 5.4f, new SKColor(226, 232, 240), false, headerTextMaxW);

                DrawSingleLine(canvas, spec.TitleText, textLeft, trimRect.Top + 29.5f, 5.8f, new SKColor(191, 219, 254), true, headerTextMaxW);

                float bodyTop = trimRect.Top + headerH + 5f;
                float photoW = isPortrait ? 52f : 48f;
                float photoH = isPortrait ? 64f : 60f;
                SKRect photoRect = isPortrait
                    ? SKRect.Create(trimRect.MidX - photoW / 2f, bodyTop, photoW, photoH)
                    : SKRect.Create(trimRect.Left + pad, bodyTop, photoW, photoH);

                if (spec.ShowPhoto)
                {
                    DrawCroppedPhotoOrPlaceholder(canvas, photoRect, item.Person.PhotoUrl, item.Person.FullName, accent, webRootPath);
                    using var borderP = new SKPaint { Color = accent.WithAlpha(120), Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f, IsAntialias = true };
                    canvas.DrawRoundRect(photoRect, 3f, 3f, borderP);
                }

                float infoX = isPortrait ? trimRect.Left + pad : (spec.ShowPhoto ? photoRect.Right + 7f : trimRect.Left + pad);
                float infoY = isPortrait ? (spec.ShowPhoto ? photoRect.Bottom + 10f : bodyTop + 6f) : bodyTop + 8f;
                float infoMaxW = trimRect.Right - pad - infoX;

                RenderFieldRows(canvas, spec.Fields, item, school, infoX, infoY, infoMaxW, trimRect.Bottom - 8f, textColor, mutedColor);

                // Optional QR on front if enabled
                if (spec.ShowQr)
                {
                    float qrSize = 26f;
                    var qrRect = SKRect.Create(trimRect.Right - qrSize - pad, trimRect.Bottom - qrSize - 6f, qrSize, qrSize);
                    DrawQrCode(canvas, qrRect, BuildVerifyUrl(verifyBaseUrl, item.Record.ICP_VerifyToken));
                }

                // Bottom accent stripe
                using var footP = new SKPaint { Color = headerBg, IsAntialias = true };
                canvas.DrawRect(SKRect.Create(bleedRect.Left, trimRect.Bottom - 4f, bleedRect.Width, 4f + bleedPt), footP);
            }
            else
            {
                // Back side
                float headerH = 22f;
                using (var hp = new SKPaint { Color = headerBg, IsAntialias = true })
                    canvas.DrawRect(SKRect.Create(bleedRect.Left, bleedRect.Top, bleedRect.Width, headerH + bleedPt), hp);

                DrawSingleLine(canvas, spec.TitleText, trimRect.Left + pad, trimRect.Top + 14f, 6.8f, SKColors.White, true, trimRect.Width - pad * 2);

                float qrSize = isPortrait ? 44f : 42f;
                var qrRect = spec.ShowQr
                    ? SKRect.Create(trimRect.Right - qrSize - pad, trimRect.Top + headerH + 6f, qrSize, qrSize)
                    : SKRect.Empty;

                if (spec.ShowQr)
                {
                    DrawQrCode(canvas, qrRect, BuildVerifyUrl(verifyBaseUrl, item.Record.ICP_VerifyToken));
                    DrawSingleLine(canvas, item.Record.ICP_CardNumber, qrRect.Left, qrRect.Bottom + 7.5f, 5.1f, mutedColor, false, qrSize + 4f);
                }

                float infoX = trimRect.Left + pad;
                float infoY = trimRect.Top + headerH + 10f;
                float infoMaxW = spec.ShowQr ? (qrRect.Left - infoX - 5f) : (trimRect.Width - pad * 2);

                RenderFieldRows(canvas, spec.Fields, item, school, infoX, infoY, infoMaxW, trimRect.Bottom - 26f, textColor, mutedColor);

                // Signatory + footer note
                if (spec.ShowSignature)
                {
                    float sigX = trimRect.Right - 64f - pad;
                    float sigY = trimRect.Bottom - 24f;
                    if (sigImg != null)
                        canvas.DrawBitmap(sigImg, SKRect.Create(sigX, sigY - 8f, 58f, 14f));
                    using var lineP = new SKPaint { Color = mutedColor, StrokeWidth = 0.5f };
                    canvas.DrawLine(sigX, sigY + 7f, sigX + 60f, sigY + 7f, lineP);
                    DrawSingleLine(canvas, "Authorized Signatory", sigX + 2f, sigY + 13f, 5.0f, mutedColor, true, 60f);
                }

                if (!string.IsNullOrWhiteSpace(spec.FooterNote))
                {
                    DrawWrappedText(canvas, spec.FooterNote, trimRect.Left + pad, trimRect.Bottom - 11f,
                        trimRect.Width - 76f - pad, 5.0f, mutedColor, false, 2);
                }
            }

            canvas.Restore();

            // Outer trim border (subtle) & optional corner crop/cut marks
            using (var border = new SKPaint { Color = new SKColor(203, 213, 225), Style = SKPaintStyle.Stroke, StrokeWidth = 0.45f, IsAntialias = true })
                canvas.DrawRect(trimRect, border);

            if (includeCropMarks)
                DrawCropMarks(canvas, trimRect);
        }

        private void RenderFieldRows(
            SKCanvas canvas,
            List<IdCardFieldSpec> fields,
            IdCardRenderItem item,
            IdCardSchoolProfile school,
            float x,
            float startY,
            float maxW,
            float maxY,
            SKColor defaultText,
            SKColor muted)
        {
            float y = startY;
            foreach (var f in fields.Where(f => f.Visible))
            {
                if (y > maxY) break;
                string value = ResolveFieldValue(f.Key, item, school);
                if (string.IsNullOrWhiteSpace(value)) value = "N/A";

                float fs = (float)Math.Clamp(f.FontSize <= 0 ? 7.2 : f.FontSize, 5.2, 12.0);
                var valColor = ParseColor(f.Color, defaultText);

                if (string.Equals(f.Key, "FullName", StringComparison.OrdinalIgnoreCase))
                {
                    int lines = DrawWrappedText(canvas, value, x, y, maxW, fs, valColor, true, 2);
                    y += lines * (fs + 2.2f) + 2f;
                }
                else
                {
                    string lineText = string.IsNullOrWhiteSpace(f.Label) ? value : $"{f.Label}: {value}";
                    if (string.Equals(f.Key, "Address", StringComparison.OrdinalIgnoreCase))
                    {
                        int lines = DrawWrappedText(canvas, lineText, x, y, maxW, fs, valColor, f.Bold, 2);
                        y += lines * (fs + 1.8f) + 1.2f;
                    }
                    else
                    {
                        DrawSingleLine(canvas, lineText, x, y, fs, valColor, f.Bold, maxW);
                        y += fs + 3.0f;
                    }
                }
            }
        }

        private void DrawCroppedPhotoOrPlaceholder(SKCanvas canvas, SKRect rect, string? photoUrl, string fullName, SKColor accent, string webRootPath)
        {
            int targetPxW = Math.Max(120, (int)Math.Round((rect.Width / MmToPt) / 25.4 * PrintDpi));
            int targetPxH = Math.Max(150, (int)Math.Round((rect.Height / MmToPt) / 25.4 * PrintDpi));

            var resolvedPath = ResolveSafePath(photoUrl, webRootPath);
            if (!string.IsNullOrEmpty(resolvedPath) && File.Exists(resolvedPath))
            {
                try
                {
                    var fi = new FileInfo(resolvedPath);
                    if (fi.Length > 0 && fi.Length <= 5 * 1024 * 1024)
                    {
                        using var img = Image.Load(resolvedPath);
                        if (img.Width <= 6000 && img.Height <= 6000)
                        {
                            img.Mutate(ctx => ctx
                                .AutoOrient()
                                .Resize(new ResizeOptions
                                {
                                    Size = new Size(targetPxW, targetPxH),
                                    Mode = ResizeMode.Crop,
                                    Position = AnchorPositionMode.Center
                                }));

                            using var pngMs = new MemoryStream();
                            img.Save(pngMs, new PngEncoder());
                            pngMs.Position = 0;
                            using var bmp = SKBitmap.Decode(pngMs);
                            if (bmp != null)
                            {
                                canvas.Save();
                                using var clipPath = new SKPath();
                                clipPath.AddRoundRect(rect, 3f, 3f);
                                canvas.ClipPath(clipPath);
                                canvas.DrawBitmap(bmp, rect);
                                canvas.Restore();
                                return;
                            }
                        }
                    }
                }
                catch { /* Fall through to crisp avatar placeholder */ }
            }

            // Geometric placeholder when photo is missing or invalid
            using var bgP = new SKPaint { Color = new SKColor(241, 245, 249), IsAntialias = true };
            canvas.DrawRoundRect(rect, 3f, 3f, bgP);

            using var avP = new SKPaint { Color = accent.WithAlpha(60), IsAntialias = true };
            canvas.DrawCircle(rect.MidX, rect.Top + rect.Height * 0.36f, rect.Width * 0.22f, avP);
            canvas.DrawOval(SKRect.Create(rect.MidX - rect.Width * 0.30f, rect.Top + rect.Height * 0.56f, rect.Width * 0.60f, rect.Height * 0.36f), avP);

            var initials = GetInitials(fullName);
            DrawSingleLine(canvas, initials, rect.MidX - 6f, rect.Bottom - 5f, 6.0f, new SKColor(100, 116, 139), true, rect.Width);
        }

        private void DrawQrCode(SKCanvas canvas, SKRect rect, string payload)
        {
            using var gen = new QRCodeGenerator();
            using var data = gen.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
            var qr = new PngByteQRCode(data);
            var bytes = qr.GetGraphic(6, drawQuietZones: true);
            using var bmp = SKBitmap.Decode(bytes);
            if (bmp != null)
                canvas.DrawBitmap(bmp, rect);
        }

        private void DrawSingleLine(SKCanvas canvas, string text, float x, float y, float fontSize, SKColor color, bool bold, float maxWidth)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var typeface = ResolveTypeface(bold);

            float size = fontSize;
            using var font = new SKFont(typeface, size);
            while (size > 4.6f && font.MeasureText(text) > maxWidth)
            {
                size -= 0.35f;
                font.Size = size;
            }

            string toDraw = text;
            if (font.MeasureText(toDraw) > maxWidth && toDraw.Length > 4)
            {
                while (toDraw.Length > 3 && font.MeasureText(toDraw + "...") > maxWidth)
                    toDraw = toDraw[..^1];
                toDraw += "...";
            }

            using var paint = new SKPaint { Color = color, IsAntialias = true };
            canvas.DrawText(toDraw, x, y, SKTextAlign.Left, font, paint);
        }

        private int DrawWrappedText(SKCanvas canvas, string text, float x, float startY, float maxWidth, float fontSize, SKColor color, bool bold, int maxLines)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0;
            var typeface = ResolveTypeface(bold);
            float size = fontSize;

            using var font = new SKFont(typeface, size);
            if (font.MeasureText(text) > maxWidth * 1.85f && size > 6.5f)
            {
                size = Math.Max(5.8f, size - 1.2f);
                font.Size = size;
            }

            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var lines = new List<string>();
            var current = string.Empty;

            foreach (var word in words)
            {
                var candidate = string.IsNullOrEmpty(current) ? word : $"{current} {word}";
                if (font.MeasureText(candidate) <= maxWidth)
                {
                    current = candidate;
                }
                else
                {
                    if (!string.IsNullOrEmpty(current))
                    {
                        lines.Add(current);
                        current = word;
                    }
                    else
                    {
                        lines.Add(word);
                        current = string.Empty;
                    }

                    if (lines.Count >= maxLines) break;
                }
            }

            if (lines.Count < maxLines && !string.IsNullOrEmpty(current))
                lines.Add(current);

            using var paint = new SKPaint { Color = color, IsAntialias = true };
            float y = startY;
            foreach (var ln in lines.Take(maxLines))
            {
                canvas.DrawText(ln, x, y, SKTextAlign.Left, font, paint);
                y += size + 1.8f;
            }
            return Math.Min(lines.Count, maxLines);
        }

        private static void DrawCropMarks(SKCanvas canvas, SKRect r)
        {
            const float len = 5.5f;
            const float gap = 2.0f;
            using var p = new SKPaint { Color = new SKColor(100, 116, 139), StrokeWidth = 0.4f, IsAntialias = false };

            // Top-Left
            canvas.DrawLine(r.Left - gap - len, r.Top, r.Left - gap, r.Top, p);
            canvas.DrawLine(r.Left, r.Top - gap - len, r.Left, r.Top - gap, p);
            // Top-Right
            canvas.DrawLine(r.Right + gap, r.Top, r.Right + gap + len, r.Top, p);
            canvas.DrawLine(r.Right, r.Top - gap - len, r.Right, r.Top - gap, p);
            // Bottom-Left
            canvas.DrawLine(r.Left - gap - len, r.Bottom, r.Left - gap, r.Bottom, p);
            canvas.DrawLine(r.Left, r.Bottom + gap, r.Left, r.Bottom + gap + len, p);
            // Bottom-Right
            canvas.DrawLine(r.Right + gap, r.Bottom, r.Right + gap + len, r.Bottom, p);
            canvas.DrawLine(r.Right, r.Bottom + gap, r.Right, r.Bottom + gap + len, p);
        }

        private SKTypeface ResolveTypeface(bool bold)
        {
            var key = bold ? "bold" : "regular";
            return _typefaceCache.GetOrAdd(key, _ =>
            {
                var winFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                var candidates = bold
                    ? new[] { Path.Combine(winFonts, "NIRMALAB.TTF"), Path.Combine(winFonts, "NIRMALA.TTF"), Path.Combine(winFonts, "arialbd.ttf") }
                    : new[] { Path.Combine(winFonts, "NIRMALA.TTF"), Path.Combine(winFonts, "arial.ttf"), Path.Combine(winFonts, "segoeui.ttf") };

                foreach (var path in candidates)
                {
                    if (File.Exists(path))
                    {
                        var tf = SKTypeface.FromFile(path);
                        if (tf != null) return tf;
                    }
                }
                return SKTypeface.Default;
            });
        }

        private SKBitmap? LoadSafeSkBitmap(string? urlOrPath, string webRootPath, int maxW, int maxH)
        {
            var resolved = ResolveSafePath(urlOrPath, webRootPath);
            if (string.IsNullOrEmpty(resolved) || !File.Exists(resolved)) return null;
            try
            {
                using var img = Image.Load(resolved);
                if (img.Width > 5000 || img.Height > 5000) return null;
                img.Mutate(ctx => ctx.AutoOrient().Resize(new ResizeOptions { Size = new Size(maxW, maxH), Mode = ResizeMode.Max }));
                using var ms = new MemoryStream();
                img.Save(ms, new PngEncoder());
                ms.Position = 0;
                return SKBitmap.Decode(ms);
            }
            catch
            {
                return null;
            }
        }

        public static string? ResolveSafePath(string? relativeUrl, string webRootPath)
        {
            if (string.IsNullOrWhiteSpace(relativeUrl) || string.IsNullOrWhiteSpace(webRootPath)) return null;
            if (relativeUrl.Contains("..", StringComparison.Ordinal)) return null;

            var trimmed = relativeUrl.Trim().TrimStart('~').TrimStart('/', '\\')
                .Replace('/', Path.DirectorySeparatorChar);
            var fullRoot = Path.GetFullPath(webRootPath);
            var combined = Path.GetFullPath(Path.Combine(fullRoot, trimmed));
            if (!combined.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                return null;

            return combined;
        }

        public static IdCardLayoutSideSpec ParseSideSpec(string? json, bool isFront)
        {
            var fallback = isFront
                ? new IdCardLayoutSideSpec
                {
                    TitleText = "IDENTITY CARD",
                    Fields = new()
                    {
                        new() { Key = "FullName", Label = "Name", Visible = true, Bold = true, FontSize = 10.0 },
                        new() { Key = "AdmissionNumber", Label = "ID / Adm No", Visible = true, FontSize = 7.4 },
                        new() { Key = "ClassSectionRoll", Label = "Class", Visible = true, FontSize = 7.6 },
                        new() { Key = "SessionName", Label = "Session", Visible = true, FontSize = 7.2 },
                        new() { Key = "BloodGroup", Label = "Blood", Visible = true, FontSize = 7.2, Color = "#B91C1C" },
                        new() { Key = "ValidUntil", Label = "Valid Thru", Visible = true, FontSize = 7.0 }
                    }
                }
                : new IdCardLayoutSideSpec
                {
                    TitleText = "DETAILS & VERIFICATION",
                    ShowQr = true,
                    ShowSignature = true,
                    Fields = new()
                    {
                        new() { Key = "GuardianName", Label = "Guardian", Visible = true, FontSize = 7.4 },
                        new() { Key = "EmergencyContact", Label = "Emergency", Visible = true, FontSize = 7.4, Color = "#B91C1C" },
                        new() { Key = "Phone", Label = "Phone", Visible = true, FontSize = 7.2 },
                        new() { Key = "Address", Label = "Address", Visible = true, FontSize = 6.8 },
                        new() { Key = "CardNumber", Label = "Card ID", Visible = true, FontSize = 7.0 }
                    }
                };

            if (string.IsNullOrWhiteSpace(json)) return fallback;
            try
            {
                var parsed = JsonSerializer.Deserialize<IdCardLayoutSideSpec>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
                if (parsed != null)
                {
                    if (parsed.Fields == null || parsed.Fields.Count == 0) parsed.Fields = fallback.Fields;
                    return parsed;
                }
            }
            catch { /* return fallback */ }
            return fallback;
        }

        public static string ResolveFieldValue(string key, IdCardRenderItem item, IdCardSchoolProfile school)
        {
            var p = item.Person;
            var r = item.Record;
            return key switch
            {
                "FullName" => p.FullName,
                "AdmissionNumber" => p.PrimaryCode,
                "StudentCode" => p.StudentCode ?? p.PrimaryCode,
                "EmployeeCode" => p.PrimaryCode,
                "RollNumber" => p.RollNumber ?? "-",
                "ClassName" => p.ClassName ?? "-",
                "SectionName" => p.SectionName ?? "-",
                "ClassSectionRoll" => p.CardType == IdCardCardTypes.Staff
                    ? $"{p.DesignationName ?? "Staff"} ({p.DepartmentName ?? "-"})"
                    : $"{p.ClassName ?? "-"}{(string.IsNullOrWhiteSpace(p.SectionName) ? "" : " - " + p.SectionName)}{(string.IsNullOrWhiteSpace(p.RollNumber) ? "" : " | Roll " + p.RollNumber)}",
                "SessionName" => p.SessionName ?? "-",
                "DateOfBirth" => p.DateOfBirth?.ToString("dd MMM yyyy") ?? "-",
                "JoiningDate" => p.JoiningDate?.ToString("dd MMM yyyy") ?? "-",
                "BloodGroup" => string.IsNullOrWhiteSpace(p.BloodGroup) ? "N/A" : p.BloodGroup,
                "GuardianName" => string.IsNullOrWhiteSpace(p.GuardianName) ? "-" : p.GuardianName,
                "EmergencyContact" => string.IsNullOrWhiteSpace(p.EmergencyContact) ? (p.Phone ?? school.Phone ?? "-") : p.EmergencyContact,
                "Phone" => string.IsNullOrWhiteSpace(p.Phone) ? "-" : p.Phone,
                "Email" => string.IsNullOrWhiteSpace(p.Email) ? "-" : p.Email,
                "Address" => string.IsNullOrWhiteSpace(p.Address) ? "-" : p.Address,
                "TransportRoute" => string.IsNullOrWhiteSpace(p.TransportRouteName) ? "Self / None" : p.TransportRouteName,
                "Department" => string.IsNullOrWhiteSpace(p.DepartmentName) ? "-" : p.DepartmentName,
                "Designation" => string.IsNullOrWhiteSpace(p.DesignationName) ? "-" : p.DesignationName,
                "CardNumber" => r.ICP_CardNumber,
                "IssueDate" => r.ICP_IssueDate.ToString("dd MMM yyyy"),
                "ValidUntil" => r.ICP_ValidUntil.ToString("dd MMM yyyy"),
                _ => string.Empty
            };
        }

        private static (float WidthMm, float HeightMm) ResolveCardDimensionsMm(IdCardTemplate template)
        {
            float w = template.ICT_WidthMm > 0 ? (float)template.ICT_WidthMm : 85.6f;
            float h = template.ICT_HeightMm > 0 ? (float)template.ICT_HeightMm : 54.0f;
            if (string.Equals(template.ICT_Orientation, "Portrait", StringComparison.OrdinalIgnoreCase) && w > h)
                return (h, w);
            if (string.Equals(template.ICT_Orientation, "Landscape", StringComparison.OrdinalIgnoreCase) && h > w)
                return (h, w);
            return (w, h);
        }

        private static string BuildVerifyUrl(string verifyBaseUrl, string token)
            => $"{verifyBaseUrl.TrimEnd('/')}?t={Uri.EscapeDataString(token)}";

        private static SKColor ParseColor(string? hex, SKColor fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            var s = hex.Trim();
            if (!s.StartsWith('#')) s = "#" + s;
            return SKColor.TryParse(s, out var parsed) ? parsed : fallback;
        }

        private static string GetInitials(string name)
        {
            var parts = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "ID";
            if (parts.Length == 1) return parts[0][..1].ToUpperInvariant();
            return $"{parts[0][..1]}{parts[^1][..1]}".ToUpperInvariant();
        }
    }
}
