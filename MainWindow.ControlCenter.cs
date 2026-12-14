using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AIQuotaMonitor;

public partial class MainWindow
{
    private readonly DispatcherTimer mediaTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private AtlasRegistry? atlasRegistry;
    private HermesOverview? lastHermes;
    private QuotaSnapshot? observedHermes;
    private bool? hermesReachable;
    private MediaState mediaState = new(MediaAvailability.Unknown);
    private Task? mediaPoll;
    private bool startingMedia;
    private string? mediaNotice;
    private Task? loadingCenter;
    private Task? initialQuotaRead;

    private void InitializeControlCenter()
    {
        var hermes = dashboard.Cards.Single(c => c.Name == "Hermes");
        hermes.PropertyChanged += (_, _) => ObserveHermes(hermes);
        mediaTimer.Tick += async (_, _) => await PollMediaAsync();
        Loaded += async (_, _) =>
        {
            if (loadingCenter is not null) return;
            loadingCenter = LoadControlCenterAsync();
            mediaTimer.Start();
            await loadingCenter;
        };
        var args = Environment.GetCommandLineArgs();
        var capturing = args.Contains("--capture-control-center") || args.Contains("--preview-alerts");
        if (!capturing) AIQuotaMonitor.Activity.ActivityService.Start(mcp: !AppPaths.Isolated);
        if (args.Contains("--show-activity"))
            Loaded += (_, _) => Dispatcher.BeginInvoke(() =>
            {
                ToggleControlCenter(this, new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                ControlCenter.Views.SelectedIndex = ControlCenter.Views.Items.Count - 1;
            }, DispatcherPriority.ContextIdle);
        Closed += (_, _) => { mediaTimer.Stop(); AIQuotaMonitor.Activity.ActivityService.Stop(); };
    }

    private async Task LoadControlCenterAsync()
    {
        try
        {
            var atlasRead = ControlCenterStorage.ReadAtlasAsync(lifetime.Token);
            var hermesRead = ControlCenterStorage.ReadHermesAsync(lifetime.Token);
            var mediaRead = PollMediaAsync();
            atlasRegistry = await atlasRead;
            dashboard.Cards.Single(c => c.Name == "Atlas").SetAtlasEvidence(atlasRegistry?.ActivityProofAt);
            var cachedHermes = await hermesRead;
            lastHermes ??= cachedHermes;
            await mediaRead;
            ShowCenterData();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    private async void ObserveHermes(ProviderState hermes)
    {
        var snapshot = hermes.LatestSnapshot;
        if (ReferenceEquals(observedHermes, snapshot)) return;
        observedHermes = snapshot;
        if (snapshot.Runtime?.Overview is not { } overview)
        {
            hermesReachable = snapshot.Runtime is { Connected: false } ? false : null;
            ShowCenterData();
            return;
        }
        hermesReachable = true;
        lastHermes = overview;
        ShowCenterData();
        try { await ControlCenterStorage.SaveHermesAsync(overview, lifetime.Token); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    private Task PollMediaAsync() => mediaPoll is { IsCompleted: false } ? mediaPoll : mediaPoll = ReadMediaAsync();

    private async Task ReadMediaAsync()
    {
        try
        {
            mediaState = await PrismMediaStatus.ReadAsync(lifetime.Token);
            if (mediaState.Availability is MediaAvailability.Available or MediaAvailability.KodiOffline)
                mediaNotice = null;
            UpdateMediaButton();
            ShowCenterData();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    private void UpdateMediaButton()
    {
        PrismMediaDot.Fill = Ui.Brush(Ui.Hex(mediaState.Availability switch
        {
            MediaAvailability.Available => "#5BE6A0",
            MediaAvailability.KodiOffline => "#F2BB65",
            MediaAvailability.Unavailable => "#FF777B",
            _ => "#A9B2C1"
        }));
        var status = startingMedia ? "Démarrage en cours" : mediaState.Label;
        PrismMediaButton.ToolTip = $"PRISM Media · {status}" +
            (mediaNotice is null ? "" : "\n" + mediaNotice);
        AutomationProperties.SetName(PrismMediaButton, $"PRISM Media · {status}");
        StartPrismMediaMenu.IsEnabled = !startingMedia && mediaState.Availability == MediaAvailability.Unavailable;
    }

    private void OpenPrismMedia(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        OpenMediaWindow();
    }

    private bool OpenMediaWindow()
    {
        var launched = PrismMediaStatus.OpenRemote();
        if (!launched)
        {
            mediaNotice = "La fenêtre Microsoft Edge n’a pas pu être ouverte.";
            UpdateMediaButton();
        }
        return launched;
    }

    private async void StartPrismMedia(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (startingMedia || mediaState.Availability != MediaAvailability.Unavailable) return;
        startingMedia = true;
        mediaNotice = null;
        UpdateMediaButton();
        try
        {
            await PollMediaAsync();
            if (mediaState.Availability != MediaAvailability.Unavailable) return;
            mediaNotice = await PrismMediaStatus.StartServerAsync();
            if (mediaNotice is not null) return;
            var deadline = DateTimeOffset.UtcNow.AddSeconds(20);
            while (DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), lifetime.Token);
                await PollMediaAsync();
                if (mediaState.Availability is MediaAvailability.Available or MediaAvailability.KodiOffline) return;
            }
            mediaNotice = "La demande est partie, mais le serveur n’a pas confirmé le démarrage.";
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        finally
        {
            startingMedia = false;
            UpdateMediaButton();
        }
    }

    private void ToggleControlCenter(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        var open = ControlCenter.Visibility != Visibility.Visible;
        ControlCenter.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        ControlChevron.Data = Geometry.Parse(open ? "M3,10 L8,5 L13,10" : "M3,5 L8,10 L13,5");
        var action = open ? "Fermer AI Control Center" : "Ouvrir AI Control Center";
        ControlCenterButton.ToolTip = action;
        AutomationProperties.SetName(ControlCenterButton, action);
        if (!open) return;
        ShowCenterData();
        var point = PointToScreen(new System.Windows.Point());
        var area = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)point.X, (int)point.Y)).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(this);
        ControlCenter.Height = Math.Clamp(area.Height / dpi.DpiScaleY - DashboardSurface.ActualHeight - 22, 100, 330);
        UpdateLayout();
        RestorePosition(new Preferences((int)point.X, (int)point.Y));
    }

    private void ShowCenterData()
    {
        if (ControlCenter.Visibility == Visibility.Visible)
            ControlCenter.Present(atlasRegistry, lastHermes, hermesReachable, mediaState);
    }

    internal async Task CaptureControlCenterAsync(string folder, bool checkMediaWindow)
    {
        Directory.CreateDirectory(folder);
        if (loadingCenter is { } load) await load;
        if (initialQuotaRead is { } quotas) await quotas;
        for (var attempt = 0; attempt < 15 && hermesReachable is null; attempt++) await Task.Delay(250);
        var beforeWidth = DashboardSurface.ActualWidth;
        var beforeHeight = DashboardSurface.ActualHeight;
        var closedFirst = ControlCenter.Visibility == Visibility.Collapsed;
        var cardCount = dashboard.Cards.Count;
        var quotaCount = dashboard.Cards.Count(card => card.HasQuota);
        var atlasHasQuota = dashboard.Cards.Single(c => c.Name == "Atlas").HasQuota;
        if (!closedFirst || cardCount != 5 || quotaCount != 3 || atlasHasQuota)
            throw new InvalidOperationException("Dashboard contract changed.");
        await CaptureWindowAsync("01-ferme.png");
        ControlCenterButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!ControlCenter.IsVisible || Math.Abs(beforeWidth - DashboardSurface.ActualWidth) > 1 ||
            Math.Abs(beforeHeight - DashboardSurface.ActualHeight) > 1)
            throw new InvalidOperationException("Panel opening changed the existing strip.");
        for (var index = 0; index < 3; index++)
        {
            ControlCenter.Views.SelectedIndex = index;
            await CaptureWindowAsync(new[] { "02-aujourdhui.png", "03-projets.png", "04-agents.png" }[index]);
        }
        ControlCenterButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (ControlCenter.Visibility != Visibility.Collapsed) throw new InvalidOperationException("Panel failed to close.");
        var detailed = IsDetailed;
        DisplayModeButton.IsChecked = !detailed;
        DisplayModeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (IsDetailed == detailed || dashboard.Cards.Count != cardCount) throw new InvalidOperationException("Display toggle failed.");
        DisplayModeButton.IsChecked = detailed;
        DisplayModeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var examples = new (string Json, MediaAvailability Expected)[]
        {
            ("""{"ok":true,"version":"1.3.0","kodi_connected":true}""", MediaAvailability.Available),
            ("""{"ok":true,"version":"1.3.0","kodi_connected":false}""", MediaAvailability.KodiOffline),
            ("""{"ok":false}""", MediaAvailability.Unavailable),
            ("""{"ok":true}""", MediaAvailability.Unknown),
            ("{invalid", MediaAvailability.Unknown)
        };
        if (examples.Any(test => PrismMediaStatus.Parse(test.Json, DateTimeOffset.UtcNow).Availability != test.Expected) ||
            StartPrismMediaMenu.IsEnabled != (mediaState.Availability == MediaAvailability.Unavailable))
            throw new InvalidOperationException("PRISM Media status contract failed.");
        bool? mediaWindow = checkMediaWindow ? OpenMediaWindow() : null;
        if (mediaWindow == false) throw new InvalidOperationException("The PRISM Media Edge window could not launch.");
        var result = new
        {
            closedFirst, cardCount, quotaCount, atlasHasQuota, unchangedStripWhileOpen = true, reopenedAndClosed = true,
            displayModeToggle = true, prismMediaCases = examples.Length, prismMediaStartEnabled = StartPrismMediaMenu.IsEnabled,
            atlasEntries = atlasRegistry?.Projects.Length, hermesReachable, hermesAgents = lastHermes?.Agents.Length,
            hermesMissions = lastHermes?.Missions.Length, hermesPolicy = lastHermes?.PolicyMode,
            media = mediaState.Availability.ToString(), mediaVersion = mediaState.Version, mediaWindow
        };
        await File.WriteAllTextAsync(Path.Combine(folder, "capture-results.json"), JsonSerializer.Serialize(result));

        async Task CaptureWindowAsync(string filename)
        {
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            var content = (FrameworkElement)Content;
            const int scale = 2;
            var image = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth * scale),
                (int)Math.Ceiling(content.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            image.Render(content);
            using var stream = File.Create(Path.Combine(folder, filename));
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            png.Save(stream);
        }
    }
}
