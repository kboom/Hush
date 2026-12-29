using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace Hush;

internal static partial class SelectedText
{
    public const int MaxLength = 10_000;

    public static string Normalize(string text)
    {
        var normalized = Whitespace().Replace(text, " ").Trim();
        return Limit(normalized, MaxLength);
    }

    public static async Task<string> ReadAsync(nint target, CancellationToken cancel)
    {
        if (target == 0 || target != WindowsDesktop.GetForegroundWindow())
        {
            return "";
        }
        cancel.ThrowIfCancellationRequested();

        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("The Hush executable path is unavailable.");
        var helper = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };
        if (string.Equals(Path.GetFileName(executable), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            helper.ArgumentList.Add(typeof(SelectedText).Assembly.Location);
        }
        helper.ArgumentList.Add("--selection");
        helper.ArgumentList.Add(target.ToString(CultureInfo.InvariantCulture));

        using var process = Process.Start(helper) ?? throw new InvalidOperationException("Cannot start the Hush selection helper.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            var result = await process.StandardOutput.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token);
            cancel.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
            {
                Trace.TraceWarning("Hush selection helper failed (exit code {0}).", process.ExitCode);
                return "";
            }
            return WindowsDesktop.GetForegroundWindow() == target ? Limit(result, MaxLength) : "";
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            Trace.TraceWarning("Hush selection provider timed out.");
            return "";
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(); }
                catch (InvalidOperationException) when (process.HasExited) { }
            }
        }
    }

    public static int RunHelper(nint target)
    {
        string text = "";
        var error = 0;
        var thread = new Thread(() =>
        {
            try { text = FromForeground(target); }
            catch (Exception exception) when (exception is ElementNotAvailableException or InvalidOperationException or Win32Exception)
            {
                error = 1;
            }
        });
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        thread.Join();
        Console.OutputEncoding = Encoding.UTF8;
        Console.Write(text);
        return error;
    }

    private static string FromForeground(nint target)
    {
        if (target == 0 || WindowsDesktop.GetForegroundWindow() != target)
        {
            return "";
        }
        var root = AutomationElement.FromHandle(target);
        var focus = AutomationElement.FocusedElement;
        if (root is null || focus is null)
        {
            return "";
        }
        return ReadFocused(root, focus, TreeWalker.RawViewWalker.GetParent, element => element.Current.IsPassword,
            element => element.Current.ControlType == ControlType.Edit || element.Current.ControlType == ControlType.Document,
            element => element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern) ? ReadRanges((TextPattern)pattern) : null,
            () => WindowsDesktop.GetForegroundWindow() == target && focus.Equals(AutomationElement.FocusedElement));
    }

    internal static string ReadFocused<T>(T root, T focus, Func<T, T?> parent, Func<T, bool> isPassword,
        Func<T, bool> isEditor, Func<T, string?> selected, Func<bool> stillFocused) where T : class
    {
        var chain = new List<T>();
        T? element = focus;
        while (element is not null && chain.Count < 24)
        {
            if (isPassword(element))
            {
                return "";
            }
            chain.Add(element);
            if (element.Equals(root))
            {
                break;
            }
            element = parent(element);
        }
        if (chain.Count == 0 || !chain[^1].Equals(root))
        {
            return "";
        }

        foreach (var candidate in chain)
        {
            var text = selected(candidate);
            if (!string.IsNullOrEmpty(text))
            {
                return stillFocused() ? text : "";
            }
            if (text is not null && isEditor(candidate))
            {
                return "";
            }
        }
        return "";
    }

    private static string ReadRanges(TextPattern pattern)
    {
        var text = new StringBuilder();
        foreach (var range in (pattern.GetSelection() ?? []).Take(64))
        {
            var remaining = MaxLength - text.Length - (text.Length > 0 ? 1 : 0);
            if (remaining <= 0)
            {
                break;
            }
            var chunk = range.GetText(remaining);
            if (!string.IsNullOrWhiteSpace(chunk))
            {
                if (text.Length > 0)
                {
                    text.Append('\n');
                }
                text.Append(Limit(chunk, remaining));
            }
        }
        return text.ToString();
    }

    private static string Limit(string text, int length) =>
        text.Length <= length ? text : text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];

    [GeneratedRegex(@"[\s\x00]+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();
}
