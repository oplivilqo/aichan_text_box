using System.Globalization;
using Manosaba.Core.Models;
using YamlDotNet.Serialization;

namespace Manosaba.Core.Services;

public sealed class StyleRepository
{
    private readonly string _configRoot;
    private readonly IDeserializer _deserializer;

    public StyleRepository(string assetsRoot)
    {
        var repoRoot = Path.GetDirectoryName(assetsRoot) ?? AppContext.BaseDirectory;
        _configRoot = Path.Combine(repoRoot, "config");
        _deserializer = new DeserializerBuilder().Build();
    }

    public IReadOnlyDictionary<string, StyleDefinition> LoadAllStyles()
    {
        var path = Path.Combine(_configRoot, "styles.yml");
        if (!File.Exists(path))
        {
            path = Path.Combine(_configRoot, "defaultstyle.yml");
        }

        var result = new Dictionary<string, StyleDefinition>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path))
        {
            result["default"] = CreateFallbackDefaultStyle();
            return result;
        }

        try
        {
            var yaml = File.ReadAllText(path);
            var root = _deserializer.Deserialize<Dictionary<object, object>>(yaml);
            if (root is not null)
            {
                foreach (var (keyObj, valObj) in root)
                {
                    var name = keyObj?.ToString();
                    if (string.IsNullOrWhiteSpace(name) || valObj is not Dictionary<object, object> map)
                    {
                        continue;
                    }

                    result[name] = ParseStyle(name, map);
                }
            }
        }
        catch
        {
            // 损坏时回退默认样式
        }

        if (result.TryGetValue("default", out var defaultStyle))
        {
            return new Dictionary<string, StyleDefinition>(StringComparer.OrdinalIgnoreCase)
            {
                ["default"] = defaultStyle
            };
        }

        return new Dictionary<string, StyleDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            ["default"] = CreateFallbackDefaultStyle()
        };
    }

    private static StyleDefinition ParseStyle(string name, Dictionary<object, object> map)
    {
        var style = new StyleDefinition
        {
            Name = name,
            AspectRatio = GetStr(map, "aspect_ratio", "3:1"),
            FontFamily = GetStr(map, "font_family", "font3"),
            FontSize = GetFloat(map, "font_size", 152f),
            TextColor = GetStr(map, "text_color", "#FFFFFF"),
            BracketColor = GetStr(map, "bracket_color", "#EF4F54"),
            UseCharacterColor = GetBool(map, "use_character_color", false),
            TextAlign = GetStr(map, "text_align", "top-left"),
            ShadowColor = GetStr(map, "shadow_color", "#000000"),
            ShadowOffsetX = GetFloat(map, "shadow_offset_x", 0f),
            ShadowOffsetY = GetFloat(map, "shadow_offset_y", 0f),
            TextboxX = GetInt(map, "textbox_x", 760),
            TextboxY = GetInt(map, "textbox_y", 355),
            TextboxWidth = GetInt(map, "textbox_width", 1579),
            TextboxHeight = GetInt(map, "textbox_height", 445)
        };

        if (map.TryGetValue("paste_image_settings", out var pasteObj) && pasteObj is Dictionary<object, object> pm)
        {
            style.PasteImage = new PasteImageSettings
            {
                Enabled = GetStr(pm, "enabled", "off"),
                Align = GetStr(pm, "align", "middle-center"),
                FillMode = GetStr(pm, "fill_mode", "fit"),
                X = GetInt(pm, "x", 1500),
                Y = GetInt(pm, "y", 200),
                Width = GetInt(pm, "width", 800),
                Height = GetInt(pm, "height", 800)
            };
        }

        if (map.TryGetValue("image_components", out var compsObj) && compsObj is List<object> comps)
        {
            foreach (var compMap in comps.OfType<Dictionary<object, object>>())
            {
                style.Components.Add(new StyleComponent
                {
                    Type = GetStr(compMap, "type", "extra"),
                    Name = GetStr(compMap, "name", string.Empty),
                    Layer = GetInt(compMap, "layer", 0),
                    Enabled = GetBool(compMap, "enabled", true),
                    Overlay = GetOptionalStr(compMap, "overlay"),
                    Align = GetStr(compMap, "align", "top-left"),
                    FillMode = GetStr(compMap, "fill_mode", "width"),
                    OffsetX = GetFloat(compMap, "offset_x", 0f),
                    OffsetY = GetFloat(compMap, "offset_y", 0f),
                    Scale = GetFloat(compMap, "scale", 1.0f),
                    CharacterName = GetOptionalStr(compMap, "character_name"),
                    EmotionIndex = compMap.ContainsKey("emotion_index") ? GetInt(compMap, "emotion_index", 1) : null,
                    UseFixedCharacter = GetBool(compMap, "use_fixed_character", false),
                    UseFixedBackground = GetBool(compMap, "use_fixed_background", false),
                    Text = GetOptionalStr(compMap, "text"),
                    FontFamily = GetOptionalStr(compMap, "font_family"),
                    FontSize = GetFloat(compMap, "font_size", 60f),
                    TextColor = GetStr(compMap, "text_color", "#FFFFFF"),
                    ShadowColor = GetStr(compMap, "shadow_color", "#000000"),
                    ShadowOffsetX = GetFloat(compMap, "shadow_offset_x", 0f),
                    ShadowOffsetY = GetFloat(compMap, "shadow_offset_y", 0f),
                    MaxWidth = GetFloat(compMap, "max_width", 500f)
                });
            }

            style.Components.Sort((a, b) => a.Layer.CompareTo(b.Layer));
        }

        return style;
    }

    private static StyleDefinition CreateFallbackDefaultStyle() => new()
    {
        Name = "default",
        AspectRatio = "3:1",
        FontSize = 152f,
        Components =
        [
            new StyleComponent { Type = "background", Name = "背景", Layer = 0, Align = "bottom-center", FillMode = "width" },
            new StyleComponent { Type = "extra", Name = "底部文本框", Layer = 1, Align = "bottom-center", Overlay = "文本框1.webp" },
            new StyleComponent { Type = "character", Name = "角色立绘", Layer = 2, Align = "bottom-left", OffsetY = 50, Scale = 1.6f },
            new StyleComponent { Type = "namebox", Name = "角色名称", Layer = 3, Align = "bottom-left", OffsetX = 450, OffsetY = -400, Scale = 1.2f, Overlay = "名字框.webp" }
        ]
    };

    private static string GetStr(Dictionary<object, object> m, string k, string def) =>
        m.TryGetValue(k, out var v) && v is not null ? v.ToString() ?? def : def;

    private static string? GetOptionalStr(Dictionary<object, object> m, string k) =>
        m.TryGetValue(k, out var v) ? v?.ToString() : null;

    private static bool GetBool(Dictionary<object, object> m, string k, bool def) =>
        m.TryGetValue(k, out var v) && v is not null && bool.TryParse(v.ToString(), out var b) ? b : def;

    private static int GetInt(Dictionary<object, object> m, string k, int def) =>
        m.TryGetValue(k, out var v) && v is not null && int.TryParse(v.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var i) ? i : def;

    private static float GetFloat(Dictionary<object, object> m, string k, float def) =>
        m.TryGetValue(k, out var v) && v is not null && float.TryParse(v.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var f) ? f : def;
}
