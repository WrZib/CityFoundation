using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Library.Mining;
using Library.Models;

namespace CityFoundation.ViewModels.Mining;

public class ExtractionViewModel : INotifyPropertyChanged
{
    private readonly ResourceExtractionSystem _system;
    private ExtractionSite? _selectedSite;

    public ObservableCollection<ExtractionSite> Sites { get; }
    public ObservableCollection<ResourceDeposit> Deposits { get; }

    public ExtractionSite? SelectedSite
    {
        get => _selectedSite;
        set
        {
            _selectedSite = value;
            OnPropertyChanged();
            ((SimpleCommand)ToggleSiteCommand).RaiseCanExecuteChanged();
            ((SimpleCommand)RemoveSiteCommand).RaiseCanExecuteChanged();
        }
    }

    public double TodayExtraction => _system.TotalResourcesExtractedToday;

    public ICommand AddSiteCommand { get; }
    public ICommand ToggleSiteCommand { get; }
    public ICommand RemoveSiteCommand { get; }

    public ExtractionViewModel(ResourceExtractionSystem system, World world)
    {
        _system = system ?? throw new ArgumentNullException(nameof(system));
        Sites = new ObservableCollection<ExtractionSite>(_system.Sites);
        Deposits = new ObservableCollection<ResourceDeposit>(
            world.ResourceDeposits ?? Enumerable.Empty<ResourceDeposit>()
        );

        // Тестовые данные, если месторождений нет
        if (Deposits.Count == 0)
        {
            Deposits.Add(new ResourceDeposit
            {
                Id = 1,
                Type = ResourceType.Coal,
                CenterX = 10,
                CenterY = 10,
                RadiusCells = 5,
                AreaCells = 100,
                TotalAmount = 1000,
                RemainingAmount = 1000,
                Richness = 0.8,
                DepthMeters = 50,
                ShapeSeed = 1,
                SizeMeters = 100
            });
            Deposits.Add(new ResourceDeposit
            {
                Id = 2,
                Type = ResourceType.Iron,
                CenterX = 20,
                CenterY = 20,
                RadiusCells = 4,
                AreaCells = 80,
                TotalAmount = 800,
                RemainingAmount = 800,
                Richness = 0.7,
                DepthMeters = 80,
                ShapeSeed = 2,
                SizeMeters = 90
            });
            Deposits.Add(new ResourceDeposit
            {
                Id = 3,
                Type = ResourceType.Oil,
                CenterX = 30,
                CenterY = 30,
                RadiusCells = 6,
                AreaCells = 120,
                TotalAmount = 1500,
                RemainingAmount = 1500,
                Richness = 0.9,
                DepthMeters = 120,
                ShapeSeed = 3,
                SizeMeters = 110
            });
        }

        // Создаем предприятия на первых месторождениях
        if (Sites.Count == 0 && Deposits.Count > 0)
        {
            foreach (var deposit in Deposits.Take(3))
            {
                var site = _system.CreateSite(deposit, 50);
                site.IsActive = true;
                Sites.Add(site);
            }
        }

        AddSiteCommand = new SimpleCommand(
            () =>
            {
                if (Deposits.Count == 0) return;
                var deposit = Deposits.First();
                var site = _system.CreateSite(deposit, 50);
                Sites.Add(site);
            },
            () => Deposits.Count > 0
        );

        ToggleSiteCommand = new SimpleCommand(
            () =>
            {
                if (SelectedSite != null)
                    SelectedSite.IsActive = !SelectedSite.IsActive;
            },
            () => SelectedSite != null
        );

        RemoveSiteCommand = new SimpleCommand(
            () =>
            {
                if (SelectedSite == null) return;
                _system.Sites.Remove(SelectedSite);
                Sites.Remove(SelectedSite);
                SelectedSite = null;
            },
            () => SelectedSite != null
        );
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}