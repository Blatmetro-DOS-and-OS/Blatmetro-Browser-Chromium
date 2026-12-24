using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CefSharp;

namespace BlatmetroBrowser;

public partial class MainWindow
{
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr param, IntPtr position);

    private static readonly object LogGate = new();
    private static void Log(string message)
    {
        lock (LogGate) File.AppendAllText("checks.txt", message + Environment.NewLine);
    }

    private static void Check(bool value, string name)
    {
        if (!value) throw new Exception(name);
        Log("PASS " + name);
    }

    private static async Task Until(Func<bool> condition, string name, int minutes = 5)
    {
        var deadline = DateTime.UtcNow.AddMinutes(minutes);
        while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(120);
        Check(condition(), name);
    }

    private static void Capture(FrameworkElement view, string name)
    {
        view.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
        var surface = new DrawingVisual();
        using (var dc = surface.RenderOpen())
        {
            var bounds = new Rect(view.RenderSize);
            dc.DrawRectangle(Window.GetWindow(view).Background, null, bounds);
            dc.DrawRectangle(new VisualBrush(view), null, bounds);
        }
        bitmap.Render(surface);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(name + ".png");
        encoder.Save(file);
    }

    // CEF can report a committed document before its first WPF frame, especially
    // after a tab switch or resize. Wait for the new-tab artwork to be painted.
    private static bool HasNewTabFrame(FrameworkElement browser)
    {
        if (!browser.IsVisible || browser.RenderSize.IsEmpty) return false;
        var bitmap = new RenderTargetBitmap(96, 64, 96, 96, PixelFormats.Pbgra32);
        var surface = new DrawingVisual();
        using (var dc = surface.RenderOpen())
            dc.DrawRectangle(new VisualBrush(browser), null, new Rect(0, 0, 96, 64));
        bitmap.Render(surface);
        var pixels = new byte[96 * 64 * 4];
        bitmap.CopyPixels(pixels, 96 * 4, 0);
        var red = pixels.Where((_, index) => index % 4 == 2).ToArray();
        return red.Max() - red.Min() > 80;
    }

    internal void StartChecks()
    {
        // WPF disallows ShowActivated=false with an initially maximized window.
        ShowActivated = WindowState == WindowState.Maximized;
        ShowInTaskbar = false;
        // Exercise real startup placement without covering the user's desktop.
        Opacity = 0;
        Log("Startup");
        Show();
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(RunChecks));
    }

    private void CheckWorkArea(string state)
    {
        UpdateLayout();
        var root = (Grid)Content;
        var handle = new WindowInteropHelper(this).Handle;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(handle, 2), ref info)) throw new Exception("Monitor info");
        var work = info.WorkArea;
        var start = TitleFrame.PointToScreen(new Point(0, 0));
        var end = root.PointToScreen(new Point(root.ActualWidth, root.ActualHeight));
        var close = TitleFrame.CloseButton;
        var button = close.PointToScreen(new Point(close.ActualWidth, close.ActualHeight));
        Log($"{state}: work={work.Left},{work.Top}..{work.Right},{work.Bottom} " +
            $"content={start}..{end} margin={root.Margin} restore={RestoreBounds} close={button}");
        Check(TitleFrame.IsVisible && close.IsVisible && start.X >= work.Left - 1 && start.Y >= work.Top - 1 &&
            end.X <= work.Right + 1 && end.Y <= work.Bottom + 1 && button.X <= work.Right + 1 &&
            button.Y > work.Top && button.Y <= work.Bottom, state + " caption, buttons and content within work area");
        if (WindowState == WindowState.Maximized)
            Check(Math.Abs(end.X - start.X - (work.Right - work.Left)) <= 2 &&
                  Math.Abs(end.Y - start.Y - (work.Bottom - work.Top)) <= 2, state + " fills work area");
    }

    private async void RunChecks()
    {
        try
        {
            var tab = _activeTab!;
            var work = SystemParameters.WorkArea;
            Log($"Desktop {SystemParameters.PrimaryScreenWidth} x {SystemParameters.PrimaryScreenHeight}, work {work}");
            Check(WindowState == (work.Height < 820 || work.Width < 1280 ? WindowState.Maximized : WindowState.Normal),
                "adaptive startup");
            CheckWorkArea("startup");
            tab.Browser.LoadError += (_, e) => Log($"LoadError {e.ErrorCode} {e.FailedUrl}");
            tab.Browser.FrameLoadEnd += (_, e) => Log($"FrameLoadEnd {e.HttpStatusCode} {e.Url}");
            Check(_selectedTheme == "Dark" && _selectedSearchEngine == "Google" &&
                _bookmarks.Count == 1 && _downloadEntries.Count == 1, "0.4.7 profile");
            await Until(() => tab.Browser.IsBrowserInitialized && !tab.Browser.IsLoading &&
                tab.Browser.Title == "Новая вкладка — Blatmetro Browser" &&
                IsNewTabAddress(tab.Browser.Address), "CEF first document", minutes: 15);
            await Until(() => HasNewTabFrame(tab.Browser), "startup new-tab frame");
            Capture((Grid)Content, "main-dark");
            MainMenuPopup.IsOpen = true;
            await Task.Delay(350);
            Check(ExtensionsPreview.IsVisible && !ExtensionsPreview.IsEnabled, "disabled extensions preview");
            Capture((FrameworkElement)MainMenuPopup.Child, "menu");
            CloseMainMenu();
            SettingsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var settings = _activeTab!;
            await Task.Delay(350);
            Check(_tabs.Count == 2 && settings.IsSettingsTab && settings.Title.Text == "Настройки" &&
                Preferences.IsVisible && Window.GetWindow(Preferences) == this && OwnedWindows.Count == 0 &&
                !tab.Browser.IsVisible && BrowserHost.Children.Count == 1, "native settings tab from menu");
            Check(Icon != null && TitleFrame.IsVisible && Title == "Настройки — Blatmetro Browser" &&
                AddressBox.Text == SettingsAddress && !ReloadButton.IsEnabled && !BookmarkButton.IsEnabled,
                "shared frame and internal address");
            Capture((Grid)Content, "settings-dark");
            if (Preferences.ActualHeight >= 505 && Preferences.ActualWidth >= 1280)
                Check(Preferences.Scroller.ScrollableHeight < 1 && Preferences.Sections.Items.Count == 9,
                    "general settings fit available height");
            Check(HomeAddress == DefaultHomeAddress && Preferences.Home.SelectedIndex == 0,
                "default DuckDuckGo for previous profiles");
            void ChooseHome(string name) => Preferences.Home.SelectedItem =
                Preferences.Home.Items.Cast<HomeChoice>().Single(choice => choice.Name == name);
            void SaveCustomHome(string text)
            {
                ChooseHome("Свой адрес");
                Preferences.HomeUrl.Text = text;
                Preferences.SaveHome.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            ChooseHome("Яндекс");
            Check(HomeAddress == "https://yandex.ru/" && _selectedSearchEngine == "Google",
                "home preset independent of search");
            SaveCustomHome("example.org/start?query=1#test");
            const string customUrl = "https://example.org/start?query=1#test";
            Check(HomeAddress == customUrl && ReadJson<BrowserSettings>(_settingsFile)?.HomeAddress == customUrl,
                "save custom home and default to https");
            await Task.Delay(150);
            Capture((Grid)Content, "settings-home");
            foreach (var invalid in new[] { "", "bad url", "javascript:alert(1)", "file:///C:/test", "https://user:pass@example.com/" })
            {
                SaveCustomHome(invalid);
                Check(HomeAddress == customUrl && ReadJson<BrowserSettings>(_settingsFile)?.HomeAddress == customUrl,
                    "invalid home keeps saved page");
            }
            ChooseHome("DuckDuckGo");
            for (var i=0; i<9; i++)
            {
                Preferences.Sections.SelectedIndex = i;
                Check(Preferences.Cards.Children[i].Visibility == Visibility.Visible, "settings section " + i);
            }
            SelectTab(tab);
            Check(!Preferences.IsVisible && Title == "Blatmetro Browser" && tab.Browser.IsVisible &&
                ReloadButton.IsEnabled && BookmarkButton.IsEnabled, "return to web tab");
            Navigate(SettingsAddress + "/");
            OpenSettings();
            Check(_activeTab == settings && _tabs.Count == 2 && Preferences.Sections.SelectedIndex == 8,
                "reuse settings tab and retain section");
            Preferences.Sections.SelectedIndex = 0;
            Preferences.Theme.SelectedValue = "Light";
            Preferences.Engine.SelectedValue = "DuckDuckGo";
            await Task.Delay(250);
            Check(_selectedTheme == "Light" && _selectedSearchEngine == "DuckDuckGo", "two-way theme and search");
            Capture((Grid)Content, "settings-light");
            if (WindowState == WindowState.Maximized)
            {
                TitleFrame.Maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(() => WindowState == WindowState.Normal, "restore from startup");
                await Task.Delay(250);
                CheckWorkArea("restored");
                Capture((Grid)Content, "settings-restored");
            }
            var originalSize = (Width,Height);
            Width = 820;
            Height = 540;
            await Task.Delay(250);
            Capture((Grid)Content, "settings-small");
            Preferences.Scroller.ScrollToEnd();
            await Task.Delay(120);
            Check(Preferences.Scroller.VerticalOffset > 0, "scroll compact settings");
            Preferences.Scroller.ScrollToTop();
            (Width,Height) = originalSize;
            var close = (Button)((StackPanel)settings.Header.Child).Children[1];
            close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(_activeTab == tab && _tabs.Count == 1 && !Preferences.IsVisible, "close settings tab");
            await Until(() => HasNewTabFrame(tab.Browser), "restored new-tab frame");
            await Task.Delay(750);
            Capture((Grid)Content,"main-restored");
            var handle = new WindowInteropHelper(this).Handle;
            int Hit(int x,int y)
            {
                var point = PointToScreen(new Point(x,y));
                return SendMessage(handle,0x84,0,(IntPtr)(((int)point.Y << 16) | ((int)point.X & 65535))).ToInt32();
            }
            Log($"Hits {Hit(500,20)} {Hit(1,200)} {Hit(200,1)}");
            Check(Hit(500,20) == 2 && Hit(1,200) == 10 && Hit(200,1) == 12, "caption drag and resizing hit tests");
            TitleFrame.Maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => WindowState == WindowState.Maximized,"maximize");
            Check(TitleFrame.Maximize.ToolTip as string == "Восстановить", "restore label");
            await Task.Delay(300);
            CheckWorkArea("maximized");
            var fits = await tab.Browser.EvaluateScriptAsync(
                "document.querySelector('.mark').getBoundingClientRect().top >= 0 && " +
                "document.querySelector('.hint').getBoundingClientRect().bottom <= innerHeight && " +
                "document.documentElement.scrollWidth <= innerWidth");
            Check(fits.Success && fits.Result is true, "new tab fits viewport");
            await Until(() => HasNewTabFrame(tab.Browser), "maximized new-tab frame");
            Capture((Grid)Content,"main");
            EnterFullscreen();
            await Task.Delay(200);
            ExitFullscreen();
            await Task.Delay(300);
            Check(WindowState == WindowState.Maximized, "F11 restores maximized window");
            CheckWorkArea("after F11");
            TitleFrame.Maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => WindowState == WindowState.Normal,"restore");
            TitleFrame.Minimize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => WindowState == WindowState.Minimized,"minimize");
            SystemCommands.RestoreWindow(this);
            await Until(() => WindowState == WindowState.Normal,"restore from taskbar");
            EnterFullscreen();
            Check(TitleFrame.Visibility == Visibility.Collapsed, "fullscreen hidden frame");
            ExitFullscreen();
            Check(!_isFullscreen && TitleFrame.IsVisible, "F11");
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int status = 404;
            var address = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
            async Task Respond(TcpClient client)
            {
                using (client)
                try
                {
                    var stream = client.GetStream();
                    var request = new byte[8192];
                    var count = await stream.ReadAsync(request);
                    if (count == 0) return;
                    var firstLine = Encoding.ASCII.GetString(request,0,count).Split('\r')[0];
                    Log("Server " + firstLine);
                    if (firstLine.StartsWith("GET /sample.txt ") || firstLine.StartsWith("GET /slow.txt "))
                    {
                        bool slow = firstLine.StartsWith("GET /slow.txt ");
                        var name = slow ? "slow.txt" : "sample.txt";
                        var block = Encoding.UTF8.GetBytes(new string('a', 8192));
                        var blocks = slow ? 4096 : 2;
                        var header = $"HTTP/1.1 200 OK\r\nContent-Disposition: attachment; filename=\"{name}\"\r\n" +
                                     $"Content-Type: text/plain\r\nContent-Length: {blocks * block.Length}\r\nConnection: close\r\n\r\n";
                        await stream.WriteAsync(Encoding.ASCII.GetBytes(header));
                        for (int i = 0; i < blocks; i++)
                        {
                            await stream.WriteAsync(block);
                            if (slow) await Task.Delay(120);
                        }
                        return;
                    }
                    var response = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} Test\r\nContent-Type: text/html\r\nConnection: close\r\nCache-Control: no-store\r\nContent-Length: 2\r\n\r\nOK");
                    await stream.WriteAsync(response);
                }
                catch (IOException ex) { Log(ex.Message); }
            }
            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var client = await listener.AcceptTcpClientAsync();
                        _ = Respond(client);
                    }
                }
                catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException) { }
            });
            foreach (var code in new [] {404,403,500,502,503})
            {
                status = code;
                Log("Navigate " + address + code);
                Navigate(address+code);
                await Until(()=>tab.Error?.Info.Code == "HTTP "+code, "HTTP "+code);
                if (code == 404)
                {
                    Capture(Failure, "error-light");
                    OpenSettings();
                    Check(Preferences.IsVisible && !Failure.IsVisible, "hide error when settings open");
                    CloseTab(_activeTab!);
                    Check(Failure.IsVisible && AddressBox.Text == address+code, "restore error tab");
                }
            }
            status = 200;
            Failure.Retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>tab.Error == null && !tab.Browser.IsLoading,"retry 200");
            Navigate(SettingsAddress);
            var fromSettings = _activeTab!;
            SaveCustomHome(address+"from-settings");
            HomeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => !Preferences.IsVisible && _activeTab == fromSettings &&
                !fromSettings.IsSettingsTab && fromSettings.Browser.IsBrowserInitialized &&
                !fromSettings.Browser.IsLoading && fromSettings.Browser.Address == address+"from-settings" &&
                fromSettings.Browser.IsVisible, "navigate to custom home in settings tab");
            CloseTab(fromSettings);
            OpenSettings();
            Preferences.TabHome.IsChecked = true;
            Preferences.TabHome.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            AddTab();
            Check(_activeTab!.Browser.Address == address+"from-settings", "use custom home in new tabs");
            CloseTab(_activeTab);
            Preferences.TabHome.IsChecked = false;
            Preferences.TabHome.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            ChooseHome("DuckDuckGo");
            CloseTab(_activeTab!);
            await CheckDownloadsAsync(tab, address);
            listener.Stop();
            // Chromium may already have a second connection to the listening port.
            // Reserve another loopback port without accepting any connections on it.
            using var refused = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            refused.ExclusiveAddressUse = true;
            refused.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            Navigate($"http://{refused.LocalEndPoint}/offline");
            await Until(()=>tab.Error?.Info.Code=="ERR_CONNECTION_REFUSED","connection refused");
            ThemeModeBox.SelectedValue = "Dark";
            await Task.Delay(200);
            Capture(Failure,"error-dark");
            foreach (var error in new[]{CefErrorCode.CertCommonNameInvalid,CefErrorCode.SslProtocolError,
                    CefErrorCode.NameNotResolved,CefErrorCode.InternetDisconnected,CefErrorCode.TimedOut})
            {
                var info = PageError.FromNetwork(error)!;
                Failure.ShowError(info,address,"test");
                Check(Failure.Code.Text == info.Code,info.Code);
            }
            Failure.Home.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(AddressBox.Text == DefaultHomeAddress, "DuckDuckGo home");
            AddTab();
            Check(_tabs.Count == 2,"new tab");
            CloseTab(_activeTab!);
            Check(_activeTab == tab, "close tab");
            OpenSettings();
            CloseTab(tab);
            Check(_tabs.Count == 1 && BrowserHost.Children.Count == 0 && Preferences.IsVisible, "only settings tab");
            await ClearSharedCacheAsync().WaitAsync(TimeSpan.FromMinutes(2));
            Log("PASS isolated cache clear without web tabs");
            CloseTab(_activeTab!);
            Check(_tabs.Count == 1 && !Preferences.IsVisible && !_activeTab!.IsSettingsTab, "close last settings tab");
            Log("PASS completed");
        }
        catch (Exception ex) { Log("FAIL " + ex); }
        finally { Log("Closing"); TitleFrame.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
    }

    private async Task CheckDownloadsAsync(BrowserTab source, string address)
    {
        var folder = GetDownloadsDirectory();
        Check(folder == Path.Combine(AppContext.BaseDirectory, "Downloads"), "isolated download folder");
        Directory.CreateDirectory(folder);
        var existing = Path.Combine(folder, "sample.txt");
        File.WriteAllText(existing, "keep");
        _preferences.ShowDownloadsOnStart = true;
        SelectTab(source);
        Navigate(address + "sample.txt");
        await Until(() => _downloadEntries.Any(item => item.Complete), "CEF file download", 2);
        var saved = _downloadEntries.Single(item => item.Complete);
        Log($"Saved: {saved.Name}, {saved.Received}/{saved.Total}, {saved.Status}");
        Check(File.ReadAllText(existing) == "keep" && File.ReadAllText(saved.Path) == new string('a', 16384) &&
            saved.Name == Path.GetFileName(saved.Path) && saved.Path != existing && saved.Progress == 100,
            "downloaded bytes, unique name and existing file intact");
        var downloads = _activeTab!;
        Check(downloads.IsDownloadsTab, "automatic downloads tab");
        DownloadsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(downloads == _activeTab && _tabs.Count == 2, "reuse downloads tab from menu");
        await Until(() => downloads.Browser.IsBrowserInitialized && !downloads.Browser.IsLoading &&
            downloads.Browser.Title == "Загрузки — Blatmetro Browser", "downloads page loaded", 2);

        async Task WaitForPage(string expression, string name)
        {
            var until = DateTime.UtcNow.AddSeconds(50);
            while (DateTime.UtcNow < until)
            {
                var result = await downloads.Browser.EvaluateScriptAsync(expression);
                if (result.Success && result.Result is true) { Log("PASS " + name); return; }
                await Task.Delay(200);
            }
            throw new Exception(name);
        }
        await WaitForPage("document.querySelector('#items').innerText.includes('Открыть файл') && " +
            "getComputedStyle(document.body).backgroundColor === 'rgb(245, 247, 251)'", "light downloads and file action");
        await Task.Delay(300);
        Capture((Grid)Content, "downloads-light");
        ThemeModeBox.SelectedValue = "Dark";
        await WaitForPage("getComputedStyle(document.body).backgroundColor === 'rgb(16, 19, 27)'", "dark downloads");
        SelectTab(source);
        Navigate(address + "slow.txt");
        await Until(() => _downloadEntries.Any(item => item.InProgress && item.Received > 0),
            "download progress", 2);
        await WaitForPage("Array.from(document.querySelectorAll('button')).some(b=>b.textContent==='Отменить')",
            "download cancellation available");
        var active = _downloadEntries.Single(item => item.InProgress);
        downloads.Browser.ConsoleMessage += (_, e) => Log($"Downloads console: {e.Message}");
        Check(AddressBox.Text == DownloadsAddress, "internal downloads address");
        Log($"Active {active.Key} {active.Name} {active.Received} disposed={active.Callback?.IsDisposed}");
        var cancel = await downloads.Browser.EvaluateScriptAsync(
            "Array.from(document.querySelectorAll('button')).find(b=>b.textContent==='Отменить').click()");
        Check(cancel.Success, "cancel from downloads page");
        await Until(() => active.CancelRequested, "cancel reached browser", 1);
        await Until(() => !active.InProgress && !active.Complete, "cancelled transfer stopped", 1);
        await Until(() => !File.Exists(Path.Combine(folder, "slow.txt")), "no incomplete final file", 1);
        await Task.Delay(500);
        Capture((Grid)Content, "downloads-dark");
        var history = ReadJson<List<DownloadRecord>>(_downloadsFile)!;
        Check(history.Any(item => item.Key == saved.Key && item.Complete) &&
            history.Any(item => item.Key == active.Key && !item.InProgress && !item.Complete) &&
            history.Any(item => item.Name == "example"), "download history with previous entries");
        CloseTab(downloads);
        _preferences.ShowDownloadsOnStart = false;
        ThemeModeBox.SelectedValue = "Light";
    }
}
