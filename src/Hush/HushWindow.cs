using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using OverlayIcon = Hush.Icon;
using ShapePath = System.Windows.Shapes.Path;

namespace Hush;

internal sealed class HushWindow : Window
{
    private const int DictationKey = 1;
    private const int SelectionKey = 2;
    private const uint CtrlAltNoRepeat = 0x4003;
    private const int MicSize = 34;
    private const double MicOpacity = 0.60;
    private const double HoverOpacity = 0.85;
    private static readonly Brush BackgroundInk = Ink(0x21, 0x1C, 0x2C);
    private static readonly Brush Edge = Ink(0x55, 0x49, 0x60);
    private static readonly Brush TextInk = Ink(0xF7, 0xF0, 0xFF);
    private static readonly Brush HintInk = Ink(0xC4, 0xB8, 0xCE);
    private static readonly Brush Lavender = Ink(0xDE, 0xD0, 0xFF);
    private static readonly Brush Rose = Ink(0xFF, 0xD0, 0xDE);
    private static readonly Brush Mint = Ink(0xCF, 0xF5, 0xDF);
    private static readonly Brush MicLavender = Ink(0x5C, 0x40, 0x88);
    private static readonly Brush MicRose = Ink(0x9C, 0x2C, 0x50);
    private static readonly Brush MicMint = Ink(0x17, 0x67, 0x44);
    private static readonly Geometry[] Glyphs =
    [
        Geometry.Parse("M10,4 A2,2 0 0 1 14,4 V11 A2,2 0 0 1 10,11 Z M7,10 V11 A5,5 0 0 0 17,11 V10 M12,16 V20 M9,20 H15"),
        new RectangleGeometry(new Rect(3, 3, 15, 15), 3, 3),
        Geometry.Parse("M5,12 H6 M11.5,12 H12.5 M18,12 H19"),
        Geometry.Parse("M4,9 H8 L13,5 V19 L8,15 H4 Z M16,9 Q19,12 16,15 M19,6 Q24,12 19,18"),
        Geometry.Parse("M3,10.5 L8,15.5 L18,5.5"),
        Geometry.Parse("M18,10 A6,6 0 1 0 18,15 M19,5 V10 H14")
    ];

    private readonly Interaction interaction;
    private readonly Window preview = new() { Title = "Hush preview", Width = 456, Height = 125 };
    private readonly DispatcherTimer clearTimer = new();
    private readonly TextBlock title = new() { FontWeight = FontWeights.SemiBold };
    private readonly TextBlock body = new() { TextWrapping = TextWrapping.Wrap, Foreground = TextInk };
    private readonly TextBlock hint = new() { Foreground = HintInk, FontSize = 11 };
    private readonly ShapePath glyph = new()
    {
        Width = 21,
        Height = 21,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Stretch = Stretch.Uniform,
        StrokeThickness = 2,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        Opacity = MicOpacity
    };
    private readonly WindowsDesktop.Rect work;
    private bool dictateHotkey, readHotkey;
    private nint handle, previewHandle;

    internal HushWindow(SpeechAudio audio, WindowsDesktop.Rect work)
    {
        this.work = work;
        interaction = new(audio.CanDictate ? audio.RecordAsync : null, SelectedText.ReadAsync, PrivateClipboard.Read,
            audio.CanRead ? audio.PlayAsync : null, text => PrivateClipboard.Copy(handle, text));
        interaction.Changed += Render;
        clearTimer.Tick += (_, _) =>
        {
            clearTimer.Stop();
            interaction.Clear();
        };

        Title = "Hush";
        Width = Height = MicSize;
        Configure(this);
        Configure(preview);
        var ring = new Ellipse
        {
            Stroke = new SolidColorBrush(Color.FromArgb(96, 0x5C, 0x40, 0x88)),
            StrokeThickness = 1,
            // Layered windows pass clicks through pixels with zero alpha.
            Fill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0))
        };
        var button = new Grid { Cursor = Cursors.Hand, Children = { ring, glyph } };
        Content = button;
        button.MouseLeftButtonUp += async (_, _) => await interaction.ToggleDictationAsync();
        button.MouseEnter += (_, _) => glyph.Opacity = HoverOpacity;
        button.MouseLeave += (_, _) => glyph.Opacity = MicOpacity;
        button.ContextMenu = new ContextMenu();
        button.ContextMenuOpening += (_, _) => PopulateMenu(button.ContextMenu);

        var labels = new DockPanel();
        var badge = new TextBlock { Text = "ON DEVICE", Foreground = HintInk, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(badge, Dock.Right);
        labels.Children.Add(badge);
        labels.Children.Add(title);
        var card = new DockPanel { Margin = new Thickness(14, 9, 14, 8) };
        DockPanel.SetDock(labels, Dock.Top);
        DockPanel.SetDock(hint, Dock.Bottom);
        card.Children.Add(labels);
        card.Children.Add(hint);
        body.Margin = new Thickness(0, 4, 0, 2);
        card.Children.Add(body);
        preview.Content = new Border
        {
            Background = BackgroundInk,
            BorderBrush = Edge,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Child = card
        };
        Render(interaction.View);
    }

    internal bool PreviewVisible => preview.IsVisible;

    internal void Present(bool hotkeys)
    {
        handle = WindowsDesktop.PrepareWindow(this);
        previewHandle = WindowsDesktop.PrepareWindow(preview);
        HwndSource.FromHwnd(handle).AddHook(OnHotkey);
        WindowsDesktop.Place(handle, work, work.Bottom, 0);
        Show();
        PlaceMic();

        if (hotkeys)
        {
            dictateHotkey = WindowsDesktop.RegisterHotKey(handle, DictationKey, CtrlAltNoRepeat, 'D');
            readHotkey = WindowsDesktop.RegisterHotKey(handle, SelectionKey, CtrlAltNoRepeat, 'R');
            if (!readHotkey)
            {
                interaction.Notice("Ctrl+Alt+R unavailable", "Use Read clipboard from the icon menu");
            }
            else if (!dictateHotkey)
            {
                interaction.Notice("Ctrl+Alt+D unavailable", "Click the mic to dictate");
            }
        }
    }

    internal bool HasOverlayStyles() => WindowsDesktop.IsNonActivatingOverlay(handle, MicSize);

    internal void ReportMissingModels() => interaction.Notice("Hush needs local speech models", "See the setup instructions");

    protected override void OnClosed(EventArgs e)
    {
        interaction.Close();
        clearTimer.Stop();
        if (dictateHotkey)
        {
            WindowsDesktop.UnregisterHotKey(handle, DictationKey);
        }
        if (readHotkey)
        {
            WindowsDesktop.UnregisterHotKey(handle, SelectionKey);
        }
        preview.Close();
        base.OnClosed(e);
    }

    private static void Configure(Window window)
    {
        window.WindowStyle = WindowStyle.None;
        window.AllowsTransparency = true;
        window.Background = Brushes.Transparent;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.ResizeMode = ResizeMode.NoResize;
        window.Topmost = true;
        window.FontFamily = new FontFamily("Segoe UI");
        window.FontSize = 12;
    }

    private int PlaceMic() => WindowsDesktop.Place(handle, work, work.Bottom, WindowsDesktop.Scale(handle, 20));

    private nint OnHotkey(nint hwnd, int message, nint id, nint lParam, ref bool handled)
    {
        if (message == WindowsDesktop.HotkeyMessage)
        {
            if (id == DictationKey)
            {
                Dispatcher.BeginInvoke(new Action(async () => await interaction.ToggleDictationAsync()));
                handled = true;
            }
            else if (id == SelectionKey)
            {
                var target = WindowsDesktop.GetForegroundWindow();
                Dispatcher.BeginInvoke(new Action(async () => await interaction.ReadAsync(target)));
                handled = true;
            }
        }
        return 0;
    }

    private void PopulateMenu(ContextMenu menu)
    {
        menu.Items.Clear();
        if (readHotkey)
        {
            menu.Items.Add(new MenuItem { Header = "Read selection: Ctrl+Alt+R", IsEnabled = false });
        }
        var read = new MenuItem { Header = "Read clipboard" };
        read.Click += async (_, _) => await interaction.ReadAsync(fromClipboard: true);
        menu.Items.Add(read);
        if (interaction.IsReading)
        {
            var stop = new MenuItem { Header = "Stop reading" };
            stop.Click += (_, _) => interaction.StopReading();
            menu.Items.Add(stop);
        }
        if (interaction.CanDiscard)
        {
            var discard = new MenuItem { Header = "Discard uncopied transcript" };
            discard.Click += (_, _) => interaction.Discard();
            menu.Items.Add(discard);
        }
        menu.Items.Add(new Separator());
        var quit = new MenuItem { Header = "Quit Hush" };
        quit.Click += (_, _) => Close();
        menu.Items.Add(quit);
    }

    private void Render(Overlay view)
    {
        var (ink, stroke) = view.Icon switch
        {
            OverlayIcon.Listening or OverlayIcon.Retry => (Rose, MicRose),
            OverlayIcon.Copied => (Mint, MicMint),
            _ => (Lavender, MicLavender)
        };
        var isStop = view.Icon == OverlayIcon.Listening;
        var isCheck = view.Icon == OverlayIcon.Copied;
        glyph.Data = Glyphs[(int)view.Icon];
        glyph.Stretch = isStop || isCheck ? Stretch.None : Stretch.Uniform;
        glyph.Stroke = isStop ? null : stroke;
        glyph.Fill = isStop ? stroke : null;
        glyph.StrokeThickness = isCheck ? 2.5 : 2;
        glyph.StrokeLineJoin = isCheck ? PenLineJoin.Round : PenLineJoin.Miter;
        clearTimer.Stop();
        if (view.Title.Length == 0)
        {
            body.Text = "";
            if (preview.IsVisible)
            {
                preview.Hide();
            }
            return;
        }
        title.Text = view.Title;
        title.Foreground = ink;
        body.Text = view.Body.Length <= 235 ? view.Body : "\u2026" + view.Body[^232..];
        hint.Text = view.Hint;
        if (!preview.IsVisible)
        {
            var top = PlaceMic();
            WindowsDesktop.Place(previewHandle, work, top, 0);
            preview.Show();
            WindowsDesktop.Place(previewHandle, work, top, WindowsDesktop.Scale(previewHandle, 9));
        }
        if (view.ClearAfterMs != 0)
        {
            clearTimer.Interval = TimeSpan.FromMilliseconds(view.ClearAfterMs);
            clearTimer.Start();
        }
    }

    private static Brush Ink(byte red, byte green, byte blue) => new SolidColorBrush(Color.FromRgb(red, green, blue));
}
