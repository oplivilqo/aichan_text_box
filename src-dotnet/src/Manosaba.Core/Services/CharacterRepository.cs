using System.Text.RegularExpressions;
using System.Globalization;
using Manosaba.Core.Models;
using YamlDotNet.Serialization;

namespace Manosaba.Core.Services;

public sealed partial class CharacterRepository
{
    private static readonly string[] SupportedImageExtensions = [".webp", ".png", ".jpg", ".jpeg", ".bmp"];

    private readonly string _assetsRoot;
    private readonly IDeserializer _yamlDeserializer;
    private readonly ISerializer _yamlSerializer;

    public CharacterRepository(string assetsRoot)
    {
        _assetsRoot = assetsRoot;
        _yamlDeserializer = new DeserializerBuilder().Build();
        _yamlSerializer = new SerializerBuilder().ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull).Build();
    }

    public string AssetsRoot => _assetsRoot;

    public IReadOnlyList<string> LoadBackgroundPaths()
    {
        var bgDir = Path.Combine(_assetsRoot, "background");
        if (!Directory.Exists(bgDir))
        {
            return [];
        }

        var zhComparer = StringComparer.Create(CultureInfo.GetCultureInfo("zh-CN"), ignoreCase: true);
        return Directory.EnumerateFiles(bgDir)
            .Where(IsSupportedImage)
            .OrderBy(p => Path.GetFileNameWithoutExtension(p), zhComparer)
            .ToList();
    }

    public string? ResolveFontPath(string fontName)
    {
        var fontsDir = Path.Combine(_assetsRoot, "fonts");
        if (!Directory.Exists(fontsDir))
        {
            return null;
        }

        foreach (var ext in new[] { ".otf", ".ttf", ".ttc" })
        {
            var exact = Path.Combine(fontsDir, fontName + ext);
            if (File.Exists(exact))
            {
                return exact;
            }
        }

        return Directory.EnumerateFiles(fontsDir)
            .FirstOrDefault(f => f.EndsWith(".otf", StringComparison.OrdinalIgnoreCase)
                              || f.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase));
    }

    public string? ResolveOverlayPath(string fileName)
    {
        var path = Path.Combine(_assetsRoot, "shader", fileName);
        return File.Exists(path) ? path : null;
    }

    public IReadOnlyList<CharacterProfile> LoadAllCharacters()
    {
        var charaDir = Path.Combine(_assetsRoot, "chara");
        if (!Directory.Exists(charaDir))
        {
            return [];
        }

        var result = new List<CharacterProfile>();
        foreach (var folder in Directory.EnumerateDirectories(charaDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            var metaPath = Path.Combine(folder, "meta.yml");
            if (!File.Exists(metaPath))
            {
                continue;
            }

            try
            {
                var profile = LoadCharacterFromFolder(folder, metaPath);
                if (profile.Expressions.Count > 0)
                {
                    result.Add(profile);
                }
            }
            catch
            {
                // 跳过损坏的角色目录，不阻塞启动
            }
        }

        return result;
    }

    private CharacterProfile LoadCharacterFromFolder(string folder, string metaPath)
    {
        var yamlText = File.ReadAllText(metaPath);
        var raw = _yamlDeserializer.Deserialize<Dictionary<object, object>>(yamlText) ?? [];

        var folderName = Path.GetFileName(folder);
        var id = GetString(raw, "id") ?? folderName;
        var fullName = GetString(raw, "full_name") ?? id;
        var font = GetString(raw, "font") ?? "font3";

        var profile = new CharacterProfile
        {
            Id = id,
            FullName = fullName,
            FolderPath = folder,
            FontName = font,
            NameColorHex = ExtractNameColorHex(raw),
            AccentColorsHex = ExtractAccentColorsHex(raw),
            NameboxOverlay = GetString(raw, "namebox_overlay"),
            TextboxOverlay = GetString(raw, "textbox_overlay"),
            NameSegments = ExtractNameSegments(raw)
        };

        if (raw.TryGetValue("offset", out var offsetObj) && offsetObj is List<object> offsets && offsets.Count >= 2)
        {
            profile.OffsetX = ToFloat(offsets[0], 0f);
            profile.OffsetY = ToFloat(offsets[1], 0f);
        }

        var scale = GetFloat(raw, "scale", 1.0f);
        profile.ScaleX = GetFloat(raw, "scale_x", scale);
        profile.ScaleY = GetFloat(raw, "scale_y", scale);

        if (raw.TryGetValue("crop", out var cropObj) && cropObj is Dictionary<object, object> cropMap)
        {
            var crop = new CropRect
            {
                X = GetFloat(cropMap, "x", 0f),
                Y = GetFloat(cropMap, "y", 0f),
                Width = GetFloat(cropMap, "width", 0f),
                Height = GetFloat(cropMap, "height", 0f)
            };
            if (crop.IsValid)
            {
                profile.Crop = crop;
            }
        }

        // 构建 差分编号 -> 情绪标签 反向映射
        var indexToEmotion = new Dictionary<int, string>();
        if (raw.TryGetValue("emo", out var emoObj) && emoObj is Dictionary<object, object> emoMap)
        {
            foreach (var (k, v) in emoMap)
            {
                var emotionName = k?.ToString();
                if (string.IsNullOrWhiteSpace(emotionName) || v is not List<object> indices)
                {
                    continue;
                }

                foreach (var idxObj in indices)
                {
                    if (int.TryParse(idxObj?.ToString(), out var idx))
                    {
                        indexToEmotion.TryAdd(idx, emotionName);
                    }
                }
            }
        }

        var imageFiles = Directory.EnumerateFiles(folder)
            .Where(IsSupportedImage)
            .Select(path => (Path: path, Index: ExtractImageIndex(Path.GetFileNameWithoutExtension(path))))
            .OrderBy(x => x.Index ?? int.MaxValue)
            .ThenBy(x => x.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        for (var i = 0; i < imageFiles.Count; i++)
        {
            var exprIndex = imageFiles[i].Index ?? (i + 1);
            indexToEmotion.TryGetValue(exprIndex, out var tag);

            profile.Expressions.Add(new ExpressionEntry
            {
                Index = exprIndex,
                ImagePath = imageFiles[i].Path,
                EmotionTag = tag
            });
        }

        return profile;
    }

    public void SaveCharacter(CharacterProfile profile)
    {
        var folder = string.IsNullOrWhiteSpace(profile.FolderPath)
            ? Path.Combine(_assetsRoot, "chara", profile.Id)
            : profile.FolderPath;
        Directory.CreateDirectory(folder);
        profile.FolderPath = folder;

        var doc = new Dictionary<string, object?>
        {
            ["id"] = profile.Id,
            ["full_name"] = profile.FullName,
            ["emotion_count"] = profile.Expressions.Count,
            ["offset"] = new[] { profile.OffsetX, profile.OffsetY },
            ["scale_x"] = profile.ScaleX,
            ["scale_y"] = profile.ScaleY,
            ["font"] = profile.FontName,
            ["name_color"] = profile.NameColorHex
        };

        if (profile.Crop is { IsValid: true } crop)
        {
            doc["crop"] = new Dictionary<string, float>
            {
                ["x"] = crop.X,
                ["y"] = crop.Y,
                ["width"] = crop.Width,
                ["height"] = crop.Height
            };
        }

        var emoGroups = profile.Expressions
            .Where(e => !string.IsNullOrWhiteSpace(e.EmotionTag))
            .GroupBy(e => e.EmotionTag!)
            .ToDictionary(g => g.Key, g => g.Select(e => e.Index).ToList());

        if (emoGroups.Count > 0)
        {
            doc["emo"] = emoGroups;
        }

        var segments = profile.NameSegments.Count > 0
            ? profile.NameSegments
            : NameSegmentFormatter.BuildDefaultSegments(profile.FullName, profile.NameColorHex);

        if (segments.Count > 0)
        {
            var textList = new List<Dictionary<string, object>>();
            foreach (var seg in segments)
            {
                var entry = new Dictionary<string, object>
                {
                    ["text"] = seg.Text,
                    ["font_size"] = (int)MathF.Round(seg.FontSize)
                };
                if (TryParseHexToRgb(seg.FontColorHex, out var rgb))
                {
                    entry["font_color"] = rgb;
                }
                textList.Add(entry);
            }
            doc["text"] = textList;
        }

        var yaml = _yamlSerializer.Serialize(doc);
        File.WriteAllText(Path.Combine(folder, "meta.yml"), yaml);
    }

    private static bool TryParseHexToRgb(string? hex, out int[] rgb)
    {
        rgb = [];
        if (string.IsNullOrWhiteSpace(hex)) return false;
        var s = hex.Trim().TrimStart('#');
        if (s.Length != 6) return false;
        if (int.TryParse(s[0..2], System.Globalization.NumberStyles.HexNumber, null, out var r) &&
            int.TryParse(s[2..4], System.Globalization.NumberStyles.HexNumber, null, out var g) &&
            int.TryParse(s[4..6], System.Globalization.NumberStyles.HexNumber, null, out var b))
        {
            rgb = [r, g, b];
            return true;
        }
        return false;
    }

    /// <summary>
    /// 导入角色差分图到 assets/chara/&lt;id&gt;/ 并保存 meta.yml（供可视化角色管理器调用）
    /// </summary>
    public CharacterProfile ImportAndSaveCharacter(CharacterProfile draft)
    {
        var safeId = SanitizeFolderId(draft.Id);
        if (string.IsNullOrWhiteSpace(safeId))
        {
            safeId = "custom_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
        }

        var folder = Path.Combine(_assetsRoot, "chara", safeId);
        Directory.CreateDirectory(folder);

        var savedExpressions = new List<ExpressionEntry>();
        var singleImage = draft.Expressions.Count <= 1;

        for (var i = 0; i < draft.Expressions.Count; i++)
        {
            var src = draft.Expressions[i];
            if (string.IsNullOrWhiteSpace(src.ImagePath) || !File.Exists(src.ImagePath))
            {
                continue;
            }

            var index = savedExpressions.Count + 1;
            var ext = Path.GetExtension(src.ImagePath);
            if (string.IsNullOrWhiteSpace(ext)) ext = ".png";
            var targetPath = Path.Combine(folder, $"{safeId} ({index}){ext.ToLowerInvariant()}");

            var fullSrc = Path.GetFullPath(src.ImagePath);
            var fullDst = Path.GetFullPath(targetPath);
            if (!string.Equals(fullSrc, fullDst, StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(fullSrc, fullDst, overwrite: true);
            }

            savedExpressions.Add(new ExpressionEntry
            {
                Index = index,
                ImagePath = targetPath,
                // 单图差分强制不保存情绪标签
                EmotionTag = singleImage || string.IsNullOrWhiteSpace(src.EmotionTag) || src.EmotionTag == "不选"
                    ? null
                    : src.EmotionTag
            });
        }

        var saved = new CharacterProfile
        {
            Id = safeId,
            FullName = string.IsNullOrWhiteSpace(draft.FullName) ? safeId : draft.FullName.Trim(),
            FolderPath = folder,
            FontName = string.IsNullOrWhiteSpace(draft.FontName) ? "font3" : draft.FontName,
            NameColorHex = string.IsNullOrWhiteSpace(draft.NameColorHex) ? null : draft.NameColorHex.Trim(),
            NameSegments = draft.NameSegments,
            OffsetX = draft.OffsetX,
            OffsetY = draft.OffsetY,
            ScaleX = draft.ScaleX,
            ScaleY = draft.ScaleY,
            Crop = draft.Crop is { IsValid: true } c ? c : null,
            Expressions = savedExpressions
        };

        SaveCharacter(saved);
        return saved;
    }

    private static string SanitizeFolderId(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(raw.Trim().Where(c => !invalid.Contains(c)).ToArray());
        return cleaned.Replace(' ', '_');
    }

    private static List<NameTextSegment> ExtractNameSegments(Dictionary<object, object> raw)
    {
        var list = new List<NameTextSegment>();
        if (!raw.TryGetValue("text", out var textObj) || textObj is not List<object> segments)
        {
            return list;
        }

        foreach (var seg in segments.OfType<Dictionary<object, object>>())
        {
            var text = GetString(seg, "text");
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            string? colorHex = null;
            if (seg.TryGetValue("font_color", out var colorObj))
            {
                if (colorObj is List<object> rgb && rgb.Count >= 3)
                {
                    var r = Math.Clamp((int)ToFloat(rgb[0], 255), 0, 255);
                    var g = Math.Clamp((int)ToFloat(rgb[1], 255), 0, 255);
                    var b = Math.Clamp((int)ToFloat(rgb[2], 255), 0, 255);
                    colorHex = $"#{r:X2}{g:X2}{b:X2}";
                }
                else if (colorObj is string hexStr && !string.IsNullOrWhiteSpace(hexStr))
                {
                    colorHex = hexStr.Trim();
                }
            }

            List<string>? multiColors = null;
            if (seg.TryGetValue("font_colors", out var multiObj) && multiObj is List<object> colorList)
            {
                var parsed = colorList
                    .Select(c => c?.ToString()?.Trim())
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Cast<string>()
                    .ToList();
                if (parsed.Count >= 2)
                {
                    multiColors = parsed;
                }
            }

            var direction = GetString(seg, "gradient_direction") ?? "diagonal";

            list.Add(new NameTextSegment
            {
                Text = text,
                FontSize = GetFloat(seg, "font_size", 92f),
                FontColorHex = colorHex,
                FontColorsHex = multiColors,
                GradientDirection = direction
            });
        }

        return list;
    }

    private static List<string>? ExtractAccentColorsHex(Dictionary<object, object> raw)
    {
        if (!raw.TryGetValue("accent_colors", out var obj) || obj is not List<object> list)
        {
            return null;
        }

        var colors = list
            .Select(x => x?.ToString()?.Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Cast<string>()
            .ToList();
        return colors.Count >= 2 ? colors : null;
    }

    private static string? ExtractNameColorHex(Dictionary<object, object> raw)
    {
        var direct = GetString(raw, "name_color");
        if (!string.IsNullOrWhiteSpace(direct))
        {
            return direct;
        }

        if (raw.TryGetValue("text", out var textObj) && textObj is List<object> segments)
        {
            foreach (var seg in segments.OfType<Dictionary<object, object>>())
            {
                if (seg.TryGetValue("font_color", out var colorObj) && colorObj is List<object> rgb && rgb.Count >= 3)
                {
                    var r = Math.Clamp((int)ToFloat(rgb[0], 255), 0, 255);
                    var g = Math.Clamp((int)ToFloat(rgb[1], 255), 0, 255);
                    var b = Math.Clamp((int)ToFloat(rgb[2], 255), 0, 255);
                    return $"#{r:X2}{g:X2}{b:X2}";
                }
            }
        }

        return null;
    }

    private static int? ExtractImageIndex(string fileNameWithoutExt)
    {
        var match = TrailingNumberRegex().Match(fileNameWithoutExt);
        return match.Success && int.TryParse(match.Groups[1].Value, out var n) ? n : null;
    }

    private static bool IsSupportedImage(string path) =>
        SupportedImageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    private static string? GetString(Dictionary<object, object> map, string key) =>
        map.TryGetValue(key, out var v) ? v?.ToString() : null;

    private static float GetFloat(Dictionary<object, object> map, string key, float fallback) =>
        map.TryGetValue(key, out var v) ? ToFloat(v, fallback) : fallback;

    private static float ToFloat(object? value, float fallback) =>
        float.TryParse(value?.ToString(), System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : fallback;

    [GeneratedRegex(@"\((\d+)\)\s*$")]
    private static partial Regex TrailingNumberRegex();
}
