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
