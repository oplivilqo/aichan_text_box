using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Manosaba.App.ViewModels;

namespace Manosaba.App.Views;

public partial class MainWindow : Window
{
    public Func<Window, Task>? OpenCharacterEditorAction { get; set; }

    private readonly DispatcherTimer _dropDownAutoCloseTimer;
    private ComboBox? _openComboBox;
    private int _outsideTickCount;
    private bool _handlingAiWarning;

    public MainWindow()
    {
        InitializeComponent();

        _dropDownAutoCloseTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(150)
        };
        _dropDownAutoCloseTimer.Tick += OnDropDownAutoCloseTick;

        AddHandler(KeyDownEvent, OnWindowPreviewKeyDown, RoutingStrategies.Tunnel);

        WireQuickSwitchCombo(CharacterCombo, QuickSwitchTarget.Character);
        WireQuickSwitchCombo(ExpressionCombo, QuickSwitchTarget.Expression);
        WireQuickSwitchCombo(BackgroundCombo, QuickSwitchTarget.Background);

        AiSentimentToggle.IsCheckedChanged += OnAiSentimentToggleChanged;
    }

    private async void OnAiSentimentToggleChanged(object? sender, RoutedEventArgs e)
    {
        if (_handlingAiWarning) return;
        if (DataContext is not MainWindowViewModel vm) return;
        if (AiSentimentToggle.IsChecked != true || !vm.NeedsAiSentimentWarning) return;

        _handlingAiWarning = true;
        try
        {
            // 先回退为关闭，等用户明确确认后再开启
            vm.SentimentMatchingEnabled = false;
            var confirmed = await ShowAiLatencyWarningDialogAsync();
            if (confirmed)
            {
                vm.AcknowledgeAiSentimentWarning();
                vm.SentimentMatchingEnabled = true;
            }
        }
        finally
        {
            _handlingAiWarning = false;
        }
    }

    private async Task<bool> ShowAiLatencyWarningDialogAsync()
    {
        var result = false;
        var dialog = new Window
        {
            Title = "开启 AI 情绪分析提醒",
            Width = 440,
            Height = 220,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Avalonia.Media.Brush.Parse("#181A24")
        };

        var confirmBtn = new Button
        {
            Content = "仍然开启",
            MinWidth = 92,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center
        };
        confirmBtn.Classes.Add("accent");
        confirmBtn.Click += (_, _) =>
        {
            result = true;
            dialog.Close();
        };

        var cancelBtn = new Button
        {
            Content = "取消",
            MinWidth = 84,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center
        };
        cancelBtn.Click += (_, _) => dialog.Close();

        var btnRow = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Spacing = 10,
            Children = { cancelBtn, confirmBtn }
        };

        var content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 14,
            Children =
            {
                new TextBlock
                {
                    Text = "注意：AI 情绪分析会显著增加发图延迟",
                    FontSize = 15,
                    FontWeight = Avalonia.Media.FontWeight.Bold,
                    Foreground = Avalonia.Media.Brush.Parse("#F4F6FF")
                },
                new TextBlock
                {
                    Text = "开启后，每次发图前都会额外调用一次大模型接口判断情绪，等待时间会明显变长。\n\n日常手动聊天不建议开启，仅建议在 AI 对话 / Bot 插件场景下使用。确定要开启吗？",
                    FontSize = 13,
                    Foreground = Avalonia.Media.Brush.Parse("#C0CAF5"),
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                },
                btnRow
            }
        };

        dialog.Content = content;
        await dialog.ShowDialog(this);
        return result;
    }

    private void WireQuickSwitchCombo(ComboBox combo, QuickSwitchTarget target)
    {
        combo.AddHandler(PointerPressedEvent, (_, _) => SetQuickSwitchTarget(target), RoutingStrategies.Tunnel);
        combo.GotFocus += (_, _) => SetQuickSwitchTarget(target);
        combo.DropDownOpened += (_, _) =>
        {
            SetQuickSwitchTarget(target);
            _openComboBox = combo;
            _outsideTickCount = 0;
            _dropDownAutoCloseTimer.Start();
        };
        combo.DropDownClosed += (_, _) =>
        {
            if (ReferenceEquals(_openComboBox, combo))
            {
                _openComboBox = null;
                _outsideTickCount = 0;
                _dropDownAutoCloseTimer.Stop();
            }
        };
    }

    private void SetQuickSwitchTarget(QuickSwitchTarget target)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.ActiveQuickSwitchTarget = target;
        }
    }

    private void OnDropDownAutoCloseTick(object? sender, EventArgs e)
    {
        var combo = _openComboBox;
        if (combo is null || !combo.IsDropDownOpen)
        {
            _openComboBox = null;
            _outsideTickCount = 0;
            _dropDownAutoCloseTimer.Stop();
            return;
        }

        var isOverCombo = combo.IsPointerOver;
        var popup = combo.GetVisualDescendants().OfType<Popup>().FirstOrDefault();
        var isOverPopup = popup?.Child is InputElement popupChild && popupChild.IsPointerOver;

        if (isOverCombo || isOverPopup)
        {
            _outsideTickCount = 0;
            return;
        }

        _outsideTickCount++;
        // 留 ~300ms 缓冲，避免鼠标跨过下拉框与展开列表间的细缝时误收起
        if (_outsideTickCount >= 2)
        {
            combo.IsDropDownOpen = false;
            _openComboBox = null;
            _outsideTickCount = 0;
            _dropDownAutoCloseTimer.Stop();
        }
    }

    private void OnWindowPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Left or Key.Right)) return;
        if (DataContext is not MainWindowViewModel vm) return;

        // 正在输入框打字或拖动滑块时不抢占左右方向键
        var focused = FocusManager?.GetFocusedElement();
        if (IsTextOrSliderInput(focused)) return;

        var delta = e.Key == Key.Left ? -1 : 1;
        vm.StepActiveTarget(delta);
        e.Handled = true;
    }

    private static bool IsTextOrSliderInput(IInputElement? element)
    {
        if (element is TextBox or Slider) return true;
        if (element is Visual visual)
        {
            return visual.GetVisualAncestors().Any(a => a is TextBox or Slider);
        }
        return false;
    }

    private void OnPreviewPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (Math.Abs(e.Delta.Y) < 0.01) return;

        // 滚轮向上切上一个，向下切下一个
        var delta = e.Delta.Y > 0 ? -1 : 1;
        vm.StepActiveTarget(delta);
        e.Handled = true;
    }

    private async void OnOpenCharacterEditorClick(object? sender, RoutedEventArgs e)
    {
        if (OpenCharacterEditorAction is not null)
        {
            await OpenCharacterEditorAction(this);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _dropDownAutoCloseTimer.Stop();
        base.OnClosed(e);
    }
}
