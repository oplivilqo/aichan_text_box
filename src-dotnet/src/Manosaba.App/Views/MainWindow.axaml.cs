using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Manosaba.App.Views;

public partial class MainWindow : Window
{
    public Func<Window, Task>? OpenCharacterEditorAction { get; set; }

    public MainWindow()
    {
        InitializeComponent();
    }

    private async void OnOpenCharacterEditorClick(object? sender, RoutedEventArgs e)
    {
        if (OpenCharacterEditorAction is not null)
        {
            await OpenCharacterEditorAction(this);
        }
    }
}
