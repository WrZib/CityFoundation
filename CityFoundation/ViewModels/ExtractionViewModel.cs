using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Library.Mining;
using Library.Models;
using System.Windows.Threading;
using System.Windows.Data;

namespace CityFoundation.ViewModels.Mining;

public class ExtractionViewModel : INotifyPropertyChanged
{
    private readonly ResourceExtractionSystem _system;
    private ExtractionSite? _selectedSite;
    private DispatcherTimer? _timer;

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

        }

    }

    public double TodayExtraction => _system.TotalResourcesExtractedToday;

    
    public ICommand ToggleSiteCommand { get; }

    public ExtractionViewModel(ResourceExtractionSystem system, World world)
    {
        _system = system ?? throw new ArgumentNullException(nameof(system));
        Sites = new ObservableCollection<ExtractionSite>(_system.Sites);
        Deposits = new ObservableCollection<ResourceDeposit>(
            world.ResourceDeposits ?? Enumerable.Empty<ResourceDeposit>()
        );
        

        ToggleSiteCommand = new SimpleCommand(
            () =>
            {
                if (SelectedSite == null) return;
                SelectedSite.IsActive = !SelectedSite.IsActive;

                var temp = Sites.ToList();
                Sites.Clear();
                foreach (var s in temp)
                {
                    Sites.Add(s);
                }
            },
            () => SelectedSite != null

        );
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, __) => UpdateLive();
        _timer.Start();

    }


    public void Refresh()
    {
        Sites.Clear();
        foreach (var s in _system.Sites)
        {
            Sites.Add(s);
        }
        OnPropertyChanged(nameof(TodayExtraction));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private void UpdateLive()
    {
        System.Diagnostics.Debug.WriteLine($"TodayExtraction: {_system.TotalResourcesExtractedToday}");
        OnPropertyChanged(nameof(TodayExtraction));
        CollectionViewSource.GetDefaultView(Sites)?.Refresh();
    }

    public void StopTimer() => _timer?.Stop();
}