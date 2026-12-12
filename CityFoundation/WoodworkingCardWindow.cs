using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CityFoundation.ViewModels;
using Library.Industry;
using Library.Models;

namespace CityFoundation;

internal sealed partial class WoodworkingCardWindow : Window
{
    public Guid BuildingId { get; }

    // Открывает карточку комплекса, подключает ремонт и периодическое обновление показателей.
    public WoodworkingCardWindow(Window owner, MainViewModel model, World world, Guid buildingId)
    {
        InitializeComponent();
        BuildingId = buildingId;
        Owner = owner;
        Left = owner.Left + Math.Max(0, owner.ActualWidth - Width - 20);
        var area = SystemParameters.WorkArea;
        MaxHeight = area.Height;
        Top = Math.Clamp(owner.Top + 65, area.Top, Math.Max(area.Top, area.Bottom - Height));
        var normalWear = (Brush)FindResource("ModuleAccent");

        RepairButton.Click += (_, _) =>
        {
            model.RunModuleAction(world, "Ремонт комплекса", () => WoodworkingSystem.Repair(world, buildingId), false);
            Refresh();
        };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Refresh();
        Closed += (_, _) => timer.Stop();
        Refresh();
        timer.Start();

        // Показывает остатки сырья, выпуск изделий, текущее состояние производства и износ комплекса.
        void Refresh()
        {
            if (!ReferenceEquals(model.World, world) || !model.IsReady) { RepairButton.IsEnabled = false; return; }
            var complex = WoodworkingSystem.Find(world, buildingId);
            if (complex == null)
            {
                Sections.Visibility = Visibility.Collapsed;
                Unavailable.Visibility = Visibility.Visible;
                Unavailable.Text = "Комплекс снесён.";
                RepairButton.IsEnabled = false;
                return;
            }
            var (name, cost) = WoodworkingSystem.NextRecipe(complex);
            double wood = world.ExtractionSystem?.Storage.GetCurrentStock(ResourceType.Wood) ?? 0;
            WoodStock.Text = $"{wood:F1} ед.";
            BoardStock.Text = $"{complex.Boards} шт.";
            BoardThreshold.Text = $"Порог запуска — {WoodworkingSystem.TargetBoards} досок";
            BoardThreshold.Visibility = complex.CycleStarted ? Visibility.Collapsed : Visibility.Visible;
            FenceCount.Text = complex.Fences.ToString();
            BenchCount.Text = complex.Benches.ToString();
            SofaCount.Text = complex.Sofas.ToString();
            bool stopped = complex.Wear >= 100;
            ProductionStage.Text = stopped ? "Производство остановлено" : complex.CycleStarted ? "Выпуск изделий" : "Накопление досок";
            NextProduct.Text = $"Следующее изделие — {name.ToLowerInvariant()} · {cost} досок";
            ProductionStatus.Text = stopped ? "Требуется ремонт." : complex.Status;
            WearValue.Text = $"{complex.Wear:F2}%";
            WearBar.Value = complex.Wear;
            WearBar.Foreground = stopped ? Brushes.IndianRed : normalWear;
            RepairButton.IsEnabled = complex.Wear > 0;
        }
    }
}
