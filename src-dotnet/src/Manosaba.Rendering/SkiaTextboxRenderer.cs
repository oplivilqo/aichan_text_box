using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Manosaba.Core.Models;
using SkiaSharp;

namespace Manosaba.Rendering;

public sealed class SkiaTextboxRenderer : IDisposable
{
    private readonly ConcurrentDictionary<string, SKBitmap> _bitmapCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, SKTypeface> _typefaceCache = new(StringComparer.OrdinalIgnoreCase);

    public (int Width, int Height)? GetImageDimensions(string? path)
    {
        var bmp = LoadBitmap(path);
        return bmp is null ? null : (bmp.Width, bmp.Height);
    }

    public byte[] RenderToPngBytes(RenderRequest request, int? maxOutputWidth = null)
    {
        using var surface = RenderToSurface(request, maxOutputWidth);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 95);
        return data.ToArray();
    }

    public (byte[] Pixels, int Width, int Height) RenderToBgra32(RenderRequest request, int? maxOutputWidth = null)
    {
        using var surface = RenderToSurface(request, maxOutputWidth);
        using var image = surface.Snapshot();
        var info = new SKImageInfo(image.Width, image.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        var pixels = new byte[info.BytesSize];
        unsafe
        {
            fixed (byte* ptr = pixels)
            {
                image.ReadPixels(info, (nint)ptr, info.RowBytes, 0, 0);
            }
        }
        return (pixels, image.Width, image.Height);
    }

    /// <summary>
    /// 将任意 Skia 可解码的图片字节（PNG/JPG/WEBP/BMP）转为 Bgra8888 像素，供原图补发直写 CF_DIB
    /// </summary>
    public static (byte[] Pixels, int Width, int Height)? DecodeToBgra32(byte[] imageBytes)
    {
        using var bmp = SKBitmap.Decode(imageBytes);
        if (bmp is null || bmp.Width <= 0 || bmp.Height <= 0)
        {
            return null;
        }

        var info = new SKImageInfo(bmp.Width, bmp.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(SKColors.White);
        surface.Canvas.DrawBitmap(bmp, 0, 0);
        using var snap = surface.Snapshot();

        var pixels = new byte[info.BytesSize];
        unsafe
        {
            fixed (byte* ptr = pixels)
            {
                snap.ReadPixels(info, (nint)ptr, info.RowBytes, 0, 0);
            }
        }
        return (pixels, bmp.Width, bmp.Height);
    }

    public SKSurface RenderToSurface(RenderRequest request, int? maxOutputWidth = null)
    {
        var scaleDown = maxOutputWidth is > 0 && request.CanvasWidth > maxOutputWidth.Value
            ? (float)maxOutputWidth.Value / request.CanvasWidth
            : 1.0f;

        var outW = Math.Max(1, (int)MathF.Round(request.CanvasWidth * scaleDown));
        var outH = Math.Max(1, (int)MathF.Round(request.CanvasHeight * scaleDown));

        var info = new SKImageInfo(outW, outH, SKColorType.Rgba8888, SKAlphaType.Premul);
        var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Clear(new SKColor(18, 18, 24));

        if (scaleDown < 0.999f)
        {
            canvas.Scale(scaleDown);
        }

        if (request.Style is { Components.Count: > 0 } style)
        {
            foreach (var comp in style.Components.Where(c => c.Enabled).OrderBy(c => c.Layer))
            {
                switch (comp.Type.ToLowerInvariant())
                {
                    case "background":
                        DrawBackgroundComponent(canvas, request, comp);
                        break;
                    case "extra":
                        DrawExtraComponent(canvas, request, comp);
                        break;
                    case "character":
                        DrawCharacterComponent(canvas, request, comp);
                        break;
                    case "namebox":
                        DrawNameboxComponent(canvas, request, comp);
                        break;
                    case "text":
                        DrawStaticTextComponent(canvas, request, comp);
                        break;
                }
            }
        }
        else
        {
            DrawBackgroundComponent(canvas, request, new StyleComponent { Align = "bottom-center", FillMode = "width" });
            DrawExtraComponent(canvas, request, new StyleComponent { Align = "bottom-center", Overlay = "文本框1.webp" });
            DrawCharacterComponent(canvas, request, new StyleComponent { Align = "bottom-left", OffsetY = 50, Scale = 1.6f });
            DrawNameboxComponent(canvas, request, new StyleComponent { Align = "bottom-left", OffsetX = 450, OffsetY = -400, Scale = 1.2f, Overlay = "名字框.webp" });
        }

        DrawContentAndPastedImage(canvas, request);
        return surface;
    }

    private static SKRect CalculatePosition(
        string align,
        float offsetX,
        float offsetY,
        float targetWidth,
        float targetHeight,
        float sourceWidth,
        float sourceHeight)
    {
        var x = 0f;
        var y = 0f;

        if (align.Contains("right", StringComparison.OrdinalIgnoreCase))
        {
            x = targetWidth - sourceWidth;
        }
        else if (align.Contains("center", StringComparison.OrdinalIgnoreCase))
        {
            x = (targetWidth - sourceWidth) / 2f;
        }

        if (align.Contains("bottom", StringComparison.OrdinalIgnoreCase))
        {
            y = targetHeight - sourceHeight;
        }
        else if (align.Contains("middle", StringComparison.OrdinalIgnoreCase))
        {
            y = (targetHeight - sourceHeight) / 2f;
        }

        x += offsetX;
        y += offsetY;
        return new SKRect(x, y, x + sourceWidth, y + sourceHeight);
    }

    private void DrawBackgroundComponent(SKCanvas canvas, RenderRequest request, StyleComponent comp)
    {
        if (request.UseSolidBackground && !comp.UseFixedBackground)
        {
            canvas.Clear(ParseHexColor(request.SolidBackgroundHex, new SKColor(30, 31, 41)));
            return;
        }

        string? bgPath = request.BackgroundPath;
        if (comp.UseFixedBackground && !string.IsNullOrWhiteSpace(comp.Overlay) && !string.IsNullOrWhiteSpace(request.AssetsRoot))
        {
            var fixedPath = Path.Combine(request.AssetsRoot, "background", comp.Overlay);
            if (File.Exists(fixedPath))
            {
                bgPath = fixedPath;
            }
        }

        var bg = LoadBitmap(bgPath);
        if (bg is null) return;

        float scale = comp.FillMode.ToLowerInvariant() switch
        {
            "height" => (float)request.CanvasHeight / bg.Height,
            "width" => (float)request.CanvasWidth / bg.Width,
            "fit" => MathF.Min((float)request.CanvasWidth / bg.Width, (float)request.CanvasHeight / bg.Height),
            _ => MathF.Max((float)request.CanvasWidth / bg.Width, (float)request.CanvasHeight / bg.Height)
        };

        var drawW = bg.Width * scale * comp.Scale;
        var drawH = bg.Height * scale * comp.Scale;
        var dest = CalculatePosition(comp.Align, comp.OffsetX, comp.OffsetY, request.CanvasWidth, request.CanvasHeight, drawW, drawH);

        using var paint = new SKPaint { FilterQuality = SKFilterQuality.Medium, IsAntialias = true };
        canvas.DrawBitmap(bg, dest, paint);
    }

    private void DrawExtraComponent(SKCanvas canvas, RenderRequest request, StyleComponent comp)
    {
        var overlayName = comp.Overlay;
        if (string.Equals(overlayName, "文本框1.webp", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(request.Character?.TextboxOverlay))
        {
            overlayName = request.Character.TextboxOverlay;
        }

        if (string.IsNullOrWhiteSpace(overlayName)) return;

        var path = !string.IsNullOrWhiteSpace(request.AssetsRoot)
            ? Path.Combine(request.AssetsRoot, "shader", overlayName)
            : request.TextboxOverlayPath;

        var bmp = LoadBitmap(path);
        if (bmp is null) return;

        var drawW = bmp.Width * comp.Scale;
        var drawH = bmp.Height * comp.Scale;
        var dest = CalculatePosition(comp.Align, comp.OffsetX, comp.OffsetY, request.CanvasWidth, request.CanvasHeight, drawW, drawH);

        using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
        canvas.DrawBitmap(bmp, dest, paint);
    }

    private void DrawCharacterComponent(SKCanvas canvas, RenderRequest request, StyleComponent comp)
    {
        var ch = request.Character;
        var expr = request.Expression;
        string? imagePath = expr?.ImagePath;

        if (comp.UseFixedCharacter && !string.IsNullOrWhiteSpace(comp.CharacterName) && !string.IsNullOrWhiteSpace(request.AssetsRoot))
        {
            var fixedDir = Path.Combine(request.AssetsRoot, "chara", comp.CharacterName);
            var idx = comp.EmotionIndex ?? 1;
            var candidate = Path.Combine(fixedDir, $"{comp.CharacterName} ({idx}).webp");
            if (File.Exists(candidate))
            {
                imagePath = candidate;
            }
        }

        var bmp = LoadBitmap(imagePath);
        if (bmp is null) return;

        var srcRect = ch?.Crop is { IsValid: true } crop && !comp.UseFixedCharacter
            ? new SKRect(
                Math.Clamp(crop.X, 0, bmp.Width - 1),
                Math.Clamp(crop.Y, 0, bmp.Height - 1),
                Math.Clamp(crop.X + crop.Width, 1, bmp.Width),
                Math.Clamp(crop.Y + crop.Height, 1, bmp.Height))
            : new SKRect(0, 0, bmp.Width, bmp.Height);

        var charaScaleX = comp.UseFixedCharacter ? 1.0f : (ch?.ScaleX ?? 1.0f);
        var charaScaleY = comp.UseFixedCharacter ? 1.0f : (ch?.ScaleY ?? 1.0f);
        var charaOffX = comp.UseFixedCharacter ? 0f : (ch?.OffsetX ?? 0f);
        var charaOffY = comp.UseFixedCharacter ? 0f : (ch?.OffsetY ?? 0f);

        var drawW = srcRect.Width * charaScaleX * comp.Scale;
        var drawH = srcRect.Height * charaScaleY * comp.Scale;
        var destRect = CalculatePosition(
            comp.Align,
            comp.OffsetX + charaOffX,
            comp.OffsetY + charaOffY,
            request.CanvasWidth,
            request.CanvasHeight,
            drawW,
            drawH);

        using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
        canvas.DrawBitmap(bmp, srcRect, destRect, paint);
    }

    private void DrawNameboxComponent(SKCanvas canvas, RenderRequest request, StyleComponent comp)
    {
        var overlayName = !string.IsNullOrWhiteSpace(request.Character?.NameboxOverlay)
            ? request.Character.NameboxOverlay
            : comp.Overlay;

        var path = !string.IsNullOrWhiteSpace(overlayName) && !string.IsNullOrWhiteSpace(request.AssetsRoot)
            ? Path.Combine(request.AssetsRoot, "shader", overlayName)
            : request.NameboxOverlayPath;

        var namebox = LoadBitmap(path);
        if (namebox is null) return;

        var nbInfo = new SKImageInfo(namebox.Width, namebox.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var nbSurface = SKSurface.Create(nbInfo);
        var nbCanvas = nbSurface.Canvas;
        nbCanvas.Clear(SKColors.Transparent);
        nbCanvas.DrawBitmap(namebox, 0, 0);

        var segments = BuildNameSegments(request.Character);
        if (segments.Count > 0)
        {
            var maxFontSize = segments.Max(s => s.FontSize);
            var baselineY = namebox.Height * 0.65f;
            var currentX = 270f - maxFontSize / 2f;
            var typeface = LoadTypeface(request.FontPath);

            foreach (var seg in segments)
            {
                if (string.IsNullOrEmpty(seg.Text)) continue;

                var color = ParseHexColor(seg.FontColorHex, SKColors.White);
                var isDarkSingle = seg.FontColorsHex is not { Count: >= 2 } && IsDarkColor(color);

                using var shadowPaint = new SKPaint { Typeface = typeface, TextSize = seg.FontSize, IsAntialias = true, Color = SKColors.Black };
                using var outlinePaint = new SKPaint
                {
                    Typeface = typeface,
                    TextSize = seg.FontSize,
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = MathF.Max(4f, seg.FontSize * 0.055f),
                    StrokeJoin = SKStrokeJoin.Round,
                    Color = new SKColor(235, 240, 248, 235)
                };
                using var textPaint = new SKPaint { Typeface = typeface, TextSize = seg.FontSize, IsAntialias = true, Color = color };

                var segWidth = textPaint.MeasureText(seg.Text);
                SKShader? gradientShader = null;
                if (seg.FontColorsHex is { Count: >= 2 } multiHex)
                {
                    var skColors = multiHex.Select(h => ParseHexColor(h, SKColors.White)).ToArray();
                    var topY = baselineY - seg.FontSize * 0.82f;
                    var bottomY = baselineY + seg.FontSize * 0.12f;
                    var (p0, p1) = seg.GradientDirection.ToLowerInvariant() switch
                    {
                        "vertical" => (new SKPoint(currentX, topY), new SKPoint(currentX, bottomY)),
                        "horizontal" => (new SKPoint(currentX, baselineY), new SKPoint(currentX + MathF.Max(segWidth, 1f), baselineY)),
                        _ => (new SKPoint(currentX, topY), new SKPoint(currentX + MathF.Max(segWidth, 1f), bottomY))
                    };
                    gradientShader = SKShader.CreateLinearGradient(p0, p1, skColors, SKShaderTileMode.Clamp);
                    textPaint.Shader = gradientShader;
                }

                try
                {
                    if (isDarkSingle)
                    {
                        nbCanvas.DrawText(seg.Text, currentX, baselineY, outlinePaint);
                    }
                    else
                    {
                        nbCanvas.DrawText(seg.Text, currentX + 2f, baselineY + 2f, shadowPaint);
                    }
                    nbCanvas.DrawText(seg.Text, currentX, baselineY, textPaint);
                }
                finally
                {
                    gradientShader?.Dispose();
                }

                currentX += segWidth;
            }
        }

        var scaledW = namebox.Width * comp.Scale;
        var scaledH = namebox.Height * comp.Scale;
        var destRect = CalculatePosition(comp.Align, comp.OffsetX, comp.OffsetY, request.CanvasWidth, request.CanvasHeight, scaledW, scaledH);

        using var nbImage = nbSurface.Snapshot();
        using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
        canvas.DrawImage(nbImage, destRect, paint);
    }

    private void DrawStaticTextComponent(SKCanvas canvas, RenderRequest request, StyleComponent comp)
    {
        if (string.IsNullOrWhiteSpace(comp.Text)) return;

        var typeface = LoadTypeface(request.FontPath);
        using var paint = new SKPaint
        {
            Typeface = typeface,
            TextSize = comp.FontSize,
            IsAntialias = true,
            Color = ParseHexColor(comp.TextColor, SKColors.White)
        };

        var width = paint.MeasureText(comp.Text);
        var height = comp.FontSize;
        var rect = CalculatePosition(comp.Align, comp.OffsetX, comp.OffsetY, request.CanvasWidth, request.CanvasHeight, width, height);
        canvas.DrawText(comp.Text, rect.Left, rect.Bottom, paint);
    }

    private void DrawContentAndPastedImage(SKCanvas canvas, RenderRequest request)
    {
        var style = request.Style;
        var boxX = (float)(style?.TextboxX ?? (request.CanvasHeight >= 1400 ? 470 : 760));
        var boxY = (float)(style?.TextboxY ?? (request.CanvasHeight >= 1400 ? 1080 : 355));
        var boxW = (float)(style?.TextboxWidth ?? 1579);
        var boxH = (float)(style?.TextboxHeight ?? 445);

        var hasText = !string.IsNullOrWhiteSpace(request.Text);
        SKBitmap? pastedBitmap = null;
        if (request.PastedImageBytes is { Length: > 0 })
        {
            pastedBitmap = SKBitmap.Decode(request.PastedImageBytes);
        }

        try
        {
            var hasImage = pastedBitmap is not null;
            if (!hasText && !hasImage) return;

            var textRect = new SKRect(boxX, boxY, boxX + boxW, boxY + boxH);
            SKRect? imageRect = null;

            if (hasImage)
            {
                var pasteCfg = style?.PasteImage;
                if (pasteCfg is not null && string.Equals(pasteCfg.Enabled, "always", StringComparison.OrdinalIgnoreCase))
                {
                    imageRect = new SKRect(pasteCfg.X, pasteCfg.Y, pasteCfg.X + pasteCfg.Width, pasteCfg.Y + pasteCfg.Height);
                }
                else if (hasText)
                {
                    // 图文混合：左侧 58% 给文本，右侧 40% 给贴图
                    var textW = boxW * 0.58f;
                    var gap = boxW * 0.02f;
                    textRect = new SKRect(boxX, boxY, boxX + textW, boxY + boxH);
                    imageRect = new SKRect(boxX + textW + gap, boxY, boxX + boxW, boxY + boxH);
                }
                else
                {
                    imageRect = textRect;
                }
            }

            if (hasImage && imageRect is { } imgArea && pastedBitmap is not null)
            {
                DrawFittedImage(canvas, pastedBitmap, imgArea);
            }

            if (hasText)
            {
                DrawAutoFitRichText(canvas, request, textRect);
            }
        }
        finally
        {
            pastedBitmap?.Dispose();
        }
    }

    private static void DrawFittedImage(SKCanvas canvas, SKBitmap bmp, SKRect area)
    {
        var scale = MathF.Min(area.Width / bmp.Width, area.Height / bmp.Height);
        var w = bmp.Width * scale;
        var h = bmp.Height * scale;
        var left = area.Left + (area.Width - w) / 2f;
        var top = area.Top + (area.Height - h) / 2f;

        using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
        canvas.DrawBitmap(bmp, new SKRect(left, top, left + w, top + h), paint);
    }

    private sealed record RichToken(string Element, bool IsEmphasis, int EmphasisGroupIndex, SKBitmap? EmojiBitmap);

    private void DrawAutoFitRichText(SKCanvas canvas, RenderRequest request, SKRect area)
    {
        var style = request.Style;
        var typeface = LoadTypeface(request.FontPath);
        var baseColor = ParseHexColor(style?.TextColor, SKColors.White);
        // 每个角色的强调色默认优先使用角色自己名字的颜色；仅当角色未设置字色时才回退到样式强调色
        var accentColor = ParseHexColor(
            request.Character?.NameColorHex,
            ParseHexColor(request.DefaultAccentColorHex, new SKColor(239, 79, 84)));
        var shadowColor = ParseHexColor(style?.ShadowColor, new SKColor(0, 0, 0, 190));
        var shadowOx = style is not null && (style.ShadowOffsetX != 0 || style.ShadowOffsetY != 0) ? style.ShadowOffsetX : 3f;
        var shadowOy = style is not null && (style.ShadowOffsetX != 0 || style.ShadowOffsetY != 0) ? style.ShadowOffsetY : 3f;

        var tokens = TokenizeText(request.Text, request.EmojiDirectory);
        var fontSize = Math.Clamp(request.FontSize, 28f, 260f);

        List<List<RichToken>> lines = [];
        float lineHeight = fontSize * 1.28f;

        using var measurePaint = new SKPaint { Typeface = typeface, IsAntialias = true };

        // 自动缩小字号防溢出：短句保持 152px 大字，长句自动缩放到正好装进文本框
        while (fontSize >= 28f)
        {
            measurePaint.TextSize = fontSize;
            lineHeight = fontSize * 1.28f;
            lines = WrapTokens(tokens, measurePaint, fontSize, area.Width);
            var totalHeight = lines.Count * lineHeight;
            if (totalHeight <= area.Height || fontSize <= 28f)
            {
                break;
            }

            fontSize = MathF.Max(28f, fontSize - 6f);
        }

        using var normalPaint = new SKPaint { Typeface = typeface, TextSize = fontSize, IsAntialias = true, Color = baseColor };
        using var accentPaint = new SKPaint { Typeface = typeface, TextSize = fontSize, IsAntialias = true, Color = accentColor };
        using var shadowPaint = new SKPaint { Typeface = typeface, TextSize = fontSize, IsAntialias = true, Color = shadowColor };
        using var accentOutlinePaint = new SKPaint
        {
            Typeface = typeface,
            TextSize = fontSize,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = MathF.Max(5f, fontSize * 0.055f),
            StrokeJoin = SKStrokeJoin.Round,
            Color = new SKColor(235, 240, 248, 235)
        };
        using var emojiPaint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
        var accentIsDark = IsDarkColor(accentColor);
        var multiAccentColors = request.Character?.AccentColorsHex is { Count: >= 2 } acList
            ? acList.Select(h => ParseHexColor(h, accentColor)).ToArray()
            : null;
        var accentStartIndex = Math.Max(0, request.AccentColorStartIndex);

        var textAlign = style?.TextAlign ?? "top-left";
        var totalBlockH = lines.Count * lineHeight;
        var startY = textAlign.Contains("middle", StringComparison.OrdinalIgnoreCase)
            ? area.Top + MathF.Max(0f, (area.Height - totalBlockH) / 2f)
            : area.Top;

        var ascent = -normalPaint.FontMetrics.Ascent;

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var lineWidth = MeasureLineWidth(line, normalPaint, fontSize);
            var cursorX = textAlign.Contains("center", StringComparison.OrdinalIgnoreCase)
                ? area.Left + MathF.Max(0f, (area.Width - lineWidth) / 2f)
                : area.Left;

            var lineTop = startY + i * lineHeight;
            var baselineY = lineTop + ascent;

            foreach (var tok in line)
            {
                if (tok.EmojiBitmap is not null)
                {
                    var emojiSize = fontSize * 1.02f;
                    var emojiTop = baselineY - emojiSize * 0.85f;
                    canvas.DrawBitmap(tok.EmojiBitmap, new SKRect(cursorX, emojiTop, cursorX + emojiSize, emojiTop + emojiSize), emojiPaint);
                    cursorX += emojiSize + 2f;
                }
                else
                {
                    SKPaint p;
                    bool useDarkOutline;
                    if (tok.IsEmphasis && multiAccentColors is not null)
                    {
                        var groupIdx = Math.Max(0, tok.EmphasisGroupIndex);
                        var altColor = multiAccentColors[(accentStartIndex + groupIdx) % multiAccentColors.Length];
                        accentPaint.Color = altColor;
                        p = accentPaint;
                        useDarkOutline = IsDarkColor(altColor);
                    }
                    else if (tok.IsEmphasis)
                    {
                        accentPaint.Color = accentColor;
                        p = accentPaint;
                        useDarkOutline = accentIsDark;
                    }
                    else
                    {
                        p = normalPaint;
                        useDarkOutline = false;
                    }

                    if (useDarkOutline)
                    {
                        canvas.DrawText(tok.Element, cursorX, baselineY, accentOutlinePaint);
                    }
                    else
                    {
                        canvas.DrawText(tok.Element, cursorX + shadowOx, baselineY + shadowOy, shadowPaint);
                    }
                    canvas.DrawText(tok.Element, cursorX, baselineY, p);
                    cursorX += p.MeasureText(tok.Element);
                }
            }
        }
    }

    private List<RichToken> TokenizeText(string text, string? emojiDir)
    {
        var list = new List<RichToken>();
        var inEmphasis = false;
        var currentGroup = -1;
        var nextGroup = 0;
        var enumerator = StringInfo.GetTextElementEnumerator(text);

        while (enumerator.MoveNext())
        {
            var el = enumerator.GetTextElement();
            if (el == "\r") continue;
            if (el is "【" or "「" or "[" && !inEmphasis)
            {
                inEmphasis = true;
                currentGroup = nextGroup++;
            }

            SKBitmap? emojiBmp = null;
            if (el != "\n" && !string.IsNullOrWhiteSpace(emojiDir) && IsPotentialEmoji(el))
            {
                emojiBmp = TryLoadEmojiBitmap(el, emojiDir);
            }

            list.Add(new RichToken(el, inEmphasis, currentGroup, emojiBmp));

            if (el is "】" or "」" or "]")
            {
                inEmphasis = false;
                currentGroup = -1;
            }
        }

        return list;
    }

    private static List<List<RichToken>> WrapTokens(List<RichToken> tokens, SKPaint paint, float fontSize, float maxWidth)
    {
        var lines = new List<List<RichToken>>();
        var current = new List<RichToken>();
        var width = 0f;

        foreach (var tok in tokens)
        {
            if (tok.Element == "\n")
            {
                lines.Add(current);
                current = [];
                width = 0f;
                continue;
            }

            var w = tok.EmojiBitmap is not null ? fontSize * 1.02f + 2f : paint.MeasureText(tok.Element);
            if (current.Count > 0 && width + w > maxWidth)
            {
                lines.Add(current);
                current = [];
                width = 0f;
            }

            current.Add(tok);
            width += w;
        }

        if (current.Count > 0 || lines.Count == 0)
        {
            lines.Add(current);
        }

        return lines;
    }

    private static float MeasureLineWidth(List<RichToken> line, SKPaint paint, float fontSize)
    {
        var sum = 0f;
        foreach (var tok in line)
        {
            sum += tok.EmojiBitmap is not null ? fontSize * 1.02f + 2f : paint.MeasureText(tok.Element);
        }
        return sum;
    }

    private static bool IsPotentialEmoji(string element)
    {
        foreach (var rune in element.EnumerateRunes())
        {
            var v = rune.Value;
            if (v >= 0x1F000 || (v >= 0x2600 && v <= 0x27BF) || v == 0x20E3)
            {
                return true;
            }
        }
        return false;
    }

    private SKBitmap? TryLoadEmojiBitmap(string element, string emojiDir)
    {
        var codepoints = element.EnumerateRunes().Select(r => r.Value).ToList();
        if (codepoints.Count == 0) return null;

        var fullName = "emoji_u" + string.Join("_", codepoints.Select(cp => cp.ToString("x4"))) + ".png";
        var fullPath = Path.Combine(emojiDir, fullName);
        if (File.Exists(fullPath))
        {
            return LoadBitmap(fullPath);
        }

        // 剥离 FE0F 变体选择符再匹配
        var stripped = codepoints.Where(cp => cp != 0xFE0F).ToList();
        if (stripped.Count > 0 && stripped.Count != codepoints.Count)
        {
            var strippedName = "emoji_u" + string.Join("_", stripped.Select(cp => cp.ToString("x4"))) + ".png";
            var strippedPath = Path.Combine(emojiDir, strippedName);
            if (File.Exists(strippedPath))
            {
                return LoadBitmap(strippedPath);
            }
        }

        return null;
    }

    private static List<NameTextSegment> BuildNameSegments(CharacterProfile? ch)
    {
        if (ch is null) return [];
        if (ch.NameSegments.Count > 0) return ch.NameSegments;
        return Manosaba.Core.Services.NameSegmentFormatter.BuildDefaultSegments(ch.FullName, ch.NameColorHex);
    }

    private SKBitmap? LoadBitmap(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        return _bitmapCache.GetOrAdd(path, p => SKBitmap.Decode(p));
    }

    private SKTypeface LoadTypeface(string? fontPath)
    {
        if (!string.IsNullOrWhiteSpace(fontPath) && File.Exists(fontPath))
        {
            return _typefaceCache.GetOrAdd(fontPath, p => SKTypeface.FromFile(p) ?? SKTypeface.Default);
        }
        return SKTypeface.Default;
    }

    private static SKColor ParseHexColor(string? hex, SKColor fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        return SKColor.TryParse(hex.Trim(), out var parsed) ? parsed : fallback;
    }

    private static bool IsDarkColor(SKColor c) =>
        (0.299 * c.Red + 0.587 * c.Green + 0.114 * c.Blue) < 48.0;

    public void ClearCache()
    {
        foreach (var bmp in _bitmapCache.Values)
        {
            bmp.Dispose();
        }
        _bitmapCache.Clear();
    }

    public void Dispose()
    {
        ClearCache();
        foreach (var tf in _typefaceCache.Values)
        {
            tf.Dispose();
        }
        _typefaceCache.Clear();
    }
}
