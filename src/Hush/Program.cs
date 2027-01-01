using System.Windows;
using System.Windows.Threading;

namespace Hush;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var models = Environment.GetEnvironmentVariable("HUSH_MODEL_DIR") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hush", "models");
        var audio = new SpeechAudio(models);
        try
        {
            switch (args)
            {
                case ["--version"]:
                    Console.WriteLine($"Hush {typeof(Program).Assembly.GetName().Version!.ToString(3)}");
                    return 0;
                case ["--check"]:
                    return Check(audio);
                case ["--speech-check", var wavePath, var expectedPhrase]
                    when !string.IsNullOrWhiteSpace(wavePath) && !string.IsNullOrWhiteSpace(expectedPhrase):
                    return SpeechCheck.RunAsync(Path.Combine(models, WhisperModel.FileName), wavePath, expectedPhrase)
                        .GetAwaiter().GetResult();
                case ["--window-check"]:
                    return Run(audio, windowCheck: true);
                case []:
                    using (var instance = new Mutex(false, @"Local\Hush.Desktop.1", out var first))
                    {
                        if (!first)
                        {
                            MessageBox.Show("Hush is already running. Look for its round mic button.", "Hush");
                            return 0;
                        }
                        return Run(audio, windowCheck: false);
                    }
                default:
                    Console.Error.WriteLine("Usage: Hush [--version | --check | --window-check | --speech-check <wav-file> <expected-phrase>]");
                    return 2;
            }
        }
        catch (Exception error) when (SpeechAudio.IsDeviceOrModelError(error) || error is OperationCanceledException ||
            (args is ["--speech-check", _, _] && error is FormatException or InvalidDataException))
        {
            if (args.Length == 0)
            {
                MessageBox.Show("Hush could not start. Run Hush --check for setup help.", "Hush");
            }
            else
            {
                Console.Error.WriteLine($"Hush could not finish: {error.Message}");
            }
            return 1;
        }
    }

    private static int Check(SpeechAudio audio)
    {
        var available = audio.CanDictate;
        Console.WriteLine($"Local dictation model: {(available ? "available" : "missing")}");
        return available ? 0 : 1;
    }

    private static int Run(SpeechAudio audio, bool windowCheck)
    {
        var foreground = WindowsDesktop.GetForegroundWindow();
        var work = WindowsDesktop.MonitorWorkArea(foreground);
        var app = new Application();
        var window = new HushWindow(audio, work);
        app.MainWindow = window;
        window.Present(hotkeys: !windowCheck);
        if (windowCheck)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                var ok = window.HasOverlayStyles() && window.IsVisible && !window.PreviewVisible &&
                    foreground == WindowsDesktop.GetForegroundWindow();
                if (ok)
                {
                    Console.WriteLine("Hush overlay is visible, square, layered, topmost and non-activating.");
                }
                else
                {
                    Console.Error.WriteLine("Hush overlay did not meet its window contract.");
                }
                app.Shutdown(ok ? 0 : 1);
            };
            timer.Start();
        }
        else if (!audio.CanDictate)
        {
            window.ReportMissingModel();
        }

        return app.Run();
    }
}
