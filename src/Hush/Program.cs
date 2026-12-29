using System.Globalization;
using System.Windows;
using System.Windows.Automation;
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
                    Console.WriteLine("Hush 0.1.0");
                    return 0;
                case ["--check"]:
                    return Check(audio);
                case ["--selection", var target] when nint.TryParse(target, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hwnd):
                    return SelectedText.RunHelper(hwnd);
                case ["--speech-check"]:
                    return SpeechCheck.RunAsync(Path.Combine(models, WhisperModel.FileName),
                        Path.Combine(models, VoiceModel.FileName)).GetAwaiter().GetResult();
                case ["--speech-check", var whisperPath, var voicePath]:
                    return SpeechCheck.RunAsync(whisperPath, voicePath).GetAwaiter().GetResult();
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
                    Console.Error.WriteLine("Usage: Hush [--version | --check | --window-check | --speech-check [<whisper-model> <kokoro-model>]]");
                    return 2;
            }
        }
        catch (Exception error) when (SpeechAudio.IsDeviceOrModelError(error) || error is OperationCanceledException)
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
        var uia = AutomationElement.RootElement is not null;
        Console.WriteLine($"Local dictation model: {(audio.CanDictate ? "available" : "missing")}");
        Console.WriteLine($"Local Read Aloud model: {(audio.CanRead ? "available" : "missing")}");
        Console.WriteLine($"Windows UI Automation: {(uia ? "available" : "not available; use Read clipboard")}");
        return audio.CanDictate && audio.CanRead && uia ? 0 : 1;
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
        else if (!audio.CanDictate || !audio.CanRead)
        {
            window.ReportMissingModels();
        }

        return app.Run();
    }
}
