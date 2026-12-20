using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Manosaba.App.ViewModels;

namespace Manosaba.App.Views;

public partial class CharacterEditorWindow : Window
{
    public CharacterEditorWindow()
    {
        InitializeComponent();
    }

    private async void OnAddExpressionImagesClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not CharacterEditorViewModel vm) return;

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择角色差分图片（可多选）",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("图片文件")
                {
                    Patterns = ["*.webp", "*.png", "*.jpg", "*.jpeg", "*.bmp"]
                }
            ]
        });

        var localPaths = files
            .Select(f => f.TryGetLocalPath())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Cast<string>()
            .ToList();

        if (localPaths.Count > 0)
        {
            vm.AddExpressionFiles(localPaths);
        }
    }

    private void OnPresetColorClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CharacterEditorViewModel vm && sender is Button { Content: string hex })
        {
            vm.PickPresetColorCommand.Execute(hex);
        }
    }
}
