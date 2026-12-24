using System.IO;
using System.Net.Http;
using System.Windows;

namespace BlatmetroBrowser;

public partial class MainWindow
{
    private readonly BrowserUpdater _updater = new();
    private BrowserUpdater.Release? _available;
    private BrowserUpdater.VerifiedInstaller? _verified;
    private CancellationTokenSource? _updateOperation;

    private void InitializeUpdates()
    {
        Preferences.CheckUpdate.Click += async (_, _) => await RunUpdateAsync(null);
        Preferences.DownloadUpdate.Click += async (_, _) =>
        {
            if (_available != null) await RunUpdateAsync(_available);
        };
        Preferences.CancelUpdate.Click += (_, _) =>
        {
            if (_updateOperation != null) _updateOperation.Cancel();
            else
            {
                _verified?.Dispose();
                _verified = null;
                UpdateControls("Установка отменена. Установщик удалён.");
            }
        };
        Preferences.InstallUpdate.Click += (_, _) =>
        {
            if (_verified == null) return;
            if (_downloadEntries.Any(d => d.InProgress))
            {
                UpdateControls("Дождитесь завершения остальных загрузок или отмените их.");
                return;
            }
            if (MessageBox.Show(this, "Сохраните работу во вкладках. Закрыть браузер и запустить установщик?",
                "Обновление Blatmetro Browser", MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes) return;
            Program.PendingUpdate = _verified;
            _verified = null;
            Close();
        };
    }

    private void UpdateControls(string text)
    {
        var busy = _updateOperation != null;
        Preferences.UpdateStatus.Text = text;
        Preferences.CheckUpdate.Visibility = !busy && _verified == null ? Visibility.Visible : Visibility.Collapsed;
        Preferences.DownloadUpdate.Visibility = !busy && _available != null && _verified == null ? Visibility.Visible : Visibility.Collapsed;
        Preferences.InstallUpdate.Visibility = _verified != null ? Visibility.Visible : Visibility.Collapsed;
        Preferences.CancelUpdate.Visibility = busy || _verified != null ? Visibility.Visible : Visibility.Collapsed;
        Preferences.UpdateProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task RunUpdateAsync(BrowserUpdater.Release? download)
    {
        if (_updateOperation != null || _verified != null) return;
        using var operation = new CancellationTokenSource();
        _updateOperation = operation;
        var status = "Операция отменена.";
        try
        {
            Preferences.UpdateProgress.IsIndeterminate = download == null;
            Preferences.UpdateProgress.Value = 0;
            if (download == null)
            {
                _available = null;
                UpdateControls("Проверяем GitHub Releases…");
                _available = await _updater.CheckAsync(CurrentVersion, operation.Token);
                status = _available == null ? "Доступных обновлений нет." :
                    $"Доступна версия {_available.Version} · {FormatBytes(_available.Size)}";
            }
            else
            {
                UpdateControls($"Загружаем версию {download.Version}…");
                var progress = new Progress<int>(percent =>
                {
                    if (_updateOperation != operation) return;
                    Preferences.UpdateProgress.Value = percent;
                    Preferences.UpdateStatus.Text = percent == 100 ? "Проверяем SHA-256…" : $"Загружено {percent}%";
                });
                var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Blatmetro", "Browser", "Updates");
                var file = await _updater.DownloadAsync(download, directory, progress, operation.Token);
                if (operation.IsCancellationRequested) file.Dispose();
                else
                {
                    _verified = file;
                    status = $"Версия {download.Version} готова к установке. Контрольная сумма SHA-256 совпала.";
                }
            }
        }
        catch (OperationCanceledException)
        {
            if (!operation.IsCancellationRequested) status = "Время ожидания истекло. Проверьте подключение к интернету.";
        }
        catch (HttpRequestException e)
        {
            status = e.StatusCode == null ? "Нет связи с GitHub. Проверьте подключение и повторите попытку."
                : $"GitHub вернул HTTP {(int)e.StatusCode}. Повторите попытку позже.";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ObjectDisposedException)
        {
            status = $"Не удалось обновить браузер. {e.Message}";
        }
        finally
        {
            _updateOperation = null;
            UpdateControls(status);
        }
    }

    private void StopUpdates()
    {
        _updateOperation?.Cancel();
        _verified?.Dispose();
        _updater.Dispose();
    }
}
