using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;
using Forms = System.Windows.Forms;
using Wpf = System.Windows.Controls;

namespace AIQuotaMonitor;

public partial class MainWindow : Window
{
    public static readonly DependencyProperty IsDetailedProperty = DependencyProperty.Register(
        nameof(IsDetailed), typeof(bool), typeof(MainWindow), new PropertyMetadata(true));

    public bool IsDetailed
    {
        get => (bool)GetValue(IsDetailedProperty);
        set => SetValue(IsDetailedProperty, value);
    }

    private readonly DashboardState dashboard = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly DispatcherTimer refresh = new() { Interval = TimeSpan.FromMinutes(5) };
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer captureFeedback = new() { Interval = TimeSpan.FromMilliseconds(1250) };
    private readonly DispatcherTimer guard = new() { Interval = HomeGuardStatus.PollInterval };
    private GuardLevel? guardLevel;
    private readonly Forms.NotifyIcon tray;
    private readonly Wpf.ContextMenu trayMenu = new() { Placement = PlacementMode.MousePoint };
    private readonly Wpf.MenuItem trayPin;
    private readonly Wpf.MenuItem trayLaunchAtLogin;
    private readonly Icon trayIcon;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = dashboard;
        InitializeControlCenter();
        var settings = Preferences.Load();
        IsDetailed = settings.IsDetailed;
        DisplayModeButton.IsChecked = IsDetailed;
        Topmost = settings.AlwaysOnTop;
        PinMenuItem.IsChecked = Topmost;
        PinButton.IsChecked = Topmost;
        UpdateGlyphs();
        captureFeedback.Tick += (_, _) =>
        {
            captureFeedback.Stop();
            ShowCaptureCheck(false);
        };

        // The tray menu is a WPF menu: WinForms menu clicks are lost in this WPF message loop.
        trayMenu.Items.Add(TrayItem("Show", ShowWindow));
        trayMenu.Items.Add(TrayItem("Hide", HideDashboard));
        trayPin = TrayItem("Always on Top", () => SetPinned(!Topmost));
        trayPin.IsChecked = Topmost;
        trayMenu.Items.Add(trayPin);
        var launchAtLogin = AppPaths.Candidate ? null : WindowsLoginStartup.ReadEnabled();
        LaunchAtLoginMenuItem.IsChecked = launchAtLogin == true;
        LaunchAtLoginMenuItem.IsEnabled = launchAtLogin.HasValue;
        trayLaunchAtLogin = TrayItem("Launch at login", () => SetLaunchAtLogin(!trayLaunchAtLogin!.IsChecked));
        trayLaunchAtLogin.IsChecked = launchAtLogin == true;
        trayLaunchAtLogin.IsEnabled = launchAtLogin.HasValue;
        trayMenu.Items.Add(trayLaunchAtLogin);
        trayMenu.Items.Add(new Wpf.Separator());
        trayMenu.Items.Add(TrayItem("About AI Quota Monitor", () => ShowInfo(InfoWindows.ShowAbout)));
        trayMenu.Items.Add(TrayItem("Help & User Guide", () => ShowInfo(InfoWindows.ShowHelp)));
        trayMenu.Items.Add(new Wpf.Separator());
        trayMenu.Items.Add(TrayItem("Quit", Close));
        using var iconStream = System.Windows.Application.GetResourceStream(
            new Uri("Assets/AIQuotaMonitor.ico", UriKind.Relative)).Stream;
        trayIcon = new Icon(iconStream, 32, 32);
        if (AppPaths.Candidate) Title += " — Candidate";
        tray = new Forms.NotifyIcon { Icon = trayIcon, Text = Title, Visible = true };
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
                ShowWindow();
        };
        tray.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Right)
                OpenTrayMenu();
        };

        refresh.Tick += async (_, _) => await RefreshQuotasAsync();
        guard.Tick += async (_, _) => await PollHomeGuardAsync();
        clock.Tick += (_, _) => dashboard.Tick();
        Loaded += async (_, _) =>
        {
            RestorePosition(settings);
            clock.Start();
            refresh.Start();
            guard.Start();
            _ = PollHomeGuardAsync();
            await (initialQuotaRead = RefreshQuotasAsync());
        };
    }

    private async void RefreshClicked(object sender, RoutedEventArgs e) => await RefreshQuotasAsync(manual: true);

    private async Task RefreshQuotasAsync(bool manual = false)
    {
        if (!RefreshButton.IsEnabled)
            return;

        RefreshButton.IsEnabled = false;
        try
        {
            await dashboard.RefreshAsync(lifetime.Token, manual);
        }
        finally
        {
            RefreshButton.IsEnabled = true;
        }
    }

    private void RestorePosition(Preferences settings)
    {
        var source = (HwndSource)PresentationSource.FromVisual(this);
        var transform = source.CompositionTarget.TransformFromDevice;
        if (settings.X is int x && settings.Y is int y)
        {
            var saved = new System.Drawing.Point(x, y);
            var area = Forms.Screen.FromPoint(saved).WorkingArea;
            var point = transform.Transform(new System.Windows.Point(
                Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - (int)(ActualWidth / transform.M11))),
                Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - (int)(ActualHeight / transform.M22)))));
            Left = point.X;
            Top = point.Y;
            return;
        }

        var primary = SystemParameters.WorkArea;
        Left = primary.Right - ActualWidth - 16;
        Top = primary.Top + 16;
    }

    private void SavePosition()
    {
        if (!IsLoaded || WindowState == WindowState.Minimized)
            return;

        var screen = PointToScreen(new System.Windows.Point());
        new Preferences((int)screen.X, (int)screen.Y, Topmost, IsDetailed).Save();
    }

    private void DragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed)
            return;

        DragMove();
        SavePosition();
    }

    // Tray menu clicks run inside the WinForms menu loop; open WPF dialogs after it closes.
    private static Wpf.MenuItem TrayItem(string header, Action action)
    {
        // A plain TextBlock keeps "&" and "_" literal in the header.
        var item = new Wpf.MenuItem { Header = new Wpf.TextBlock { Text = header } };
        System.Windows.Automation.AutomationProperties.SetName(item, header);
        item.Click += (_, _) => action();
        return item;
    }

    private void OpenTrayMenu()
    {
        // Foreground lets the menu close when the user clicks anywhere else.
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
            SetForegroundWindow(handle);
        trayMenu.IsOpen = true;
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    private void ShowInfo(Action<Window> show) => Dispatcher.BeginInvoke(() =>
    {
        try
        {
            show(this);
        }
        catch (Exception error)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.Data);
                File.AppendAllText(Path.Combine(AppPaths.Data, "ui-errors.log"), $"{DateTimeOffset.Now:u} {error}\n");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    });

    internal void ShowWindow()
    {
        if (!IsVisible)
            Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    private void HideDashboard()
    {
        SavePosition();
        WindowState = WindowState.Minimized;
    }

    private void TogglePin(object sender, RoutedEventArgs e) => SetPinned(PinMenuItem.IsChecked);
    private void TogglePinButton(object sender, RoutedEventArgs e) => SetPinned(PinButton.IsChecked == true);
    private void ToggleLaunchAtLogin(object sender, RoutedEventArgs e) => SetLaunchAtLogin(LaunchAtLoginMenuItem.IsChecked);
    private void ToggleDisplayMode(object sender, RoutedEventArgs e)
    {
        IsDetailed = DisplayModeButton.IsChecked == true;
        UpdateGlyphs();
        SavePosition();
    }

    private void OpenClashYourQuotas(object sender, RoutedEventArgs e)
    {
        try
        {
            using var browser = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo("https://quotas.zorveo.xyz") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
    }

    private async Task PollHomeGuardAsync()
    {
        var state = await HomeGuardStatus.ReadAsync(lifetime.Token);
        if (lifetime.IsCancellationRequested)
            return;
        ShieldButton.ToolTip = state.Summary;
        ShieldCount.Text = state.Critical > 9 ? "9+" : state.Critical.ToString();
        ShieldCount.Visibility = state.Level == GuardLevel.Critical ? Visibility.Visible : Visibility.Collapsed;
        if (state.Level == guardLevel)
            return;
        guardLevel = state.Level;
        var color = state.Level switch
        {
            GuardLevel.Clear => Ui.Hex("#3DE08F"),
            GuardLevel.Warning => Ui.Hex("#F59E0B"),
            GuardLevel.Critical => Ui.Hex("#FF453A"),
            _ => Ui.White(.45)
        };
        ShieldGlyph.Stroke = Ui.Brush(color);
        ShieldGlyph.Fill = Ui.Brush(Ui.WithAlpha(color, state.Level == GuardLevel.Critical ? .85 : .22));
        // Critical: slow pulse (opacity), 30 fps cap; reduced motion keeps it steady.
        var pulse = state.Level == GuardLevel.Critical && SystemParameters.ClientAreaAnimation
            ? new System.Windows.Media.Animation.DoubleAnimation(1, .4, TimeSpan.FromSeconds(.8))
                { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever }
            : null;
        if (pulse is not null)
            System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(pulse, 30);
        ShieldGlyph.BeginAnimation(OpacityProperty, pulse);
    }

    // Opens the HomeGuard dashboard in Edge (default browser if Edge cannot start).
    private void OpenHomeGuard(object sender, RoutedEventArgs e)
    {
        try
        {
            using var edge = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo("msedge.exe", HomeGuardStatus.Url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            AppLinks.Open(HomeGuardStatus.Url);
        }
        _ = PollHomeGuardAsync();
    }

    internal void ShowAgentDetails(ProviderState agent) => ShowInfo(owner => InfoWindows.ShowAgentDetails(owner, agent,
        () => ShowInfo(o => InfoWindows.ShowMissionEditor(o, agent.Name, agent.Mission, MissionStore.Default(agent.Name),
            mission => agent.Mission = mission))));

    // Right-click on a card or its mission line: mission items first, then the usual menu.
    private void PrepareContextMenu(object sender, Wpf.ContextMenuEventArgs e)
    {
        for (var i = DashboardMenu.Items.Count - 1; i >= 0; i--)
            if (DashboardMenu.Items[i] is FrameworkElement { Tag: "mission" })
                DashboardMenu.Items.RemoveAt(i);

        if ((e.OriginalSource as FrameworkElement)?.DataContext is not ProviderState agent)
            return;
        var edit = TrayItem($"Edit {agent.Name} mission…", () => ShowInfo(owner =>
            InfoWindows.ShowMissionEditor(owner, agent.Name, agent.Mission, MissionStore.Default(agent.Name),
                mission => agent.Mission = mission)));
        var restore = TrayItem($"Restore default mission ({MissionStore.Default(agent.Name)})",
            () => agent.Mission = MissionStore.Default(agent.Name));
        restore.IsEnabled = agent.Mission != MissionStore.Default(agent.Name);
        edit.Tag = restore.Tag = "mission";
        DashboardMenu.Items.Insert(0, edit);
        DashboardMenu.Items.Insert(1, restore);
        DashboardMenu.Items.Insert(2, new Wpf.Separator { Tag = "mission" });
    }

    private void HideWindow(object sender, RoutedEventArgs e) => HideDashboard();
    private void ShowAbout(object sender, RoutedEventArgs e) => ShowInfo(InfoWindows.ShowAbout);
    private void ShowHelp(object sender, RoutedEventArgs e) => ShowInfo(InfoWindows.ShowHelp);

    private void UpdateGlyphs()
    {
        ExpandGlyph.Visibility = IsDetailed ? Visibility.Collapsed : Visibility.Visible;
        CompressGlyph.Visibility = IsDetailed ? Visibility.Visible : Visibility.Collapsed;
        PinOnGlyph.Visibility = Topmost ? Visibility.Visible : Visibility.Collapsed;
        PinOffGlyph.Visibility = Topmost ? Visibility.Collapsed : Visibility.Visible;
    }

    // macOS: camera becomes a green checkmark for 1.25 s after a copy.
    private void ShowCaptureCheck(bool on)
    {
        CameraGlyph.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        CheckGlyph.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        CaptureButton.ClearValue(BackgroundProperty);
        if (on)
            CaptureButton.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xBF, 0x14, 0x47, 0x2E));
    }
    private void Quit(object sender, RoutedEventArgs e) => Close();

    private void SetLaunchAtLogin(bool enabled)
    {
        try
        {
            WindowsLoginStartup.SetEnabled(enabled);
            trayLaunchAtLogin.IsChecked = enabled;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            System.Windows.MessageBox.Show("Windows could not change the launch-at-login setting.", Title,
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        LaunchAtLoginMenuItem.IsChecked = trayLaunchAtLogin.IsChecked;
    }

    private void SetPinned(bool value)
    {
        Topmost = value;
        PinMenuItem.IsChecked = value;
        PinButton.IsChecked = value;
        UpdateGlyphs();
        trayPin.IsChecked = value;
        if (IsVisible && WindowState == WindowState.Normal)
            SavePosition();
        else
            (Preferences.Load() with { AlwaysOnTop = value }).Save();
    }

    // --preview-alerts <folder>: forced values covering every threshold, saved as PNG (detailed + compact).
    internal async Task SavePreviewAsync(string folder)
    {
        var now = DateTimeOffset.UtcNow;
        QuotaWindow W(double remaining, double hours) => new(remaining, now.AddHours(hours));
        QuotaSnapshot[][] sets =
        [
            [
                new(ProviderStatus.Live, "S 10 red, W 55", W(10.4, 2), W(55, 90)),
                new(ProviderStatus.Live, "S 11 orange, W 64", W(10.6, 3), W(64, 100)),
                new(ProviderStatus.Sim, "S 15 orange, W 8 red: card red", W(15, 1), W(8, 40)),
                new(ProviderStatus.Live, "Hermes idle", ModelLabel: "Nemotron 3.5 Lightning 30B-A3B",
                    Runtime: new(true, false, 0, 23, 1, 2, "Hermès Control 0.9.1 · connected"))
            ],
            [
                new(ProviderStatus.Live, "S 20 orange, W 90", W(20.4, 2), W(90, 90)),
                new(ProviderStatus.Off, "OFF with 5%: no alert", W(5, 3), W(5, 100)),
                new(ProviderStatus.Live, "S 0 red, W 20 orange", W(0, 1), W(20, 40)),
                new(ProviderStatus.Off, "Hermes offline", Runtime: new(false, false, 0, 0, 0, 0, "Control offline"))
            ],
            [
                new(ProviderStatus.Live, "Active", W(62, 2), W(70, 90)),
                new(ProviderStatus.Live, "Active", W(45, 3), W(80, 100)),
                new(ProviderStatus.Live, "Active + orange", W(15, 1), W(40, 40)),
                new(ProviderStatus.Live, "Hermes running", ModelLabel: "Nemotron 3.5 Lightning 30B-A3B",
                    Runtime: new(true, true, 1, 23, 1, 2, "Hermès Control 0.9.1 · connected"))
            ]
        ];
        string[] names = ["detailed", "compact", "active"];
        for (var i = 0; i < sets.Length; i++)
        {
            IsDetailed = i != 1;
            for (var card = 0; card < Math.Min(dashboard.Cards.Count, sets[i].Length); card++)
                dashboard.Cards[card].Force(sets[i][card], working: i == 2);
            await Task.Delay(i == 2 ? 1250 : 900);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            using var file = File.Create(Path.Combine(folder, $"preview-{names[i]}.png"));
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(RenderDashboard()));
            encoder.Save(file);
        }
        tray.Visible = false;
    }

    private RenderTargetBitmap RenderDashboard()
    {
        const int scale = 3;
        const double dpi = 96 * scale;
        var image = new RenderTargetBitmap(
            (int)Math.Ceiling(DashboardSurface.ActualWidth * scale),
            (int)Math.Ceiling(DashboardSurface.ActualHeight * scale), dpi, dpi, PixelFormats.Pbgra32);
        // A VisualBrush ignores the surface's margin, so the capture is not offset.
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            context.DrawRectangle(new VisualBrush(DashboardSurface), null,
                new Rect(0, 0, DashboardSurface.ActualWidth, DashboardSurface.ActualHeight));
        image.Render(visual);
        image.Freeze();
        return image;
    }

    private void CopyDashboard(object sender, RoutedEventArgs e)
    {
        var image = RenderDashboard();

        using var png = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        encoder.Save(png);
        png.Position = 0;

        var data = new System.Windows.DataObject();
        data.SetData("PNG", png, false);
        data.SetImage(image);
        try
        {
            System.Windows.Clipboard.SetDataObject(data, copy: true);
        }
        catch (ExternalException)
        {
            return;
        }

        ShowCaptureCheck(true);
        captureFeedback.Stop();
        captureFeedback.Start();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (IsVisible)
            SavePosition();
        clock.Stop();
        refresh.Stop();
        guard.Stop();
        captureFeedback.Stop();
        lifetime.Cancel();
        tray.Visible = false;
        trayMenu.IsOpen = false;
        tray.Dispose();
        trayIcon.Dispose();
        base.OnClosing(e);
    }
}

internal sealed record Preferences(int? X = null, int? Y = null, bool AlwaysOnTop = false, bool IsDetailed = true)
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI Quota Monitor");
    private static readonly string FilePath = Path.Combine(Folder, "preferences.json");

    public static Preferences Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(this));
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
