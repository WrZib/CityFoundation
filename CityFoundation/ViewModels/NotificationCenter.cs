using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;

namespace CityFoundation.ViewModels;

public enum NotificationLevel { Information, Warning, Error }

public sealed class UserNotification : INotifyPropertyChanged
{
    public Guid Id { get; } = Guid.NewGuid();
    public required string Title { get; init; }
    public required string Message { get; init; }
    public NotificationLevel Level { get; init; }
    public DateTimeOffset CreatedAt { get; internal set; }
    public DateTimeOffset ExpiresAt { get; internal set; }
    public int RepeatCount { get; internal set; } = 1;
    public bool IsVisible { get; internal set; } = true;
    public string TimeLabel => CreatedAt.ToString("HH:mm:ss") + (RepeatCount > 1 ? $" · повторов: {RepeatCount}" : "");
    public string CopyText => $"{CreatedAt:yyyy-MM-dd HH:mm:ss}\n{Title}\n{Message}";
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void Refresh() { PropertyChanged?.Invoke(this, new(nameof(TimeLabel))); PropertyChanged?.Invoke(this, new(nameof(IsVisible))); }
}

/// <summary>Failure history belongs to the application session, so a failed load cannot erase it.</summary>
public sealed class NotificationCenter : INotifyPropertyChanged
{
    private readonly Func<DateTimeOffset> now;
    private bool isHistoryOpen;
    public ObservableCollection<UserNotification> Visible { get; } = new();
    public ObservableCollection<UserNotification> History { get; } = new();
    public event Action<UserNotification>? Posted;
    public event PropertyChangedEventHandler? PropertyChanged;
    public NotificationCenter(Func<DateTimeOffset>? clock = null)
    {
        now = clock ?? (() => DateTimeOffset.Now);
        ToggleHistoryCommand = new RelayCommand(() => IsHistoryOpen = !IsHistoryOpen, () => true);
    }
    public bool IsHistoryOpen
    {
        get => isHistoryOpen;
        set { isHistoryOpen = value; PropertyChanged?.Invoke(this, new(nameof(IsHistoryOpen))); }
    }
    public RelayCommand ToggleHistoryCommand { get; }
    public UserNotification Error(string title, string reason) => Publish(NotificationLevel.Error, title, reason);
    public UserNotification Warning(string title, string reason) => Publish(NotificationLevel.Warning, title, reason);
    public UserNotification Information(string title, string reason) => Publish(NotificationLevel.Information, title, reason);
    public UserNotification Publish(NotificationLevel level, string title, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) reason = "Действие не выполнено: причина не была передана. Повторите попытку и сообщите, какой инструмент выбран.";
        var timestamp = now();
        var last = History.FirstOrDefault();
        if (last != null && last.Level == level && last.Title == title && last.Message == reason &&
            timestamp - last.CreatedAt < TimeSpan.FromSeconds(2))
        {
            last.RepeatCount++; last.CreatedAt = timestamp; last.ExpiresAt = timestamp.AddSeconds(12);
            if (!last.IsVisible) { last.IsVisible = true; Visible.Insert(0, last); }
            last.Refresh(); Trim(); Posted?.Invoke(last); return last;
        }
        var notice = new UserNotification { Title = title, Message = reason, Level = level, CreatedAt = timestamp, ExpiresAt = timestamp.AddSeconds(12) };
        History.Insert(0, notice); Visible.Insert(0, notice); Trim(); Posted?.Invoke(notice); return notice;
    }
    public void Dismiss(Guid id)
    {
        var notice = Visible.FirstOrDefault(n => n.Id == id);
        if (notice == null) return;
        Visible.Remove(notice); notice.IsVisible = false; notice.Refresh();
    }
    public void Expire()
    {
        var timestamp = now();
        foreach (var notice in Visible.Where(n => n.ExpiresAt <= timestamp).ToArray()) Dismiss(notice.Id);
    }
    private void Trim()
    {
        while (Visible.Count > 3) Dismiss(Visible[^1].Id);
        while (History.Count > 100) History.RemoveAt(History.Count - 1);
    }
}

public static class ActionFailureMessage
{
    public static string FromException(Exception exception) => exception switch
    {
        UnauthorizedAccessException => "Нет доступа к выбранному файлу или папке. Выберите доступную папку и повторите действие.",
        FileNotFoundException => "Выбранный файл больше не существует. Обновите список сохранений или выберите другой файл.",
        DirectoryNotFoundException => "Выбранная папка больше не существует. Выберите другую папку.",
        InvalidDataException when !exception.Message.Any(c => c is >= 'А' and <= 'я') => "Файл сохранения повреждён или имеет неподдерживаемый формат. Выберите другое сохранение.",
        IOException => "Не удалось прочитать или записать файл. Он может быть занят другой программой, либо на диске недостаточно места. " + exception.Message,
        OperationCanceledException => "Операция отменена до завершения.",
        _ => exception.Message
    };
}
