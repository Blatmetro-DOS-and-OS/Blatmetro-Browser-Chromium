using CefSharp;

namespace BlatmetroBrowser;

public partial class MainWindow
{
    private sealed record FailedNavigation(PageError Info, string Address, string Diagnostic);

    private static bool IsWebAddress(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";

    private void ReloadTab()
    {
        if (_activeTab?.IsSettingsTab == true) return;
        if (_activeTab?.Error is { } error)
        {
            _activeTab.Browser.LoadUrl(error.Address);
            return;
        }
        _activeTab?.Browser.Reload();
    }

    private void WatchNavigation(BrowserTab tab)
    {
        var browser = tab.Browser;
        string? requested = null;

        void Post(Action update)
        {
            if (Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (!_tabs.Contains(tab)) return;
                update();
            });
        }

        browser.RequestHandler = new NavigationHandler(url => Post(() =>
        {
            requested = url;
            if (tab.Error == null) return;
            tab.Error = null;
            RefreshTabSurface(tab);
        }), command => Post(() =>
        {
            if (tab.IsDownloadsTab && IsTrustedPage(browser.Address, TrustedLocalPage.Downloads))
                HandlePageMessage(command, TrustedLocalPage.Downloads);
        }));

        void Fail(PageError error, string address, string diagnostic)
        {
            Post(() =>
            {
                if (requested != null && requested != address && browser.Address != address) return;
                tab.Error = new FailedNavigation(error, address, diagnostic);
                tab.Title.Text = error.Code;
                RefreshTabSurface(tab);
            });
        }

        browser.LoadError += (_, e) =>
        {
            if (!e.Frame.IsMain || !IsWebAddress(e.FailedUrl)) return;
            var error = PageError.FromNetwork(e.ErrorCode);
            if (error != null) Fail(error, e.FailedUrl, $"{e.ErrorText} ({(int)e.ErrorCode})");
        };
        browser.FrameLoadEnd += (_, e) =>
        {
            if (!e.Frame.IsMain || !IsWebAddress(e.Url)) return;
            var error = PageError.FromHttp(e.HttpStatusCode);
            if (error != null) Fail(error, e.Url, error.Title);
        };
    }

    // Retain CefSharp's default rejection of invalid certificates.
    private sealed class NavigationHandler(Action<string> start, Action<string> downloadCommand)
        : CefSharp.Handler.RequestHandler
    {
        protected override bool OnBeforeBrowse(IWebBrowser control, IBrowser browser, IFrame frame,
            IRequest request, bool userGesture, bool isRedirect)
        {
            if (!frame.IsMain) return false;
            // Only the packaged file list can issue actions. Consume the request
            // locally so Chromium never leaves the list or loads a command URL.
            if (request.Url.Contains("?download:", StringComparison.Ordinal) &&
                IsTrustedPage(request.Url, TrustedLocalPage.Downloads))
            {
                if (!isRedirect && IsTrustedPage(frame.Url, TrustedLocalPage.Downloads))
                    downloadCommand(new Uri(request.Url).Query.TrimStart('?'));
                return true;
            }
            if (!request.Url.StartsWith("chrome-error:", StringComparison.OrdinalIgnoreCase))
                start(request.Url);
            return false;
        }
    }
}
