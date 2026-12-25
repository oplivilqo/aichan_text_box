using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Manosaba.Core.Models;
using Manosaba.Core.Services;
using Manosaba.Rendering;

namespace Manosaba.App.ViewModels;

public partial class ExpressionDraftItem : ObservableObject
{
    public string ImagePath { get; set; } = string.Empty;
    public string FileName => Path.GetFileName(ImagePath);

    [ObservableProperty] private int _index;
    [ObservableProperty] private string _selectedEmotion = "不选";
    [ObservableProperty] private bool _canSelectEmotion;

    public IReadOnlyList<string> EmotionOptions { get; } =
        ["不选", .. EmotionLabels.Default];
}

public partial class CharacterEditorViewModel : ObservableObject
{
    private readonly AppController _controller;
    private readonly CharacterRepository _repository;
    private readonly SkiaTextboxRenderer _renderer;
    private readonly Action<string> _onSaved;
    private bool _suppressPreview;
    private readonly object _renderLock = new();
    private RenderRequest? _pendingRequest;
    private bool _renderWorkerRunning;

    public ObservableCollection<CharacterOption> ExistingCharacters { get; } = [];
    public ObservableCollection<ExpressionDraftItem> Expressions { get; } = [];

    public IReadOnlyList<string> PresetColors { get; } =
    [
        "#FD91AF", "#EF4F54", "#7AA2F7", "#9ECE6A", "#E0AF68", "#BB9AF7", "#2AC3DE", "#FFFFFF"
    ];

    [ObservableProperty] private CharacterOption? _selectedExisting;
    [ObservableProperty] private string _characterId = string.Empty;
    [ObservableProperty] private string _fullName = string.Empty;

    /// <summary>
    /// 字色默认不选
    /// </summary>
    [ObservableProperty] private bool _useCustomNameColor = false;
    [ObservableProperty] private string _nameColorHex = "#FD91AF";
    [ObservableProperty] private IBrush _nameColorBrush = new SolidColorBrush(Color.Parse("#FD91AF"));

    // 位置与拉伸
    [ObservableProperty] private double _offsetX = 0;
    [ObservableProperty] private double _offsetY = 0;
    [ObservableProperty] private bool _lockAspectRatio = true;
    [ObservableProperty] private double _scaleX = 0.5;
    [ObservableProperty] private double _scaleY = 0.5;

    // 裁剪（百分比 0 ~ 45%，自动换算精确像素 CropRect）
    [ObservableProperty] private bool _enableCrop = false;
    [ObservableProperty] private double _cropLeftPct = 0;
    [ObservableProperty] private double _cropTopPct = 0;
    [ObservableProperty] private double _cropRightPct = 0;
    [ObservableProperty] private double _cropBottomPct = 0;

    [ObservableProperty] private ExpressionDraftItem? _selectedExpression;
    [ObservableProperty] private string _previewSampleText = "你好喵，看看[大小和位置]合不合适？";
    [ObservableProperty] private Bitmap? _previewBitmap;
    [ObservableProperty] private string _statusText = "点「添加差分图」导入立绘，右侧实时查看最终效果";
    [ObservableProperty] private bool _canEditEmotions = false;

    public CharacterEditorViewModel(
        AppController controller,
        CharacterRepository repository,
        SkiaTextboxRenderer renderer,
        Action<string> onSaved)
    {
        _controller = controller;
        _repository = repository;
        _renderer = renderer;
        _onSaved = onSaved;

        LoadExistingList();
        StartNewCharacter();
    }

    private void LoadExistingList()
    {
        ExistingCharacters.Clear();
        foreach (var ch in _controller.Characters)
        {
            ExistingCharacters.Add(new CharacterOption(ch.Id, $"{ch.FullName} ({ch.Id})"));
        }
    }

    [RelayCommand]
    private void StartNewCharacter()
    {
        _suppressPreview = true;
        try
        {
            SelectedExisting = null;
            CharacterId = string.Empty;
            FullName = "AI娘";
            UseCustomNameColor = false;
            NameColorHex = "#FD91AF";
            OffsetX = 0;
            OffsetY = 0;
            LockAspectRatio = true;
            ScaleX = 0.5;
            ScaleY = 0.5;
            EnableCrop = false;
            CropLeftPct = 0;
            CropTopPct = 0;
            CropRightPct = 0;
            CropBottomPct = 0;
            Expressions.Clear();
            SelectedExpression = null;
            UpdateEmotionAvailability();
            StatusText = "新建角色模式：请先点「添加差分图」导入 1 张或多张图片";
        }
        finally
        {
            _suppressPreview = false;
        }
        RefreshPreview();
    }

    partial void OnSelectedExistingChanged(CharacterOption? value)
    {
        if (_suppressPreview || value is null) return;
        var ch = _controller.Characters.FirstOrDefault(c => c.Id == value.Id);
        if (ch is null) return;

        _suppressPreview = true;
        try
        {
            CharacterId = ch.Id;
            FullName = ch.FullName;
            UseCustomNameColor = !string.IsNullOrWhiteSpace(ch.NameColorHex);
            NameColorHex = string.IsNullOrWhiteSpace(ch.NameColorHex) ? "#FD91AF" : ch.NameColorHex;
            OffsetX = ch.OffsetX;
            OffsetY = ch.OffsetY;
            ScaleX = ch.ScaleX;
            ScaleY = ch.ScaleY;
            LockAspectRatio = Math.Abs(ch.ScaleX - ch.ScaleY) < 0.001f;

            Expressions.Clear();
            foreach (var expr in ch.Expressions)
            {
                var item = new ExpressionDraftItem
                {
                    Index = expr.Index,
                    ImagePath = expr.ImagePath,
                    SelectedEmotion = string.IsNullOrWhiteSpace(expr.EmotionTag) ? "不选" : expr.EmotionTag
                };
                item.PropertyChanged += (_, _) => RefreshPreview();
                Expressions.Add(item);
            }

            SelectedExpression = Expressions.FirstOrDefault();

            if (ch.Crop is { IsValid: true } crop && SelectedExpression is not null)
            {
                var dims = _renderer.GetImageDimensions(SelectedExpression.ImagePath);
                if (dims is { Width: > 0, Height: > 0 })
                {
                    EnableCrop = true;
                    CropLeftPct = Math.Clamp(crop.X / dims.Value.Width * 100.0, 0, 45);
                    CropTopPct = Math.Clamp(crop.Y / dims.Value.Height * 100.0, 0, 45);
                    CropRightPct = Math.Clamp((dims.Value.Width - (crop.X + crop.Width)) / dims.Value.Width * 100.0, 0, 45);
                    CropBottomPct = Math.Clamp((dims.Value.Height - (crop.Y + crop.Height)) / dims.Value.Height * 100.0, 0, 45);
                }
            }
            else
            {
                EnableCrop = false;
                CropLeftPct = CropTopPct = CropRightPct = CropBottomPct = 0;
            }

            UpdateEmotionAvailability();
            StatusText = $"正在编辑角色: {ch.FullName}（共 {Expressions.Count} 张差分）";
        }
        finally
        {
            _suppressPreview = false;
        }
        RefreshPreview();
    }

    public void AddExpressionFiles(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;
            var item = new ExpressionDraftItem
            {
                Index = Expressions.Count + 1,
                ImagePath = path,
                SelectedEmotion = "不选"
            };
            item.PropertyChanged += (_, _) => RefreshPreview();
            Expressions.Add(item);
        }

        ReindexExpressions();
        UpdateEmotionAvailability();
        SelectedExpression ??= Expressions.FirstOrDefault();
        StatusText = $"已添加差分，当前共 {Expressions.Count} 张";
        RefreshPreview();
    }

    [RelayCommand]
    private void RemoveSelectedExpression()
    {
        if (SelectedExpression is null) return;
        Expressions.Remove(SelectedExpression);
        ReindexExpressions();
        UpdateEmotionAvailability();
        SelectedExpression = Expressions.FirstOrDefault();
        RefreshPreview();
    }

    [RelayCommand]
    private void PickPresetColor(string hex)
    {
        UseCustomNameColor = true;
        NameColorHex = hex;
    }

    [RelayCommand]
    private void ResetTransform()
    {
        _suppressPreview = true;
        try
        {
            OffsetX = 0;
            OffsetY = 0;
            ScaleX = 0.5;
            ScaleY = 0.5;
        }
        finally
        {
            _suppressPreview = false;
        }
        RefreshPreview();
    }

    [RelayCommand]
    private void ResetCrop()
    {
        _suppressPreview = true;
        try
        {
            EnableCrop = false;
            CropLeftPct = 0;
            CropTopPct = 0;
            CropRightPct = 0;
            CropBottomPct = 0;
        }
        finally
        {
            _suppressPreview = false;
        }
        RefreshPreview();
    }

    [RelayCommand]
    private void SaveCharacter()
    {
        if (Expressions.Count == 0)
        {
            StatusText = "请至少添加 1 张差分图片再保存";
            return;
        }

        if (string.IsNullOrWhiteSpace(FullName))
        {
            StatusText = "请先输入角色名字";
            return;
        }

        var draft = BuildDraftProfile();
        var saved = _repository.ImportAndSaveCharacter(draft);
        _renderer.ClearCache();
        _onSaved(saved.Id);
        LoadExistingList();
        StatusText = $"已保存角色「{saved.FullName}」到 assets/chara/{saved.Id}/meta.yml";
    }

    private void ReindexExpressions()
    {
        for (var i = 0; i < Expressions.Count; i++)
        {
            Expressions[i].Index = i + 1;
        }
    }

    private void UpdateEmotionAvailability()
    {
        CanEditEmotions = Expressions.Count > 1;
        foreach (var item in Expressions)
        {
            item.CanSelectEmotion = CanEditEmotions;
            if (!CanEditEmotions)
            {
                item.SelectedEmotion = "不选";
            }
        }
    }

    partial void OnFullNameChanged(string value) { if (!_suppressPreview) RefreshPreview(); }
    partial void OnUseCustomNameColorChanged(bool value) { if (!_suppressPreview) RefreshPreview(); }
    partial void OnNameColorHexChanged(string value)
    {
        if (Color.TryParse(value?.Trim(), out var c))
        {
            NameColorBrush = new SolidColorBrush(c);
        }
        if (!_suppressPreview) RefreshPreview();
    }

    partial void OnOffsetXChanged(double value) { if (!_suppressPreview) RefreshPreview(); }
    partial void OnOffsetYChanged(double value) { if (!_suppressPreview) RefreshPreview(); }
    partial void OnScaleXChanged(double value)
    {
        if (_suppressPreview) return;
        if (LockAspectRatio && Math.Abs(ScaleY - value) > 0.0001)
        {
            _suppressPreview = true;
            ScaleY = value;
            _suppressPreview = false;
        }
        RefreshPreview();
    }

    partial void OnScaleYChanged(double value)
    {
        if (_suppressPreview) return;
        if (LockAspectRatio && Math.Abs(ScaleX - value) > 0.0001)
        {
            _suppressPreview = true;
            ScaleX = value;
            _suppressPreview = false;
        }
        RefreshPreview();
    }

    partial void OnEnableCropChanged(bool value) { if (!_suppressPreview) RefreshPreview(); }
    partial void OnCropLeftPctChanged(double value) { if (!_suppressPreview) RefreshPreview(); }
    partial void OnCropTopPctChanged(double value) { if (!_suppressPreview) RefreshPreview(); }
    partial void OnCropRightPctChanged(double value) { if (!_suppressPreview) RefreshPreview(); }
    partial void OnCropBottomPctChanged(double value) { if (!_suppressPreview) RefreshPreview(); }
    partial void OnSelectedExpressionChanged(ExpressionDraftItem? value) { if (!_suppressPreview) RefreshPreview(); }
    partial void OnPreviewSampleTextChanged(string value) { if (!_suppressPreview) RefreshPreview(); }

    private CharacterProfile BuildDraftProfile()
    {
        var id = string.IsNullOrWhiteSpace(CharacterId) ? FullName : CharacterId;
        var activeExpr = SelectedExpression ?? Expressions.FirstOrDefault();

        CropRect? crop = null;
        if (EnableCrop && activeExpr is not null)
        {
            var dims = _renderer.GetImageDimensions(activeExpr.ImagePath);
            if (dims is { Width: > 0, Height: > 0 })
            {
                var w = dims.Value.Width;
                var h = dims.Value.Height;
                var left = (float)(w * CropLeftPct / 100.0);
                var top = (float)(h * CropTopPct / 100.0);
                var right = (float)(w * (1.0 - CropRightPct / 100.0));
                var bottom = (float)(h * (1.0 - CropBottomPct / 100.0));
                if (right - left >= 16 && bottom - top >= 16)
                {
                    crop = new CropRect
                    {
                        X = left,
                        Y = top,
                        Width = right - left,
                        Height = bottom - top
                    };
                }
            }
        }

        var firstColor = UseCustomNameColor && !string.IsNullOrWhiteSpace(NameColorHex) ? NameColorHex.Trim() : null;
        return new CharacterProfile
        {
            Id = id,
            FullName = FullName,
            FontName = "font3",
            NameColorHex = firstColor,
            NameSegments = NameSegmentFormatter.BuildDefaultSegments(FullName, firstColor),
            OffsetX = (float)OffsetX,
            OffsetY = (float)OffsetY,
            ScaleX = (float)Math.Clamp(ScaleX, 0.05, 5.0),
            ScaleY = (float)Math.Clamp(ScaleY, 0.05, 5.0),
            Crop = crop,
            Expressions = Expressions.Select(e => new ExpressionEntry
            {
                Index = e.Index,
                ImagePath = e.ImagePath,
                EmotionTag = CanEditEmotions && e.SelectedEmotion != "不选" ? e.SelectedEmotion : null
            }).ToList()
        };
    }

    public void RefreshPreview()
    {
        var draft = BuildDraftProfile();
        var activeExpr = SelectedExpression is not null
            ? draft.Expressions.FirstOrDefault(e => e.Index == SelectedExpression.Index)
            : draft.Expressions.FirstOrDefault();

        var baseReq = _controller.BuildPreviewRequest(PreviewSampleText);
        baseReq.Character = draft;
        baseReq.Expression = activeExpr;

        // 最新帧合并 + 后台线程渲染 + 跳过 PNG 编解码直写 BGRA32，拖动滑块 0ms 阻塞 UI 线程
        bool shouldStart;
        lock (_renderLock)
        {
            _pendingRequest = baseReq;
            shouldStart = !_renderWorkerRunning;
            if (shouldStart)
            {
                _renderWorkerRunning = true;
            }
        }

        if (shouldStart)
        {
            _ = Task.Run(RunPreviewRenderLoop);
        }
    }

    private void RunPreviewRenderLoop()
    {
        while (true)
        {
            RenderRequest? req;
            lock (_renderLock)
            {
                req = _pendingRequest;
                _pendingRequest = null;
                if (req is null)
                {
                    _renderWorkerRunning = false;
                    return;
                }
            }

            try
            {
                // 1280px BGRA32 零编码直出：清晰度远超 900px 窗口，单帧仅 ~4ms
                var (pixels, w, h) = _renderer.RenderToBgra32(req, maxOutputWidth: 1280);
                Dispatcher.UIThread.Post(() =>
                {
                    var wb = new WriteableBitmap(
                        new PixelSize(w, h),
                        new Vector(96, 96),
                        PixelFormat.Bgra8888,
                        AlphaFormat.Opaque);
                    using (var fb = wb.Lock())
                    {
                        Marshal.Copy(pixels, 0, fb.Address, pixels.Length);
                    }
                    var old = PreviewBitmap;
                    PreviewBitmap = wb;
                    old?.Dispose();
                }, DispatcherPriority.Render);
            }
            catch
            {
                // 忽略临时参数切换中的渲染异常
            }
        }
    }
}
