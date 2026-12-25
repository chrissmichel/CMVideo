using System;
using System.IO;
using LibVLCSharp.Shared;
using Microsoft.UI.Xaml;

namespace CMVideo
{
    public partial class App : Application
    {
        private Window? _window;

        public App()
        {
            InitializeComponent();
            Core.Initialize();

            // Last-chance diagnostics: XAML stowed exceptions (0xc000027b) leave no useful
            // trace otherwise. The log lands in %TEMP%\cmvideo-crash.log.
            UnhandledException += (_, e) =>
            {
                try
                {
                    File.WriteAllText(
                        Path.Combine(Path.GetTempPath(), "cmvideo-crash.log"),
                        $"{e.Message}\n{e.Exception}");
                }
                catch
                {
                    // Nothing sensible to do while crashing.
                }
            };
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            var window = new Views.MainWindow();
            _window = window;
            window.Activate();

            // Support "CMVideo.exe <mediafile>" (plays it) and "CMVideo.exe <folder>" (opens it as the library).
            string[] commandLineArgs = Environment.GetCommandLineArgs();
            if (commandLineArgs.Length > 1)
            {
                string arg = commandLineArgs[1];
                if (File.Exists(arg))
                    window.PlayFile(Path.GetFullPath(arg));
                else if (Directory.Exists(arg))
                    _ = window.OpenLibraryFolderAsync(Path.GetFullPath(arg));
            }
        }
    }
}
