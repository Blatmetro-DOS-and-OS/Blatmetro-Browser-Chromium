using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CefSharp;

namespace BlatmetroBrowser;

public partial class MainWindow
{
    private const string SettingsAddress = "blatmetro://settings";
    internal static readonly Version CurrentVersion = Version.Parse(
        typeof(MainWindow).Assembly.GetName().Version!.ToString(3));

    private void InitializeSettings()
    {
        var view = Preferences;
        view.CurrentVersion.Text = view.AboutVersion.Text = $"Blatmetro Browser {CurrentVersion} (x64)";
        view.EngineVersion.Text = $"Chromium {Cef.ChromiumVersion} · CefSharp {Cef.CefSharpVersion}";
        view.DownloadPath.Text = GetDownloadsDirectory();
        view.Engine.ItemsSource = _searchEngineOptions;
        BindSelection(view.Engine, SearchEngineBox);
        BindSelection(view.Theme, ThemeModeBox);
        view.Startup.SelectedIndex = _preferences.RestoreTabs ? 2 : _preferences.StartWithHome ? 1 : 0;
        view.RestoreTabs.IsChecked = _preferences.RestoreTabs;
        view.Startup.SelectionChanged += (_, _) =>
        {
            _preferences.RestoreTabs = view.Startup.SelectedIndex == 2;
            _preferences.StartWithHome = view.Startup.SelectedIndex == 1;
            view.RestoreTabs.IsChecked = _preferences.RestoreTabs;
            if (!_preferences.RestoreTabs) _preferences.Session = [];
            SaveSettings();
        };
        view.RestoreTabs.Click += (_, _) => view.Startup.SelectedIndex = view.RestoreTabs.IsChecked == true ? 2 : 0;
        HomeButton.Visibility = _preferences.ShowHome ? Visibility.Visible : Visibility.Collapsed;
        Configure(view.ShowHome, _preferences.ShowHome, value =>
        {
            _preferences.ShowHome = value;
            HomeButton.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        });
        view.DefaultBrowser.Click += (_, _) =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    "ms-settings:defaultapps?registeredAppUser=Blatmetro%20Browser") { UseShellExecute = true });
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Приложения по умолчанию");
            }
        };
        Configure(view.Bookmarks, _preferences.ShowBookmarks, value =>
        {
            _preferences.ShowBookmarks = value;
            ApplyBookmarksVisibility();
        });
        Configure(view.TabHome, _preferences.HomeInNewTab, value => _preferences.HomeInNewTab = value);
        Configure(view.ShowDownloads, _preferences.ShowDownloadsOnStart, value => _preferences.ShowDownloadsOnStart = value);
        Configure(view.LimitFrames, _preferences.LimitFrameRate, value =>
        {
            _preferences.LimitFrameRate = value;
            foreach (var tab in _tabs.Where(t => t.Browser.IsBrowserInitialized))
            {
                using var host = tab.Browser.GetBrowserHost();
                host.WindowlessFrameRate = value ? 15 : 30;
            }
        });

        InitializeHomePage();
        view.Downloads.Click += (_, _) => OpenDownloads();
        view.ClearCache.Click += ClearCache_Click;

        static void BindSelection(ComboBox settings, ComboBox toolbar) =>
            settings.SetBinding(ComboBox.SelectedValueProperty, new Binding("SelectedValue")
            {
                Source = toolbar, Mode = BindingMode.TwoWay
            });

        void Configure(CheckBox setting, bool current, Action<bool> update)
        {
            setting.IsChecked = current;
            setting.Click += (_, _) =>
            {
                update(setting.IsChecked == true);
                SaveSettings();
            };
        }
    }

    private sealed record HomeChoice(string Name, System.Windows.Media.ImageSource Icon, string? Address);

    private static string? NormalizeHomeAddress(string? input)
    {
        var value = input?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length > 8192 || value.Any(char.IsWhiteSpace) ||
            value.Any(char.IsControl) || value.Contains('\\')) return null;
        if (!value.Contains("://")) value = "https://" + value;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            !uri.IsWellFormedOriginalString() || uri.Host.Length == 0 || uri.UserInfo.Length != 0 ||
            uri.HostNameType == UriHostNameType.Basic || uri.AbsoluteUri.Length > 8192) return null;
        return uri.AbsoluteUri;
    }

    private void InitializeHomePage()
    {
        var view = Preferences;
        var choices = _searchEngineOptions.Select(engine => new HomeChoice(engine.Name, engine.Icon,
            new Uri(SearchEngines[engine.Name]).GetLeftPart(UriPartial.Authority) + "/")).ToList();
        var custom = new HomeChoice("Свой адрес", Icon, null);
        choices.Insert(1, custom);
        view.Home.ItemsSource = choices;
        view.Home.SelectedItem = choices.FirstOrDefault(choice => choice.Address == HomeAddress) ?? custom;
        HomeButton.ToolTip = $"Домашняя страница — {HomeAddress}";
        if (ReferenceEquals(view.Home.SelectedItem, custom))
        {
            view.HomeEditor.Visibility = Visibility.Visible;
            view.HomeUrl.Text = HomeAddress;
            view.HomeStatus.Text = "Этот адрес используется как домашняя страница.";
        }

        bool SaveAddress(string address)
        {
            if (address == HomeAddress) return true;
            var previous = _preferences.HomeAddress;
            _preferences.HomeAddress = address;
            if (!SaveSettings())
            {
                _preferences.HomeAddress = previous;
                return false;
            }
            HomeButton.ToolTip = $"Домашняя страница — {address}";
            return true;
        }

        void SaveCustomAddress()
        {
            var address = NormalizeHomeAddress(view.HomeUrl.Text);
            if (address == null)
            {
                view.HomeStatus.Text = "Укажите адрес сайта без логина и пароля, например https://example.org.";
                view.HomeUrl.Focus();
                return;
            }
            if (!SaveAddress(address)) return;
            view.HomeUrl.Text = address;
            view.HomeStatus.Text = "Домашняя страница сохранена.";
        }

        view.Home.SelectionChanged += (_, _) =>
        {
            if (view.Home.SelectedItem is not HomeChoice choice) return;
            view.HomeEditor.Visibility = choice == custom ? Visibility.Visible : Visibility.Collapsed;
            if (choice.Address != null)
            {
                if (!SaveAddress(choice.Address))
                    view.Home.SelectedItem = choices.FirstOrDefault(item => item.Address == HomeAddress) ?? custom;
            }
            else
            {
                view.HomeStatus.Text = view.HomeUrl.Text == HomeAddress
                    ? "Этот адрес используется как домашняя страница."
                    : "Введите адрес сайта и нажмите «Сохранить».";
                view.HomeUrl.Focus();
                view.HomeUrl.SelectAll();
            }
        };
        view.HomeUrl.TextChanged += (_, _) => view.HomeStatus.Text = "Нажмите Enter или «Сохранить», чтобы применить адрес.";
        view.SaveHome.Click += (_, _) => SaveCustomAddress();
        view.HomeUrl.KeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            e.Handled = true;
            SaveCustomAddress();
        };
    }

    private async void ClearCache_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Очистить кэш сайтов для всех вкладок?", "Blatmetro Browser",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;

        Preferences.ClearCache.IsEnabled = false;
        try
        {
            await ClearSharedCacheAsync();
            Preferences.CacheStatus.Text = "Кэш очищен.";
        }
        catch (Exception ex)
        {
            Preferences.CacheStatus.Text = $"Не удалось очистить кэш. {ex.Message}";
        }
        finally { Preferences.ClearCache.IsEnabled = true; }
    }

    // Settings can be the only remaining tab, with no live Chromium renderer.
    private static async Task ClearSharedCacheAsync()
    {
        using var context = Cef.GetGlobalRequestContext();
        var completion = new TaskCompletionCallback();
        context.ClearHttpCache(completion);
        await completion.Task;
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => OpenSettings();

    private void OpenSettings()
    {
        CloseMainMenu();
        var existing = _tabs.FirstOrDefault(tab => tab.IsSettingsTab);
        if (existing == null) AddTab(settings: true);
        else SelectTab(existing);
        Preferences.Sections.Focus();
    }

    private void RefreshTabSurface(BrowserTab tab)
    {
        if (tab != _activeTab) return;
        var settings = tab.IsSettingsTab;
        Title = settings ? "Настройки — Blatmetro Browser" : "Blatmetro Browser";
        Preferences.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        PageZoom.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        ReloadButton.IsEnabled = !settings;
        var failure = tab.Error;
        Failure.Visibility = failure != null ? Visibility.Visible : Visibility.Collapsed;
        tab.Browser.Visibility = settings || failure != null ? Visibility.Hidden : Visibility.Visible;
        var downloads = tab.IsDownloadsTab && IsTrustedPage(tab.Browser.Address, TrustedLocalPage.Downloads);
        var address = settings ? SettingsAddress : downloads ? DownloadsAddress : failure?.Address ?? tab.Browser.Address;
        if (failure != null) Failure.ShowError(failure.Info, failure.Address, failure.Diagnostic);
        AddressBox.Text = IsNewTabAddress(address) ? string.Empty : address ?? string.Empty;
        UpdateSecurityIndicator(address);
        if (settings || downloads)
        {
            SecurityIndicator.Text = settings ? "⚙" : "↓";
            SecurityIndicator.ToolTip = "Внутренняя страница Blatmetro Browser";
        }
        else if (failure != null)
        {
            SecurityIndicator.Text = "⚠";
            SecurityIndicator.Foreground = System.Windows.Media.Brushes.OrangeRed;
            SecurityIndicator.ToolTip = failure.Info.Title;
        }
        UpdateNavigationButtons();
        UpdateBookmarkButton();
    }
}
