using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CityFoundation.ViewModels;

namespace CityFoundation.Controls;

public partial class NotificationHost : UserControl
{
    public static readonly DependencyProperty CenterProperty = DependencyProperty.Register(nameof(Center), typeof(NotificationCenter), typeof(NotificationHost));
    private readonly DispatcherTimer expiry = new() { Interval = TimeSpan.FromMilliseconds(250) };
    public NotificationCenter? Center { get => (NotificationCenter?)GetValue(CenterProperty); set => SetValue(CenterProperty, value); }
    public NotificationHost()
    {
        InitializeComponent(); expiry.Tick += (_, _) => Center?.Expire();
        Loaded += (_, _) => expiry.Start(); Unloaded += (_, _) => expiry.Stop();
    }
    private void CopyNotice_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not UserNotification notice) return;
        try { Clipboard.SetText(notice.CopyText); }
        catch (Exception ex) { Center?.Error("Не удалось скопировать сообщение", "Буфер обмена занят. Повторите копирование. " + ex.Message); }
    }
    private void DismissNotice_Click(object sender, RoutedEventArgs e)
    { if ((sender as FrameworkElement)?.DataContext is UserNotification notice) Center?.Dismiss(notice.Id); }
}
