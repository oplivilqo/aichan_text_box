namespace Manosaba.Core.Models;

public sealed class PasteImageSettings
{
    public string Enabled { get; set; } = "off"; // off / mixed / always
    public string Align { get; set; } = "middle-center";
    public string FillMode { get; set; } = "fit"; // fit / width / height
    public int X { get; set; } = 1500;
    public int Y { get; set; } = 200;
    public int Width { get; set; } = 800;
    public int Height { get; set; } = 800;
}

public sealed class StyleComponent
{
    public string Type { get; set; } = "extra"; // background / character / namebox / extra / text
    public string Name { get; set; } = string.Empty;
    public int Layer { get; set; }
    public bool Enabled { get; set; } = true;
    public string? Overlay { get; set; }
    public string Align { get; set; } = "top-left";
    public string FillMode { get; set; } = "width";
    public float OffsetX { get; set; }
    public float OffsetY { get; set; }
    public float Scale { get; set; } = 1.0f;

    // character 专属
    public string? CharacterName { get; set; }
    public int? EmotionIndex { get; set; }
    public bool UseFixedCharacter { get; set; }

    // background 专属
    public bool UseFixedBackground { get; set; }

    // text 组件专属
    public string? Text { get; set; }
    public string? FontFamily { get; set; }
    public float FontSize { get; set; } = 60f;
    public string TextColor { get; set; } = "#FFFFFF";
    public string ShadowColor { get; set; } = "#000000";
    public float ShadowOffsetX { get; set; }
    public float ShadowOffsetY { get; set; }
    public float MaxWidth { get; set; } = 500f;
}

public sealed class StyleDefinition
{
    public string Name { get; set; } = "default";
    public string AspectRatio { get; set; } = "3:1";
    public string FontFamily { get; set; } = "font3";
    public float FontSize { get; set; } = 152f;
    public string TextColor { get; set; } = "#FFFFFF";
    public string BracketColor { get; set; } = "#EF4F54";
    public bool UseCharacterColor { get; set; } = false;
    public string TextAlign { get; set; } = "top-left";
    public string ShadowColor { get; set; } = "#000000";
    public float ShadowOffsetX { get; set; } = 2f;
    public float ShadowOffsetY { get; set; } = 2f;

    public int TextboxX { get; set; } = 760;
    public int TextboxY { get; set; } = 355;
    public int TextboxWidth { get; set; } = 1579;
    public int TextboxHeight { get; set; } = 445;

    public PasteImageSettings PasteImage { get; set; } = new();
    public List<StyleComponent> Components { get; set; } = [];
}
