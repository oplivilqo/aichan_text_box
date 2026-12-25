using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Manosaba.Core.Services;
using Manosaba.Rendering;

namespace Manosaba.App.ViewModels;

public sealed record CharacterOption(string Id, string DisplayName);
public sealed record ExpressionOption(int ListIndex, string DisplayName);
public sealed record BackgroundOption(int Index, string DisplayName);

public enum QuickSwitchTarget
{
    Character,
    Expression,
    Background
}

public partial class MainWindowViewModel : ObservableObject
{
    private readonly AppController _controller;
    private readonly SkiaTextboxRenderer _renderer;
    private readonly ISentimentAnalyzer _sentimentAnalyzer;
    private readonly SettingsStore _settingsStore;
    private bool _suppressUpdates;

    public ObservableCollection<CharacterOption> Characters { get; } = [];
    public ObservableCollection<string> EmotionFilters { get; } = [];
    public ObservableCollection<ExpressionOption> Expressions { get; } = [];
    public ObservableCollection<BackgroundOption> Backgrounds { get; } = [];
    public ObservableCollection<string> Styles { get; } = [];
    public ObservableCollection<string> AvailableAiModels { get; } = [];
    public IReadOnlyList<string> CutModes { get; } = ["全选剪切", "选中剪切", "整行剪切"];
    public IReadOnlyList<string> OutputFormats { get; } = ["jpeg", "webp", "png"];

    [ObservableProperty] private CharacterOption? _selectedCharacter;
    [ObservableProperty] private string _selectedEmotionFilter = "全部";
    [ObservableProperty] private ExpressionOption? _selectedExpression;
    [ObservableProperty] private BackgroundOption? _selectedBackground;
    [ObservableProperty] private string _selectedStyleName = "default";
    [ObservableProperty] private double _fontSize = 152;
    [ObservableProperty] private bool _useSolidBackground;
    [ObservableProperty] private string _solidBackgroundHex = "#1E1F29";

    [ObservableProperty] private bool _globalEnabled;
    [ObservableProperty] private bool _backgroundRotationEnabled;
    [ObservableProperty] private bool _expressionRotationEnabled;
    [ObservableProperty] private bool _sentimentMatchingEnabled;
    [ObservableProperty] private bool _whitelistEnabled;
    [ObservableProperty] private bool _autoPasteImage;
    [ObservableProperty] private bool _autoSendEnter;
    [ObservableProperty] private string _cutMode = "全选剪切";
    [ObservableProperty] private bool _pixelReductionEnabled;
    [ObservableProperty] private string _outputFormat = "jpeg";
    [ObservableProperty] private int _outputQuality = 85;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutputResolutionText))]
    private int _outputWidth = 959;

    public string OutputResolutionText
    {
        get
        {
            var w = Math.Clamp(OutputWidth, 640, 2560);
            var h = Math.Max(1, (int)Math.Round(w * 854.0 / 2560.0));
            var pct = (int)Math.Round(w * 100.0 / 2560.0);
            return $"输出分辨率：{w} × {h}（{pct}%，同比缩放）";
        }
    }

    [ObservableProperty] private string _aiBaseUrl = string.Empty;
    [ObservableProperty] private string _aiApiKey = string.Empty;
    [ObservableProperty] private string _aiModel = string.Empty;
    [ObservableProperty] private string _aiTestStatus = "未测试";

    [ObservableProperty] private string _previewText = "请输入文本[测试]";
    [ObservableProperty] private Bitmap? _previewBitmap;
    [ObservableProperty] private string _statusText = "就绪";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuickSwitchHint))]
    private QuickSwitchTarget _activeQuickSwitchTarget = QuickSwitchTarget.Background;

    public string QuickSwitchHint => ActiveQuickSwitchTarget switch
    {
        QuickSwitchTarget.Character => "快捷切换：角色（←/→ 或 预览图滚轮）",
        QuickSwitchTarget.Expression => "快捷切换：表情（←/→ 或 预览图滚轮）",
        _ => "快捷切换：背景（←/→ 或 预览图滚轮）"
    };

    public bool NeedsAiSentimentWarning => !_controller.Settings.AiSentimentWarningAcknowledged;

    public void AcknowledgeAiSentimentWarning()
    {
        _controller.Settings.AiSentimentWarningAcknowledged = true;
        SaveSettings();
    }

    public void StepActiveTarget(int delta)
    {
        if (delta == 0) return;
        switch (ActiveQuickSwitchTarget)
        {
            case QuickSwitchTarget.Character when Characters.Count > 1:
            {
                var idx = SelectedCharacter is null ? 0 : Characters.IndexOf(SelectedCharacter);
                if (idx < 0) idx = 0;
                var next = ((idx + delta) % Characters.Count + Characters.Count) % Characters.Count;
                SelectedCharacter = Characters[next];
                break;
            }
            case QuickSwitchTarget.Expression when Expressions.Count > 1:
            {
                var idx = SelectedExpression is null ? 0 : Expressions.IndexOf(SelectedExpression);
                if (idx < 0) idx = 0;
                var next = ((idx + delta) % Expressions.Count + Expressions.Count) % Expressions.Count;
                SelectedExpression = Expressions[next];
                break;
            }
            case QuickSwitchTarget.Background when !UseSolidBackground && Backgrounds.Count > 1:
            {
                var idx = SelectedBackground is null ? 0 : Backgrounds.IndexOf(SelectedBackground);
                if (idx < 0) idx = 0;
                var next = ((idx + delta) % Backgrounds.Count + Backgrounds.Count) % Backgrounds.Count;
                SelectedBackground = Backgrounds[next];
                break;
            }
        }
    }

    public MainWindowViewModel(
        AppController controller,
        SkiaTextboxRenderer renderer,
        ISentimentAnalyzer sentimentAnalyzer,
        SettingsStore settingsStore)
    {
        _controller = controller;
        _renderer = renderer;
        _sentimentAnalyzer = sentimentAnalyzer;
        _settingsStore = settingsStore;

        LoadInitialOptions();
        RefreshPreview();
    }

    private void LoadInitialOptions()
    {
        _suppressUpdates = true;
        try
        {
            Characters.Clear();
            foreach (var ch in _controller.Characters)
            {
                Characters.Add(new CharacterOption(ch.Id, $"{ch.FullName} ({ch.Id})"));
            }

            Backgrounds.Clear();
            for (var i = 0; i < _controller.Backgrounds.Count; i++)
            {
                var name = Path.GetFileNameWithoutExtension(_controller.Backgrounds[i]);
                Backgrounds.Add(new BackgroundOption(i, $"{i + 1:D2} - {name}"));
            }

            Styles.Clear();
            foreach (var styleName in _controller.Styles.Keys)
            {
                Styles.Add(styleName);
            }

            var s = _controller.Settings;
            GlobalEnabled = s.GlobalEnabled;
            BackgroundRotationEnabled = s.BackgroundRotationEnabled;
            ExpressionRotationEnabled = s.ExpressionRotationEnabled;
            SentimentMatchingEnabled = s.SentimentMatchingEnabled;
            WhitelistEnabled = s.WhitelistEnabled;
            AutoPasteImage = s.AutoPasteImage;
            AutoSendEnter = s.AutoSendEnter;
            CutMode = s.CutMode;
            PixelReductionEnabled = s.PixelReductionEnabled;
            OutputFormat = s.OutputFormat;
            OutputQuality = s.OutputQuality;
            OutputWidth = s.OutputWidth;
            SelectedStyleName = s.SelectedStyleName;
            FontSize = s.FontSize;
            UseSolidBackground = s.UseSolidBackground;
            SolidBackgroundHex = s.SolidBackgroundHex;
            SelectedEmotionFilter = s.SelectedEmotionFilter;

            AiBaseUrl = s.Ai.BaseUrl;
            AiApiKey = s.Ai.ApiKey;
            AiModel = s.Ai.Model;

            SelectedCharacter = Characters.FirstOrDefault(c => c.Id == s.SelectedCharacterId)
                                ?? Characters.FirstOrDefault();
            SelectedBackground = Backgrounds.ElementAtOrDefault(s.SelectedBackgroundIndex);
            RebuildExpressions();
        }
        finally
        {
            _suppressUpdates = false;
        }
    }

    public void ReloadCharactersAndSelect(string characterId)
    {
        _suppressUpdates = true;
        try
        {
            Characters.Clear();
            foreach (var ch in _controller.Characters)
            {
                Characters.Add(new CharacterOption(ch.Id, $"{ch.FullName} ({ch.Id})"));
            }

            SelectedCharacter = Characters.FirstOrDefault(c => c.Id == characterId)
                                ?? Characters.FirstOrDefault();
            RebuildExpressions();
        }
        finally
        {
            _suppressUpdates = false;
        }
        RefreshPreview();
    }

    public void SyncFromController()
    {
        _suppressUpdates = true;
        try
        {
            var s = _controller.Settings;
            GlobalEnabled = s.GlobalEnabled;
            BackgroundRotationEnabled = s.BackgroundRotationEnabled;
            ExpressionRotationEnabled = s.ExpressionRotationEnabled;
            SentimentMatchingEnabled = s.SentimentMatchingEnabled;
            SelectedCharacter = Characters.FirstOrDefault(c => c.Id == s.SelectedCharacterId) ?? SelectedCharacter;
            SelectedBackground = Backgrounds.ElementAtOrDefault(s.SelectedBackgroundIndex);
            RebuildExpressions();
        }
        finally
        {
            _suppressUpdates = false;
        }

        RefreshPreview();
    }

    private void RebuildExpressions()
    {
        EmotionFilters.Clear();
        foreach (var f in _controller.GetAvailableEmotionFilters())
        {
            EmotionFilters.Add(f);
        }
        SelectedEmotionFilter = EmotionFilters.Contains(_controller.Settings.SelectedEmotionFilter)
            ? _controller.Settings.SelectedEmotionFilter
            : "全部";

        Expressions.Clear();
        var ch = _controller.CurrentCharacter;
        if (ch is null)
        {
            SelectedExpression = null;
            return;
        }

        var filtered = _controller.GetFilteredExpressions();
        foreach (var expr in filtered)
        {
            var realIdx = ch.Expressions.IndexOf(expr);
            var tag = string.IsNullOrWhiteSpace(expr.EmotionTag) ? "未标注情绪" : expr.EmotionTag;
            Expressions.Add(new ExpressionOption(realIdx, $"#{expr.Index} ({tag})"));
        }

        SelectedExpression = Expressions.FirstOrDefault(e => e.ListIndex == _controller.Settings.SelectedExpressionIndex)
                             ?? Expressions.FirstOrDefault();
    }

    partial void OnSelectedCharacterChanged(CharacterOption? value)
    {
        if (_suppressUpdates || value is null) return;
        _suppressUpdates = true;
        try
        {
            _controller.SelectCharacter(value.Id);
            RebuildExpressions();
        }
        finally
        {
            _suppressUpdates = false;
        }
        SaveSettings();
        RefreshPreview();
    }

    partial void OnSelectedEmotionFilterChanged(string value)
    {
        if (_suppressUpdates || string.IsNullOrWhiteSpace(value)) return;
        _suppressUpdates = true;
        try
        {
            _controller.SetEmotionFilter(value);
            RebuildExpressions();
        }
        finally
        {
            _suppressUpdates = false;
        }
        SaveSettings();
        RefreshPreview();
    }

    partial void OnSelectedStyleNameChanged(string value)
    {
        if (_suppressUpdates || string.IsNullOrWhiteSpace(value)) return;
        _controller.SelectStyle(value);
        SaveSettings();
        RefreshPreview();
    }

    partial void OnFontSizeChanged(double value)
    {
        if (_suppressUpdates) return;
        _controller.SetFontSize((float)value);
        SaveSettings();
        RefreshPreview();
    }

    partial void OnUseSolidBackgroundChanged(bool value)
    {
        if (_suppressUpdates) return;
        _controller.SetSolidBackground(value, SolidBackgroundHex);
        SaveSettings();
        RefreshPreview();
    }

    partial void OnSolidBackgroundHexChanged(string value)
    {
        if (_suppressUpdates) return;
        _controller.SetSolidBackground(UseSolidBackground, value);
        SaveSettings();
        if (UseSolidBackground) RefreshPreview();
    }

    partial void OnSelectedExpressionChanged(ExpressionOption? value)
    {
        if (_suppressUpdates || value is null) return;
        _controller.SelectExpression(value.ListIndex);
        SaveSettings();
        RefreshPreview();
    }

    partial void OnSelectedBackgroundChanged(BackgroundOption? value)
    {
        if (_suppressUpdates || value is null) return;
        _controller.SelectBackground(value.Index);
        SaveSettings();
        RefreshPreview();
    }

    partial void OnGlobalEnabledChanged(bool value)
    {
        if (_suppressUpdates) return;
        _controller.SetGlobalEnabled(value);
        SaveSettings();
    }

    partial void OnBackgroundRotationEnabledChanged(bool value)
    {
        if (_suppressUpdates) return;
        _controller.SetBackgroundRotation(value);
        SaveSettings();
    }

    partial void OnExpressionRotationEnabledChanged(bool value)
    {
        if (_suppressUpdates) return;
        _controller.SetExpressionRotation(value);
        SaveSettings();
    }

    partial void OnSentimentMatchingEnabledChanged(bool value)
    {
        if (_suppressUpdates) return;
        _controller.SetSentimentMatching(value);
        SaveSettings();
    }

    partial void OnWhitelistEnabledChanged(bool value)
    {
        if (_suppressUpdates) return;
        _controller.Settings.WhitelistEnabled = value;
        SaveSettings();
    }

    partial void OnAutoPasteImageChanged(bool value)
    {
        if (_suppressUpdates) return;
        _controller.Settings.AutoPasteImage = value;
        SaveSettings();
    }

    partial void OnAutoSendEnterChanged(bool value)
    {
        if (_suppressUpdates) return;
        _controller.Settings.AutoSendEnter = value;
        SaveSettings();
    }

    partial void OnCutModeChanged(string value)
    {
        if (_suppressUpdates) return;
        _controller.Settings.CutMode = value;
        SaveSettings();
    }

    partial void OnPixelReductionEnabledChanged(bool value)
    {
        if (_suppressUpdates) return;
        _controller.Settings.PixelReductionEnabled = value;
        SaveSettings();
    }

    partial void OnOutputFormatChanged(string value)
    {
        if (_suppressUpdates || string.IsNullOrWhiteSpace(value)) return;
        _controller.ConfigureCompression(format: value);
        SaveSettings();
    }

    partial void OnOutputQualityChanged(int value)
    {
        if (_suppressUpdates) return;
        _controller.ConfigureCompression(quality: value);
        SaveSettings();
    }

    partial void OnOutputWidthChanged(int value)
    {
        if (_suppressUpdates) return;
        _controller.ConfigureCompression(outputWidth: value);
        SaveSettings();
    }

    partial void OnAiBaseUrlChanged(string value)
    {
        if (_suppressUpdates) return;
        _controller.Settings.Ai.BaseUrl = value.Trim();
        SaveSettings();
    }

    partial void OnAiApiKeyChanged(string value)
    {
        if (_suppressUpdates) return;
        _controller.Settings.Ai.ApiKey = value.Trim();
        SaveSettings();
    }

    partial void OnAiModelChanged(string value)
    {
        if (_suppressUpdates) return;
        _controller.Settings.Ai.Model = value.Trim();
        SaveSettings();
    }

    partial void OnPreviewTextChanged(string value)
    {
        if (_suppressUpdates) return;
        RefreshPreview();
    }

    [RelayCommand]
    private async Task TestAiConnectionAsync()
    {
        AiTestStatus = "正在连接 /models ...";
        var res = await _sentimentAnalyzer.TestConnectionAsync(_controller.Settings.Ai);
        if (!res.Success)
        {
            AiTestStatus = $"失败: {res.ErrorMessage}";
            return;
        }

        AvailableAiModels.Clear();
        foreach (var m in res.Models)
        {
            AvailableAiModels.Add(m);
        }

        if (string.IsNullOrWhiteSpace(AiModel) && res.Models.Count > 0)
        {
            AiModel = res.Models[0];
        }

        AiTestStatus = res.Models.Count > 0
            ? $"连接成功（发现 {res.Models.Count} 个模型）"
            : "连接成功";
    }

    private void SaveSettings() => _settingsStore.Save(_controller.Settings);

    public void RefreshPreview()
    {
        var sw = Stopwatch.StartNew();
        var request = _controller.BuildPreviewRequest(PreviewText);
        var pngBytes = _renderer.RenderToPngBytes(request, maxOutputWidth: 1920);
        sw.Stop();

        using var ms = new MemoryStream(pngBytes);
        var nextBitmap = new Bitmap(ms);
        var oldBitmap = PreviewBitmap;
        PreviewBitmap = nextBitmap;
        oldBitmap?.Dispose();

        var ch = _controller.CurrentCharacter;
        var sentimentHint = ch is { SupportsSentimentMatching: true }
            ? "支持情绪匹配"
            : "单图或未标注情绪（自动跳过情绪匹配）";

        var trigger = _controller.Settings.Keymap.GetValueOrDefault("start_generate", "<ctrl>+e");
        StatusText = $"Skia 渲染 {sw.ElapsedMilliseconds} ms | 角色: {ch?.FullName ?? "无"} | {sentimentHint} | 发送热键: {trigger}";
    }
}
