using Manosaba.Core.Models;

namespace Manosaba.Core.Services;

/// <summary>
/// 无 UI 依赖的核心控制层：
/// GUI、全局热键以及未来的 AstrBot HTTP/WS 接口全部统一调用本类。
/// </summary>
public sealed class AppController
{
    private readonly CharacterRepository _repository;
    private readonly StyleRepository _styleRepository;
    private readonly ISentimentAnalyzer _sentimentAnalyzer;
    private readonly Random _random;
    private int _accentColorCursor;

    public int AccentColorCursor => _accentColorCursor;

    public AppSettings Settings { get; }
    public IReadOnlyList<CharacterProfile> Characters { get; private set; } = [];
    public IReadOnlyList<string> Backgrounds { get; private set; } = [];
    public IReadOnlyDictionary<string, StyleDefinition> Styles { get; private set; } = new Dictionary<string, StyleDefinition>();

    public event Action? StateChanged;

    public AppController(
        CharacterRepository repository,
        ISentimentAnalyzer? sentimentAnalyzer = null,
        AppSettings? settings = null,
        Random? random = null)
    {
        _repository = repository;
        _styleRepository = new StyleRepository(repository.AssetsRoot);
        _sentimentAnalyzer = sentimentAnalyzer ?? new OpenAiSentimentAnalyzer();
        Settings = settings ?? new AppSettings();
        _random = random ?? Random.Shared;

        // 若历史配置字号小于 152，按默认规则归一到 152（仅当非法 <=0 时也兜底）
        if (Settings.FontSize <= 0f)
        {
            Settings.FontSize = 152f;
        }

        ReloadAssets();
    }

    public void ReloadAssets()
    {
        Characters = _repository.LoadAllCharacters();
        Backgrounds = _repository.LoadBackgroundPaths();
        Styles = _styleRepository.LoadAllStyles();

        if (Characters.Count > 0 && Characters.All(c => c.Id != Settings.SelectedCharacterId))
        {
            Settings.SelectedCharacterId = Characters[0].Id;
            Settings.SelectedExpressionIndex = 0;
        }

        if (Backgrounds.Count > 0)
        {
            Settings.SelectedBackgroundIndex = Math.Clamp(Settings.SelectedBackgroundIndex, 0, Backgrounds.Count - 1);
        }

        if (Styles.Count > 0 && !Styles.ContainsKey(Settings.SelectedStyleName))
        {
            Settings.SelectedStyleName = Styles.ContainsKey("default") ? "default" : Styles.Keys.First();
        }

        NotifyStateChanged();
    }

    public CharacterProfile? CurrentCharacter =>
        Characters.FirstOrDefault(c => c.Id == Settings.SelectedCharacterId) ?? Characters.FirstOrDefault();

    public StyleDefinition? CurrentStyle =>
        Styles.TryGetValue(Settings.SelectedStyleName, out var style) ? style : Styles.Values.FirstOrDefault();

    public IReadOnlyList<string> GetAvailableEmotionFilters()
    {
        var ch = CurrentCharacter;
        var filters = new List<string> { "全部" };
        if (ch is null) return filters;

        var tags = ch.Expressions
            .Where(e => !string.IsNullOrWhiteSpace(e.EmotionTag))
            .Select(e => e.EmotionTag!)
            .Distinct()
            .ToList();
        filters.AddRange(tags);
        return filters;
    }

    public IReadOnlyList<ExpressionEntry> GetFilteredExpressions()
    {
        var ch = CurrentCharacter;
        if (ch is null) return [];

        if (string.IsNullOrWhiteSpace(Settings.SelectedEmotionFilter) || Settings.SelectedEmotionFilter == "全部")
        {
            return ch.Expressions;
        }

        var filtered = ch.Expressions
            .Where(e => string.Equals(e.EmotionTag, Settings.SelectedEmotionFilter, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return filtered.Count > 0 ? filtered : ch.Expressions;
    }

    public ExpressionEntry? CurrentExpression
    {
        get
        {
            var ch = CurrentCharacter;
            if (ch is null || ch.Expressions.Count == 0)
            {
                return null;
            }

            var idx = Math.Clamp(Settings.SelectedExpressionIndex, 0, ch.Expressions.Count - 1);
            return ch.Expressions[idx];
        }
    }

    public string? CurrentBackgroundPath =>
        Backgrounds.Count == 0
            ? null
            : Backgrounds[Math.Clamp(Settings.SelectedBackgroundIndex, 0, Backgrounds.Count - 1)];

    public void SetGlobalEnabled(bool enabled)
    {
        Settings.GlobalEnabled = enabled;
        NotifyStateChanged();
    }

    public void SetSentimentMatching(bool enabled)
    {
        Settings.SentimentMatchingEnabled = enabled;
        NotifyStateChanged();
    }

    public void SetBackgroundRotation(bool enabled)
    {
        Settings.BackgroundRotationEnabled = enabled;
        NotifyStateChanged();
    }

    public void SetExpressionRotation(bool enabled)
    {
        Settings.ExpressionRotationEnabled = enabled;
        NotifyStateChanged();
    }

    public void SetFontSize(float fontSize)
    {
        Settings.FontSize = Math.Clamp(fontSize, 24f, 260f);
        NotifyStateChanged();
    }

    public void SetSolidBackground(bool enabled, string? hex = null)
    {
        Settings.UseSolidBackground = enabled;
        if (!string.IsNullOrWhiteSpace(hex))
        {
            Settings.SolidBackgroundHex = hex.Trim();
        }
        NotifyStateChanged();
    }

    public bool SelectStyle(string styleName)
    {
        if (!Styles.TryGetValue(styleName, out var style))
        {
            return false;
        }

        Settings.SelectedStyleName = style.Name;
        Settings.AspectRatio = style.AspectRatio;
        NotifyStateChanged();
        return true;
    }

    public void SetEmotionFilter(string filter)
    {
        Settings.SelectedEmotionFilter = string.IsNullOrWhiteSpace(filter) ? "全部" : filter;
        var filtered = GetFilteredExpressions();
        var ch = CurrentCharacter;
        if (ch is not null && filtered.Count > 0 && !filtered.Contains(CurrentExpression!))
        {
            Settings.SelectedExpressionIndex = ch.Expressions.IndexOf(filtered[0]);
        }
        NotifyStateChanged();
    }

    public bool SelectCharacter(string characterId)
    {
        if (Characters.All(c => c.Id != characterId))
        {
            return false;
        }

        Settings.SelectedCharacterId = characterId;
        Settings.SelectedEmotionFilter = "全部";
        Settings.SelectedExpressionIndex = 0;
        NotifyStateChanged();
        return true;
    }

    public bool SelectBackground(int index)
    {
        if (index < 0 || index >= Backgrounds.Count)
        {
            return false;
        }

        Settings.SelectedBackgroundIndex = index;
        NotifyStateChanged();
        return true;
    }

    public bool SelectExpression(int index)
    {
        var ch = CurrentCharacter;
        if (ch is null || index < 0 || index >= ch.Expressions.Count)
        {
            return false;
        }

        Settings.SelectedExpressionIndex = index;
        NotifyStateChanged();
        return true;
    }

    public bool StepCharacter(int delta)
    {
        if (Characters.Count == 0) return false;
        var cur = Characters.ToList().FindIndex(c => c.Id == Settings.SelectedCharacterId);
        if (cur < 0) cur = 0;
        var next = (cur + delta % Characters.Count + Characters.Count) % Characters.Count;
        return SelectCharacter(Characters[next].Id);
    }

    public bool StepExpression(int delta)
    {
        var ch = CurrentCharacter;
        if (ch is null || ch.Expressions.Count == 0) return false;
        var pool = GetFilteredExpressions();
        if (pool.Count == 0) return false;
        var curExpr = CurrentExpression;
        var cur = curExpr is null ? 0 : pool.ToList().IndexOf(curExpr);
        if (cur < 0) cur = 0;
        var next = (cur + delta % pool.Count + pool.Count) % pool.Count;
        return SelectExpression(ch.Expressions.IndexOf(pool[next]));
    }

    public bool StepBackground(int delta)
    {
        if (Backgrounds.Count == 0) return false;
        var count = Backgrounds.Count;
        var next = (Settings.SelectedBackgroundIndex + delta % count + count) % count;
        return SelectBackground(next);
    }

    public RenderRequest BuildPreviewRequest(string previewText, byte[]? pastedImageBytes = null)
    {
        return CreateRenderRequest(CurrentCharacter, CurrentExpression, CurrentBackgroundPath, previewText, pastedImageBytes);
    }

    /// <summary>
    /// 实际发送前解析本次使用的背景与表情（支持背景轮换、表情轮换、情感筛选、AI 情绪匹配及自动降级、图文混合）
    /// </summary>
    public async Task<(RenderRequest Request, string? StatusNote)> PrepareSendRequestAsync(
        string text,
        byte[]? pastedImageBytes = null,
        CancellationToken ct = default)
    {
        var character = CurrentCharacter;
        var expression = CurrentExpression;
        var bgPath = CurrentBackgroundPath;
        string? note = null;

        if (!Settings.UseSolidBackground && Settings.BackgroundRotationEnabled && Backgrounds.Count > 1)
        {
            Settings.SelectedBackgroundIndex = _random.Next(Backgrounds.Count);
            bgPath = Backgrounds[Settings.SelectedBackgroundIndex];
        }

        if (character is not null && character.Expressions.Count > 1)
        {
            if (Settings.SentimentMatchingEnabled && character.SupportsSentimentMatching && !string.IsNullOrWhiteSpace(text))
            {
                var availableEmotions = character.Expressions
                    .Where(e => !string.IsNullOrWhiteSpace(e.EmotionTag))
                    .Select(e => e.EmotionTag!)
                    .Distinct()
                    .ToList();

                var sentiment = await _sentimentAnalyzer.AnalyzeAsync(text, availableEmotions, Settings.Ai, ct);
                if (sentiment.Success && sentiment.Emotion is not null)
                {
                    var matched = character.Expressions
                        .Where(e => string.Equals(e.EmotionTag, sentiment.Emotion, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    if (matched.Count > 0)
                    {
                        expression = matched[_random.Next(matched.Count)];
                        Settings.SelectedExpressionIndex = character.Expressions.IndexOf(expression);
                        note = $"情绪匹配: {sentiment.Emotion}";
                    }
                }
                else
                {
                    note = $"情绪匹配降级: {sentiment.ErrorMessage}";
                }
            }
            else if (Settings.ExpressionRotationEnabled)
            {
                var pool = GetFilteredExpressions();
                if (pool.Count > 0)
                {
                    expression = pool[_random.Next(pool.Count)];
                    Settings.SelectedExpressionIndex = character.Expressions.IndexOf(expression);
                }
            }
        }

        var accentStartIdx = _accentColorCursor;
        if (character?.AccentColorsHex is { Count: >= 2 } accentColors)
        {
            var spanCount = CountEmphasisSpans(text);
            if (spanCount > 0)
            {
                _accentColorCursor = (_accentColorCursor + spanCount) % accentColors.Count;
            }
        }

        NotifyStateChanged();
        return (CreateRenderRequest(character, expression, bgPath, text, pastedImageBytes, accentStartIdx), note);
    }

    private static int CountEmphasisSpans(string? text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var count = 0;
        var inSpan = false;
        foreach (var ch in text)
        {
            if ((ch is '【' or '「' or '[') && !inSpan)
            {
                inSpan = true;
                count++;
            }
            else if (ch is '】' or '」' or ']')
            {
                inSpan = false;
            }
        }
        return count;
    }

    private RenderRequest CreateRenderRequest(
        CharacterProfile? character,
        ExpressionEntry? expression,
        string? backgroundPath,
        string text,
        byte[]? pastedImageBytes,
        int? accentColorStartIndex = null)
    {
        var style = CurrentStyle;
        var ratio = style?.AspectRatio ?? Settings.AspectRatio;

        var (w, h) = ratio switch
        {
            "16:9" => (2560, 1440),
            "5:4" => (2560, 2048),
            _ => (2560, 854)
        };

        var fontName = style?.FontFamily ?? character?.FontName ?? "font3";
        var effectiveFontSize = Settings.FontSize >= 152f
            ? Settings.FontSize
            : MathF.Max(style?.FontSize ?? 152f, 152f);

        return new RenderRequest
        {
            CanvasWidth = w,
            CanvasHeight = h,
            Style = style,
            AssetsRoot = _repository.AssetsRoot,
            EmojiDirectory = Path.Combine(_repository.AssetsRoot, "emoji"),
            UseSolidBackground = Settings.UseSolidBackground,
            SolidBackgroundHex = Settings.SolidBackgroundHex,
            BackgroundPath = backgroundPath,
            TextboxOverlayPath = _repository.ResolveOverlayPath("文本框1.webp"),
            NameboxOverlayPath = _repository.ResolveOverlayPath("名字框.webp"),
            Character = character,
            Expression = expression,
            Text = text,
            PastedImageBytes = pastedImageBytes,
            FontPath = _repository.ResolveFontPath(fontName),
            FontSize = effectiveFontSize,
            DefaultAccentColorHex = style?.BracketColor ?? "#EF4F54",
            AccentColorStartIndex = accentColorStartIndex ?? _accentColorCursor
        };
    }

    private void NotifyStateChanged() => StateChanged?.Invoke();
}
