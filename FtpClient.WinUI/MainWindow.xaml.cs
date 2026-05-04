using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Wpf.Ui.Appearance;
using FluentWindow = Wpf.Ui.Controls.FluentWindow;
using WindowBackdropType = Wpf.Ui.Controls.WindowBackdropType;
using FtpClient.WinUI.Models;
using FtpClient.WinUI.Services;
using Microsoft.VisualBasic;

namespace FtpClient.WinUI;

public partial class MainWindow : FluentWindow
{
    private readonly ObservableCollection<RemoteItem> _remoteItems = [];
    private readonly ObservableCollection<LocalItem> _localItems = [];
    private readonly ObservableCollection<TransferJob> _transferJobs = [];
    private readonly SettingsService _settingsService = new();
    private readonly object _queueLock = new();
    private AppSettings _settings = new();
    private IRemoteFileClient? _client;
    private ConnectionSettings? _activeSettings;
    private string _localPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private bool _isBusy;
    private bool _isQueueRunning;
    private bool _isQueuePaused;
    private CancellationTokenSource? _queueCancellation;
    private bool _isApplyingProfile;

    public MainWindow()
    {
        InitializeComponent();
        RemoteItemsGrid.ItemsSource = _remoteItems;
        LocalItemsGrid.ItemsSource = _localItems;
        TransferQueueGrid.ItemsSource = _transferJobs;
        LoadSettings();
        LoadLocalDirectory(_localPath);
        UpdateConnectionState(false);
    }

    private async void ConnectButton_Click(object sender, RoutedEventArgs e)
    {
        await RunBusyAsync("Подключение...", async () =>
        {
            var settings = ReadSettings();
            settings.Normalize();

            await DisconnectCurrentClientAsync(clearActiveSettings: false);
            _activeSettings = settings;
            _client = RemoteFileClientFactory.Create(settings.Protocol);
            await _client.ConnectAsync(settings);
            await LoadDirectoryAsync(_client.CurrentPath);

            StatusText.Text = settings.DisplayName;
            HintText.Text = "Подключение установлено. Двойной клик по папке открывает её.";
            UpdateConnectionState(true);
        });
    }

    private async void DisconnectButton_Click(object sender, RoutedEventArgs e)
    {
        await RunBusyAsync("Отключение...", async () =>
        {
            await DisconnectCurrentClientAsync(clearActiveSettings: true);
            _remoteItems.Clear();
            PathText.Text = "/";
            StatusText.Text = "Не подключено";
            HintText.Text = "Выбери профиль или введи данные сервера.";
            UpdateConnectionState(false);
        });
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        if (_client is null)
        {
            return;
        }

        await RunBusyAsync("Обновление удалённого списка...", () => LoadDirectoryAsync(_client.CurrentPath));
    }

    private async void UpButton_Click(object sender, RoutedEventArgs e)
    {
        if (_client is null)
        {
            return;
        }

        var parent = RemotePath.Parent(_client.CurrentPath);
        await RunBusyAsync("Переход в родительскую удалённую папку...", () => LoadDirectoryAsync(parent));
    }

    private async void RemoteItemsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_client is null || RemoteItemsGrid.SelectedItem is not RemoteItem item || !item.IsDirectory)
        {
            return;
        }

        await RunBusyAsync("Открытие удалённой папки...", () => LoadDirectoryAsync(item.FullPath));
    }

    private void LocalItemsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LocalItemsGrid.SelectedItem is LocalItem { IsDirectory: true } item)
        {
            LoadLocalDirectory(item.FullPath);
        }
    }

    private void LocalRefreshButton_Click(object sender, RoutedEventArgs e) => LoadLocalDirectory(_localPath);

    private void LocalUpButton_Click(object sender, RoutedEventArgs e)
    {
        var parent = Directory.GetParent(_localPath);
        if (parent is not null)
        {
            LoadLocalDirectory(parent.FullName);
        }
    }

    private void QueueUploadButton_Click(object sender, RoutedEventArgs e)
    {
        if (_client is null)
        {
            MessageBox.Show(this, "Сначала подключитесь к серверу.", "Очередь", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (LocalItemsGrid.SelectedItem is not LocalItem item || item.IsDirectory)
        {
            MessageBox.Show(this, "Выберите локальный файл для загрузки.", "Загрузка", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        EnqueueUpload(item);
    }

    private void QueueDownloadButton_Click(object sender, RoutedEventArgs e)
    {
        if (_client is null)
        {
            MessageBox.Show(this, "Сначала подключитесь к серверу.", "Очередь", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (RemoteItemsGrid.SelectedItem is not RemoteItem item || item.IsDirectory)
        {
            MessageBox.Show(this, "Выберите удалённый файл для скачивания.", "Скачивание", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        EnqueueDownload(item);
    }

    private async void StartQueueButton_Click(object sender, RoutedEventArgs e) => await ProcessQueueAsync();

    private void PauseQueueButton_Click(object sender, RoutedEventArgs e)
    {
        _isQueuePaused = true;
        HintText.Text = "Очередь поставлена на паузу. Текущие передачи завершатся, новые не стартуют.";
    }

    private void ResumeQueueButton_Click(object sender, RoutedEventArgs e)
    {
        _isQueuePaused = false;
        HintText.Text = "Очередь продолжена.";
    }

    private void CancelSelectedTransferButton_Click(object sender, RoutedEventArgs e)
    {
        if (TransferQueueGrid.SelectedItem is TransferJob job)
        {
            CancelJob(job);
        }
    }

    private void CancelAllTransfersButton_Click(object sender, RoutedEventArgs e)
    {
        _queueCancellation?.Cancel();
        foreach (var job in _transferJobs.Where(item => item.Status is TransferStatus.Queued or TransferStatus.Running))
        {
            CancelJob(job);
        }
    }

    private void ClearCompletedQueueButton_Click(object sender, RoutedEventArgs e)
    {
        foreach (var job in _transferJobs.Where(item => item.Status is TransferStatus.Completed or TransferStatus.Failed or TransferStatus.Canceled).ToList())
        {
            _transferJobs.Remove(job);
        }
    }

    private async void CreateDirectoryButton_Click(object sender, RoutedEventArgs e)
    {
        if (_client is null)
        {
            return;
        }

        var name = Interaction.InputBox("Название новой папки:", "Новая папка", "New folder");
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var path = RemotePath.Combine(_client.CurrentPath, name);
        await RunBusyAsync("Создание папки...", async () =>
        {
            await _client.CreateDirectoryAsync(path);
            await LoadDirectoryAsync(_client.CurrentPath);
        });
    }

    private async void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (_client is null || RemoteItemsGrid.SelectedItem is not RemoteItem item)
        {
            MessageBox.Show(this, "Выберите удалённый файл или папку для удаления.", "Удаление", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show(this, $"Удалить «{item.Name}»?", "Подтверждение удаления", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        await RunBusyAsync("Удаление...", async () =>
        {
            if (item.IsDirectory)
            {
                await _client.DeleteDirectoryAsync(item.FullPath);
            }
            else
            {
                await _client.DeleteFileAsync(item.FullPath);
            }

            await LoadDirectoryAsync(_client.CurrentPath);
        });
    }

    private void SaveProfileButton_Click(object sender, RoutedEventArgs e)
    {
        var currentName = ProfilesBox.SelectedItem is SavedProfile selected ? selected.Name : null;
        var defaultName = currentName ?? $"{HostBox.Text} ({ProtocolBox.Text})";
        var profileName = Interaction.InputBox("Название профиля:", "Сохранить профиль", defaultName);
        if (string.IsNullOrWhiteSpace(profileName))
        {
            return;
        }

        var profile = _settingsService.SaveProfile(_settings, profileName, ReadSettings(), PasswordBox.Password);
        RefreshProfiles(profile);
        HintText.Text = $"Профиль «{profile.Name}» сохранён.";
    }

    private void DeleteProfileButton_Click(object sender, RoutedEventArgs e)
    {
        if (ProfilesBox.SelectedItem is not SavedProfile profile)
        {
            return;
        }

        var result = MessageBox.Show(this, $"Удалить профиль «{profile.Name}»?", "Профиль", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        _settings.Profiles.Remove(profile);
        _settingsService.Save(_settings);
        RefreshProfiles(null);
    }

    private void ProfilesBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isApplyingProfile || ProfilesBox.SelectedItem is not SavedProfile profile)
        {
            return;
        }

        ApplyProfile(profile);
    }

    private void ProtocolBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PortBox is null || ProtocolBox.SelectedItem is not ComboBoxItem item)
        {
            return;
        }

        PortBox.Text = item.Tag?.ToString() switch
        {
            "Ftp" => "21",
            "Ftps" => "21",
            _ => "22"
        };
    }



    private async Task LoadDirectoryAsync(string path)
    {
        if (_client is null)
        {
            return;
        }

        await _client.ChangeDirectoryAsync(path);
        var items = await _client.ListAsync(_client.CurrentPath);

        _remoteItems.Clear();
        foreach (var item in items)
        {
            _remoteItems.Add(item);
        }

        PathText.Text = _client.CurrentPath;
        HintText.Text = $"Удалённых элементов: {_remoteItems.Count}";
    }

    private void LoadLocalDirectory(string path)
    {
        try
        {
            var directory = new DirectoryInfo(path);
            var items = directory.EnumerateFileSystemInfos()
                .Where(item => !item.Attributes.HasFlag(FileAttributes.Hidden))
                .OrderByDescending(item => item is DirectoryInfo)
                .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(LocalItem.FromFileSystemInfo)
                .ToList();

            _localPath = directory.FullName;
            _localItems.Clear();
            foreach (var item in items)
            {
                _localItems.Add(item);
            }

            LocalPathText.Text = _localPath;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Локальная папка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void EnqueueTransfer(TransferJob job)
    {
        _transferJobs.Add(job);
        HintText.Text = $"Добавлено в очередь: {job.Name}";
    }

    private void EnqueueUpload(LocalItem item)
    {
        if (_client is null)
        {
            return;
        }

        var remotePath = RemotePath.Combine(_client.CurrentPath, item.Name);
        EnqueueTransfer(new TransferJob
        {
            Direction = TransferDirection.Upload,
            Name = item.Name,
            SourcePath = item.FullPath,
            DestinationPath = remotePath,
            ExecuteAsync = (progress, cancellationToken) => UploadWithDedicatedClientAsync(item.FullPath, remotePath, progress, cancellationToken)
        });
    }

    private void EnqueueDownload(RemoteItem item)
    {
        var localPath = Path.Combine(_localPath, item.Name);
        EnqueueTransfer(new TransferJob
        {
            Direction = TransferDirection.Download,
            Name = item.Name,
            SourcePath = item.FullPath,
            DestinationPath = localPath,
            ExecuteAsync = (progress, cancellationToken) => DownloadWithDedicatedClientAsync(item.FullPath, localPath, progress, cancellationToken)
        });
    }

    private async Task UploadWithDedicatedClientAsync(string localPath, string remotePath, IProgress<double> progress, CancellationToken cancellationToken)
    {
        var settings = CloneActiveSettings();
        using var client = RemoteFileClientFactory.Create(settings.Protocol);
        await client.ConnectAsync(settings, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        await client.UploadFileAsync(localPath, remotePath, progress, cancellationToken);
    }

    private async Task DownloadWithDedicatedClientAsync(string remotePath, string localPath, IProgress<double> progress, CancellationToken cancellationToken)
    {
        var settings = CloneActiveSettings();
        using var client = RemoteFileClientFactory.Create(settings.Protocol);
        await client.ConnectAsync(settings, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        await client.DownloadFileAsync(remotePath, localPath, progress, cancellationToken);
    }

    private ConnectionSettings CloneActiveSettings()
    {
        if (_activeSettings is null)
        {
            throw new InvalidOperationException("Нет активного подключения для передачи файлов.");
        }

        return new ConnectionSettings
        {
            Protocol = _activeSettings.Protocol,
            Host = _activeSettings.Host,
            Port = _activeSettings.Port,
            Username = _activeSettings.Username,
            Password = _activeSettings.Password,
            StartPath = _activeSettings.StartPath,
            UsePassiveMode = _activeSettings.UsePassiveMode
        };
    }

    private void LocalItemsGrid_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && LocalItemsGrid.SelectedItem is LocalItem { IsDirectory: false } item)
        {
            DragDrop.DoDragDrop(LocalItemsGrid, item, DragDropEffects.Copy);
        }
    }

    private void RemoteItemsGrid_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && RemoteItemsGrid.SelectedItem is RemoteItem { IsDirectory: false } item)
        {
            DragDrop.DoDragDrop(RemoteItemsGrid, item, DragDropEffects.Copy);
        }
    }

    private void RemoteItemsGrid_Drop(object sender, DragEventArgs e)
    {
        if (_client is null)
        {
            return;
        }

        if (e.Data.GetData(typeof(LocalItem)) is LocalItem localItem && !localItem.IsDirectory)
        {
            EnqueueUpload(localItem);
        }
    }

    private void LocalItemsGrid_Drop(object sender, DragEventArgs e)
    {
        if (_client is null)
        {
            return;
        }

        if (e.Data.GetData(typeof(RemoteItem)) is RemoteItem remoteItem && !remoteItem.IsDirectory)
        {
            EnqueueDownload(remoteItem);
        }
    }

    private async Task ProcessQueueAsync()
    {
        if (_isQueueRunning)
        {
            return;
        }

        if (_activeSettings is null)
        {
            MessageBox.Show(this, "Сначала подключитесь к серверу.", "Очередь", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            _isQueueRunning = true;
            _isQueuePaused = false;
            _queueCancellation = new CancellationTokenSource();
            TransferProgress.Visibility = Visibility.Visible;
            StartQueueButton.IsEnabled = false;

            var parallelism = GetParallelTransferCount();
            var workers = Enumerable.Range(0, parallelism)
                .Select(_ => ProcessQueueWorkerAsync(_queueCancellation.Token))
                .ToArray();

            await Task.WhenAll(workers);

            if (_client is not null)
            {
                await LoadDirectoryAsync(_client.CurrentPath);
            }

            LoadLocalDirectory(_localPath);
            HintText.Text = "Очередь обработана.";
        }
        finally
        {
            TransferProgress.Value = 0;
            TransferProgress.Visibility = Visibility.Collapsed;
            StartQueueButton.IsEnabled = true;
            _queueCancellation?.Dispose();
            _queueCancellation = null;
            _isQueueRunning = false;
        }
    }

    private async Task ProcessQueueWorkerAsync(CancellationToken queueToken)
    {
        while (!queueToken.IsCancellationRequested)
        {
            while (_isQueuePaused && !queueToken.IsCancellationRequested)
            {
                await Task.Delay(250, queueToken).ContinueWith(_ => { }, TaskScheduler.Default);
            }

            var job = GetNextQueuedJob();
            if (job is null)
            {
                return;
            }

            job.Cancellation = CancellationTokenSource.CreateLinkedTokenSource(queueToken);
            job.Status = TransferStatus.Running;
            job.Message = "Выполняется";
            job.Progress = 0;

            var progress = new Progress<double>(value =>
            {
                job.Progress = Math.Clamp(value, 0, 100);
                TransferProgress.Value = job.Progress;
            });

            try
            {
                await job.ExecuteAsync(progress, job.Cancellation.Token);
                job.Progress = 100;
                job.Status = TransferStatus.Completed;
                job.Message = "Готово";
            }
            catch (OperationCanceledException)
            {
                job.Status = TransferStatus.Canceled;
                job.Message = "Отменено";
            }
            catch (Exception ex)
            {
                job.Status = TransferStatus.Failed;
                job.Message = ex.Message;
            }
            finally
            {
                job.Cancellation.Dispose();
                job.Cancellation = null;
            }
        }
    }

    private TransferJob? GetNextQueuedJob()
    {
        lock (_queueLock)
        {
            var job = _transferJobs.FirstOrDefault(item => item.Status == TransferStatus.Queued);
            if (job is not null)
            {
                job.Status = TransferStatus.Running;
                job.Message = "Ожидает слот";
            }

            return job;
        }
    }

    private int GetParallelTransferCount()
    {
        if (ParallelTransfersBox.SelectedItem is ComboBoxItem item && int.TryParse(item.Content?.ToString(), out var value))
        {
            return Math.Clamp(value, 1, 4);
        }

        return 2;
    }

    private void CancelJob(TransferJob job)
    {
        if (job.Status == TransferStatus.Queued)
        {
            job.Status = TransferStatus.Canceled;
            job.Message = "Отменено";
            return;
        }

        if (job.Status == TransferStatus.Running)
        {
            job.Cancellation?.Cancel();
            job.Message = "Отмена...";
        }
    }

    private ConnectionSettings ReadSettings()
    {
        if (ProtocolBox.SelectedItem is not ComboBoxItem item || !Enum.TryParse<ConnectionProtocol>(item.Tag?.ToString(), out var protocol))
        {
            protocol = ConnectionProtocol.Sftp;
        }

        if (string.IsNullOrWhiteSpace(HostBox.Text))
        {
            throw new InvalidOperationException("Укажите адрес сервера.");
        }

        if (!int.TryParse(PortBox.Text, out var port))
        {
            throw new InvalidOperationException("Порт должен быть числом.");
        }

        return new ConnectionSettings
        {
            Protocol = protocol,
            Host = HostBox.Text,
            Port = port,
            Username = UsernameBox.Text,
            Password = PasswordBox.Password,
            StartPath = StartPathBox.Text
        };
    }

    private async Task RunBusyAsync(string message, Func<Task> action)
    {
        if (_isBusy)
        {
            return;
        }

        try
        {
            _isBusy = true;
            Mouse.OverrideCursor = Cursors.Wait;
            HintText.Text = message;
            SetControlsEnabled(false);
            await action();
        }
        catch (Exception ex)
        {
            HintText.Text = "Операция завершилась ошибкой.";
            MessageBox.Show(this, ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetControlsEnabled(true);
            Mouse.OverrideCursor = null;
            _isBusy = false;
        }
    }

    private void SetControlsEnabled(bool enabled)
    {
        ConnectButton.IsEnabled = enabled;
        DisconnectButton.IsEnabled = enabled && _client is not null;
        RemoteItemsGrid.IsEnabled = enabled && _client is not null;
        LocalItemsGrid.IsEnabled = enabled;
    }

    private void UpdateConnectionState(bool connected)
    {
        DisconnectButton.IsEnabled = connected;
        RemoteItemsGrid.IsEnabled = connected;
    }

    private async Task DisconnectCurrentClientAsync(bool clearActiveSettings = true)
    {
        if (_client is null)
        {
            if (clearActiveSettings)
            {
                _activeSettings = null;
            }

            return;
        }

        await _client.DisconnectAsync();
        _client.Dispose();
        _client = null;
        if (clearActiveSettings)
        {
            _activeSettings = null;
        }
    }

    private void LoadSettings()
    {
        _settings = _settingsService.Load();
        ApplySystemTheme();
        RefreshProfiles(null);
    }

    private void RefreshProfiles(SavedProfile? selectedProfile)
    {
        _isApplyingProfile = true;
        ProfilesBox.ItemsSource = null;
        ProfilesBox.ItemsSource = _settings.Profiles.OrderBy(item => item.Name).ToList();
        ProfilesBox.SelectedItem = selectedProfile is null ? null : ProfilesBox.Items.Cast<SavedProfile>().FirstOrDefault(item => item.Id == selectedProfile.Id);
        _isApplyingProfile = false;
    }

    private void ApplyProfile(SavedProfile profile)
    {
        var settings = SettingsService.ToConnectionSettings(profile);
        SelectProtocol(settings.Protocol);
        HostBox.Text = settings.Host;
        PortBox.Text = settings.Port.ToString();
        UsernameBox.Text = settings.Username;
        PasswordBox.Password = settings.Password;
        StartPathBox.Text = settings.StartPath;
    }

    private void SelectProtocol(ConnectionProtocol protocol)
    {
        foreach (ComboBoxItem item in ProtocolBox.Items)
        {
            if (string.Equals(item.Tag?.ToString(), protocol.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                ProtocolBox.SelectedItem = item;
                break;
            }
        }
    }

    private static void ApplySystemTheme()
    {
        var systemTheme = ApplicationThemeManager.GetSystemTheme();
        var appTheme = systemTheme == SystemTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light;
        ApplicationThemeManager.Apply(appTheme, WindowBackdropType.Mica, true);
    }

    protected override async void OnClosed(EventArgs e)
    {
        await DisconnectCurrentClientAsync();
        base.OnClosed(e);
    }
}
