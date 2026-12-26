using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using CMVideo.App.Services;
using CMVideo.App.ViewModels;
using CMVideo.App.Views;

namespace CMVideo.App;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = new AppServices(AppServices.FindDataFolder());
            Resources.MergedDictionaries.Add(services.Skins.Library.Resources);
            var main = new MainViewModel(services);
            desktop.MainWindow = new MainWindow { DataContext = main };
            desktop.MainWindow.Opened += Load;
            desktop.Exit += (_, _) =>
            {
                main.SaveEverything();
                services.Dispose();
            };

            // Only once: the window opens again each time it comes back from the mini player.
            void Load(object? sender, EventArgs e)
            {
                desktop.MainWindow.Opened -= Load;
                _ = main.LoadAsync();
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
