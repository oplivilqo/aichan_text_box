using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Manosaba.App.ViewModels;
using Manosaba.App.Views;
using Manosaba.Core.Contracts;
using Manosaba.Core.Services;
using Manosaba.Platform.Windows;
using Manosaba.Rendering;

namespace Manosaba.App;

public partial class App : Application
{
    public IAppCommandRouter? CommandRouter { get; private set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var assetsPath = AssetPathResolver.FindAssetsDirectory();
            var settingsPath = Path.Combine(Path.GetDirectoryName(assetsPath) ?? AppContext.BaseDirectory, "config", "v3_settings.json");

            var settingsStore = new SettingsStore(settingsPath);
            var settings = settingsStore.Load();
            var sentimentAnalyzer = new OpenAiSentimentAnalyzer();
            var repository = new CharacterRepository(assetsPath);
            var controller = new AppController(repository, sentimentAnalyzer, settings);
            var renderer = new SkiaTextboxRenderer();

            // 预留给未来插件（如 AstrBot 适配器）的统一指令入口
            CommandRouter = new CommandRouter(controller);

            var workflow = new AutoSendWorkflow(controller, renderer);
            var hotkeys = new Win32GlobalHotkeyService(controller.Settings.Keymap);

            var vm = new MainWindowViewModel(controller, renderer, sentimentAnalyzer, settingsStore);

            hotkeys.StatusMessage += msg => Dispatcher.UIThread.Post(() => vm.StatusText = msg);
            workflow.StatusChanged += msg => Dispatcher.UIThread.Post(() =>
            {
                vm.StatusText = msg;
                vm.SyncFromController();
            });

            hotkeys.ActionTriggered += action =>
            {
                if (action == "toggle_listener")
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        var next = !controller.Settings.GlobalEnabled;
                        controller.SetGlobalEnabled(next);
                        vm.GlobalEnabled = next;
                        vm.StatusText = next ? "全局热键已恢复" : "全局热键已暂停（Ctrl+Alt+P 恢复）";
                    });
                    return;
                }

                if (!controller.Settings.GlobalEnabled)
                {
                    return;
                }

                if (action == "start_generate")
                {
                    _ = Task.Run(() => workflow.ExecuteOnceAsync());
                    return;
                }

                Dispatcher.UIThread.Post(() =>
                {
                    var changed = action switch
                    {
                        "next_character" => controller.StepCharacter(+1),
                        "prev_character" => controller.StepCharacter(-1),
                        "next_emotion" => controller.StepExpression(+1),
                        "prev_emotion" => controller.StepExpression(-1),
                        "next_background" => controller.StepBackground(+1),
                        "prev_background" => controller.StepBackground(-1),
                        _ when action.StartsWith("character_", StringComparison.OrdinalIgnoreCase)
                            && controller.Settings.QuickCharacters.TryGetValue(action, out var charId)
                            => controller.SelectCharacter(charId),
                        _ => false
                    };

                    if (changed)
                    {
                        settingsStore.Save(controller.Settings);
                        vm.SyncFromController();
                    }
                });
            };

            hotkeys.Start();

            desktop.MainWindow = new MainWindow
            {
                DataContext = vm,
                OpenCharacterEditorAction = async owner =>
                {
                    var editorVm = new CharacterEditorViewModel(controller, repository, renderer, savedId =>
                    {
                        controller.ReloadAssets();
                        controller.SelectCharacter(savedId);
                        settingsStore.Save(controller.Settings);
                        vm.ReloadCharactersAndSelect(savedId);
                    });

                    var editorWindow = new CharacterEditorWindow
                    {
                        DataContext = editorVm
                    };
                    await editorWindow.ShowDialog(owner);
                }
            };

            desktop.Exit += (_, _) =>
            {
                settingsStore.Save(controller.Settings);
                hotkeys.Dispose();
                renderer.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
