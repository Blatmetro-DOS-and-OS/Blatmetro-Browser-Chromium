using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace BlatmetroBrowser;

public static class Program
{
    internal static BrowserUpdater.VerifiedInstaller? PendingUpdate { get; set; }
    internal static string? InitialUrl { get; private set; }
    private static readonly string PipeName = $"BlatmetroBrowser.{Process.GetCurrentProcess().SessionId}";

    [STAThread]
    public static int Main(string[] args)
    {
        // CEF child processes (renderer, GPU, utility) must be dispatched before
        // WPF starts and before the single-instance mutex is created.
        var subprocessExitCode = CefSharp.BrowserSubprocess.SelfHost.Main(args);
        if (subprocessExitCode >= 0)
        {
            return subprocessExitCode;
        }

        // Only the main browser process is protected by the single-instance guard.
        using var instanceMutex = new Mutex(
            initiallyOwned: true,
            name: @"Local\BlatmetroBrowser.SingleInstance",
            createdNew: out var createdNew);

        InitialUrl = args.FirstOrDefault(IsExternalUrl);
        if (!createdNew)
        {
            if (InitialUrl != null && SendUrl(InitialUrl)) return 0;
            MessageBox.Show(
                "Blatmetro Browser уже запущен. Продолжайте работу в открытом окне браузера.",
                "Blatmetro Browser",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            ActivateExistingInstance();
            return 0;
        }

        var app = new App();
        app.InitializeComponent();
        using var lifetime = new CancellationTokenSource();
        _ = ReceiveUrlsAsync(app, lifetime.Token);
        var result = app.Run();
        lifetime.Cancel();
        // WPF has closed every tab and App.OnExit has completed Cef.Shutdown().
        instanceMutex.ReleaseMutex();
        instanceMutex.Dispose();
        using var installer = PendingUpdate;
        if (installer != null && result == 0)
        {
            try { installer.Start(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
            {
                MessageBox.Show($"Не удалось запустить установщик. {ex.Message}", "Blatmetro Browser",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        return result;
    }

    private static bool IsExternalUrl(string value) => value.Length <= 8192 &&
        !value.Any(char.IsControl) && Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https" && !string.IsNullOrEmpty(uri.Host);

    private static bool SendUrl(string address)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(3000);
            using var writer = new StreamWriter(client);
            writer.WriteLine(address);
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static async Task ReceiveUrlsAsync(App app, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(stop).ConfigureAwait(false);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                using var reader = new StreamReader(server);
                var data = new char[8193];
                var count = await reader.ReadBlockAsync(data.AsMemory(), timeout.Token).ConfigureAwait(false);
                var address = new string(data, 0, count).TrimEnd('\r', '\n');
                if (IsExternalUrl(address) && !stop.IsCancellationRequested)
                    await app.Dispatcher.InvokeAsync(() => (app.MainWindow as MainWindow)?.OpenExternal(address));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine(ex);
                break;
            }
        }
    }

    private static void ActivateExistingInstance()
    {
        using var current = Process.GetCurrentProcess();
        string? currentPath;
        try
        {
            currentPath = current.MainModule?.FileName;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return;
        }

        foreach (var process in Process.GetProcessesByName(current.ProcessName))
        {
            using (process)
            {
                if (process.Id == current.Id) continue;
                try
                {
                    var processPath = process.MainModule?.FileName;
                    if (string.IsNullOrWhiteSpace(currentPath) ||
                        !string.Equals(processPath, currentPath, StringComparison.OrdinalIgnoreCase)) continue;

                    var handle = process.MainWindowHandle;
                    if (handle == IntPtr.Zero) continue;
                    ShowWindow(handle, 9); // SW_RESTORE
                    SetForegroundWindow(handle);
                    return;
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // A process may exit while the second instance is locating its window.
                }
            }
        }
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr windowHandle);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr windowHandle, int command);
}
