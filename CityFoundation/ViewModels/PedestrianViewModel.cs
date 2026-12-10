using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Library.Pedestrian;

namespace CityFoundation.ViewModels.Pedestrian;

public class PedestrianViewModel : INotifyPropertyChanged
{
    private readonly PedestrianNetwork _network;
    private PedestrianZone? _selectedZone;

    public ObservableCollection<PedestrianZone> Zones { get; }

    public PedestrianZone? SelectedZone
    {
        get => _selectedZone;
        set
        {
            _selectedZone = value;
            OnPropertyChanged();
            ((RelayCommand)RemoveZoneCommand).RaiseCanExecuteChanged();
            ((RelayCommand)RepairZoneCommand).RaiseCanExecuteChanged();
        }
    }

    public int TotalVisitors => _network.GetTotalDailyVisitors();
    public double AverageCondition => _network.GetAverageCondition();

    public ICommand AddZoneCommand { get; }
    public ICommand RemoveZoneCommand { get; }
    public ICommand RepairZoneCommand { get; }

    public PedestrianViewModel(PedestrianNetwork network)
    {
        _network = network ?? throw new ArgumentNullException(nameof(network));
        Zones = new ObservableCollection<PedestrianZone>(_network.Zones);

        AddZoneCommand = new RelayCommand(
        _ => AddZone(),
        _ => true
        );
        RemoveZoneCommand = new RelayCommand(
            _ => RemoveZone(),
            _ => SelectedZone != null
        );
        RepairZoneCommand = new RelayCommand(
            _ => RepairZone(),
            _ => SelectedZone != null
        );
    }

    private void AddZone()
    {
        var zone = _network.AddZone(0, 0, PedestrianZoneType.Park, 10);
        Zones.Add(zone);
        OnPropertyChanged(nameof(TotalVisitors));
        OnPropertyChanged(nameof(AverageCondition));
    }

    private void RemoveZone()
    {
        if (SelectedZone == null) return;
        _network.RemoveZone(SelectedZone.Id);
        Zones.Remove(SelectedZone);
        SelectedZone = null;
        OnPropertyChanged(nameof(TotalVisitors));
        OnPropertyChanged(nameof(AverageCondition));
    }

    private void RepairZone()
    {
        if (SelectedZone != null)
        {
            SelectedZone.Repair();
            OnPropertyChanged(nameof(AverageCondition));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}