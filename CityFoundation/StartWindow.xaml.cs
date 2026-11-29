using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using Library.Models;
using Library.Persistence;
using CityFoundation.Services;
using CityFoundation.ViewModels;

namespace CityFoundation;

public partial class StartWindow : Window
{
    private static string SavesDirectory => SavePaths.DirectoryPath;
    private readonly NotificationCenter notifications = new();
    private bool loading;

    public StartWindow() { InitializeComponent(); Notices.Center = notifications; }
    private bool CanAct()
    {
        if (!loading) return true;
        notifications.Warning("Загрузка ещё выполняется", "Дождитесь загрузки выбранного мира, прежде чем выполнять другое действие."); return false;
    }
    private void NotificationHistory_Click(object sender, RoutedEventArgs e) => notifications.IsHistoryOpen = !notifications.IsHistoryOpen;

    // ================= ГЛАВНОЕ МЕНЮ =================

    // Создать мир
    private void CreateWorldButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanAct()) return;
        try { ShowMainAndCloseStart(new MainWindow()); }
        catch (Exception ex) { notifications.Error("Создание мира", ActionFailureMessage.FromException(ex)); }
    }

    // Выбрать из существующих
    private void LoadWorldButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanAct()) return;
        try { LoadExistingWorlds(); }
        catch (Exception ex) { notifications.Error("Список сохранений", ActionFailureMessage.FromException(ex)); return; }
        MainMenuPanel.Visibility = Visibility.Collapsed;
        WorldSelectionPanel.Visibility = Visibility.Visible;
    }
    
    // Выход
    private void ExitButton_Click(object sender, RoutedEventArgs e)
    { if (CanAct()) Application.Current.Shutdown(); }

    // ================= ПАНЕЛЬ ВЫБОРА =================

    // Назад
    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanAct()) return;
        WorldSelectionPanel.Visibility = Visibility.Collapsed;
        MainMenuPanel.Visibility = Visibility.Visible;
    }

    // Запустить выбранный мир
    private async void LoadSelectedButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanAct()) return;
        if (WorldsList.SelectedItem is not SavedWorldInfo info)
        {
            notifications.Error("Загрузка мира", "Мир не выбран. Нажмите на сохранение в списке, затем «Загрузить». Если список пуст, создайте новый мир.");
            return;
        }

        try
        {
            loading = true;
            var world = await Task.Run(() => new WorldSaveService().Load(info.FilePath));
            ShowMainAndCloseStart(new MainWindow(world));
        }
        catch (Exception ex)
        {
            notifications.Error("Загрузка мира", ActionFailureMessage.FromException(ex));
        }
        finally { loading = false; }
    }

    // ================= УТИЛИТЫ =================

    // Переключение окон
    private void ShowMainAndCloseStart(MainWindow main)
    {
        Application.Current.MainWindow = main;
        main.Show();
        Close();
    }

    // Чтение списка сохранений
    private void LoadExistingWorlds()
    {
        var worlds = new List<SavedWorldInfo>();

        if (Directory.Exists(SavesDirectory))
        {
            foreach (var file in Directory.GetFiles(SavesDirectory, "*.sav"))
            {
                worlds.Add(new SavedWorldInfo
                {
                    Name = Path.GetFileNameWithoutExtension(file),
                    FilePath = file,
                    LastModified = File.GetLastWriteTime(file)
                        .ToString("dd.MM.yyyy HH:mm")
                });
            }
        }

        WorldsList.ItemsSource = worlds;

        bool empty = worlds.Count == 0;
        WorldsList.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        NoWorldsMessage.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        if (empty) notifications.Information("Нет сохранений", "В папке игры нет файлов .sav. Создайте новый мир или загрузите сохранение через меню «Игра → Загрузить» в игровом окне.");
    }
}

// Класс данных
public class SavedWorldInfo
{
    public string Name { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string LastModified { get; set; } = "";
}
