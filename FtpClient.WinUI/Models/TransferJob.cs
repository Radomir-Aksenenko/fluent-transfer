using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace FtpClient.WinUI.Models;

public enum TransferDirection
{
    Upload,
    Download
}

public enum TransferStatus
{
    Queued,
    Running,
    Completed,
    Failed,
    Canceled
}

public sealed class TransferJob : INotifyPropertyChanged
{
    private double _progress;
    private TransferStatus _status = TransferStatus.Queued;
    private string _message = "В очереди";

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; init; } = Guid.NewGuid();
    public TransferDirection Direction { get; init; }
    public string Name { get; init; } = string.Empty;
    public string SourcePath { get; init; } = string.Empty;
    public string DestinationPath { get; init; } = string.Empty;
    public Func<IProgress<double>, CancellationToken, Task> ExecuteAsync { get; init; } = (_, _) => Task.CompletedTask;
    public CancellationTokenSource? Cancellation { get; set; }

    public double Progress
    {
        get => _progress;
        set
        {
            if (Math.Abs(_progress - value) < 0.01)
            {
                return;
            }

            _progress = value;
            OnPropertyChanged();
        }
    }

    public TransferStatus Status
    {
        get => _status;
        set
        {
            if (_status == value)
            {
                return;
            }

            _status = value;
            OnPropertyChanged();
        }
    }

    public string Message
    {
        get => _message;
        set
        {
            if (_message == value)
            {
                return;
            }

            _message = value;
            OnPropertyChanged();
        }
    }

    public string DirectionText => Direction == TransferDirection.Upload ? "Загрузка" : "Скачивание";

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
