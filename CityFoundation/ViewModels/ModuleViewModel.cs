using System.ComponentModel;
using System.Runtime.CompilerServices;
using Library.Models;

namespace CityFoundation.ViewModels;

/// <summary>Protects module snapshots from a busy or replaced world.</summary>
public abstract class ModuleViewModel : INotifyPropertyChanged, IDisposable
{
    protected MainViewModel City { get; }
    protected World Context { get; }
    protected bool CanRead => City.IsReady && ReferenceEquals(City.World, Context);
    public bool IsEditable => CanRead && ObjectExists;
    protected virtual bool ObjectExists => true;

    public string Notice { get; private set; } = "";
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? WorldReplaced;

    protected ModuleViewModel(MainViewModel city)
    {
        City = city;
        Context = city.World ?? throw new InvalidOperationException("Сначала создайте или загрузите мир.");
        City.PropertyChanged += OnCityChanged;
    }

    public void Refresh(bool force = false)
    {
        if (CanRead) ReadSnapshot(force);
        Notify(nameof(IsEditable));
        RefreshCommands();
    }

    protected abstract void ReadSnapshot(bool force);
    protected abstract void RefreshCommands();

    protected void Run(string title, Action action, bool refreshResidents = false)
    {
        City.RunModuleAction(Context, title, action, refreshResidents);
        Notice = City.Status;
        Notify(nameof(Notice));
        Refresh(true);
    }

    protected void SetRows<T>(ref IReadOnlyList<T> current, IReadOnlyList<T> next, string property)
    {
        if (current.SequenceEqual(next)) return;
        current = next;
        Notify(property);
    }

    protected void Notify([CallerMemberName] string? property = null) => PropertyChanged?.Invoke(this, new(property));

    private void OnCityChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MainViewModel.World) && !ReferenceEquals(City.World, Context))
            WorldReplaced?.Invoke();
        if (args.PropertyName is nameof(MainViewModel.World) or nameof(MainViewModel.IsBusy))
            Refresh(true);
    }

    public void Dispose() => City.PropertyChanged -= OnCityChanged;
}

public sealed record ModuleOption(Guid? Id, string Label);
