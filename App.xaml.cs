using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32.SafeHandles;

namespace AIQuotaMonitor;

public partial class App : System.Windows.Application
{
    private Mutex? instance;
    private CancellationTokenSource? activation;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var capture = e.Args is ["--capture-control-center", _] or ["--capture-control-center", _, "--check-media-window"];
        AppPaths.Candidate = capture || e.Args is ["--candidate"] ||
            File.Exists(Path.Combine(AppContext.BaseDirectory, "candidate.mode"));
        if (e.Args is ["--preview-alerts", var folder])
        {
            // Separate preview instance: no mutex, no saved preferences touched, exits after writing PNGs.
            var preview = new MainWindow();
            MainWindow = preview;
            preview.ContentRendered += async (_, _) =>
            {
                await preview.SavePreviewAsync(folder);
                Environment.Exit(0);
            };
            preview.Show();
            return;
        }
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();
        var name = $"AIQuotaMonitor-{identity.User!.Value}-{process.SessionId}" + (AppPaths.Candidate ? "-Candidate" : "");
        var mutex = new Mutex(false, $@"Local\{name}");
        if (!TryAcquire(mutex))
        {
            mutex.Dispose();
            ActivateExisting(name);
            Shutdown();
            return;
        }

        instance = mutex;
        var window = new MainWindow();
        MainWindow = window;
        if (capture)
        {
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    await window.CaptureControlCenterAsync(e.Args[1], e.Args.Length == 3);
                    Shutdown(0);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex.Message);
                    Shutdown(1);
                }
            };
        }
        activation = new CancellationTokenSource();
        _ = ListenAsync(name, window, activation.Token);
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        activation?.Cancel();
        activation?.Dispose();
        instance?.ReleaseMutex();
        instance?.Dispose();
        base.OnExit(e);
    }

    private static bool TryAcquire(Mutex mutex)
    {
        try { return mutex.WaitOne(0); }
        catch (AbandonedMutexException) { return true; }
    }

    private static void ActivateExisting(string name)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(2500);
            if (GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var processId))
                AllowSetForegroundWindow(processId);
            pipe.WriteByte(1);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException) { }
    }

    private async Task ListenAsync(string name, MainWindow window, CancellationToken token)
    {
        try
        {
            var request = new byte[1];
            while (!token.IsCancellationRequested)
            {
                using var pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                try
                {
                    await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
                    if (await pipe.ReadAsync(request, token).ConfigureAwait(false) == 1 &&
                        request[0] == 1 && !Dispatcher.HasShutdownStarted)
                        _ = Dispatcher.InvokeAsync(window.ShowWindow);
                }
                catch (IOException) { }
            }
        }
        catch (OperationCanceledException) { }
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);
}
