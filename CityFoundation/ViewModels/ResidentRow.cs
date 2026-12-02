using System.ComponentModel;
using Library.Models;
using Library.Population;

namespace CityFoundation.ViewModels;

public sealed class ResidentRow(Resident resident) : INotifyPropertyChanged
{
    private string name = resident.Name;
    private int age;
    private string state = ActivityTitle(resident.Activity);
    public Resident Resident { get; } = resident;
    public Guid Id => Resident.Id;
    public string Name => name;
    public int Age => age;
    public string State => state;
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Refresh(World value)
    {
        if (name != Resident.Name) { name = Resident.Name; PropertyChanged?.Invoke(this, new(nameof(Name))); }
        int currentAge = Resident.AgeAt(value.Clock.Now);
        if (age != currentAge) { age = currentAge; PropertyChanged?.Invoke(this, new(nameof(Age))); }
        string currentState = ActivityTitle(Resident.Activity);
        if (state != currentState) { state = currentState; PropertyChanged?.Invoke(this, new(nameof(State))); }
    }
    public static string ActivityTitle(ResidentActivity activity) => activity switch
    {
        ResidentActivity.AtHome => "Дома", ResidentActivity.Working => "На работе", ResidentActivity.Studying => "На занятиях",
        ResidentActivity.Walking => "Идёт пешком", ResidentActivity.Driving => "В автомобиле",
        ResidentActivity.WaitingForBus => "Ждёт автобус", ResidentActivity.RidingBus => "В автобусе",
        ResidentActivity.Blocked => "Нет пути", ResidentActivity.Retired => "На пенсии", ResidentActivity.Unemployed => "Без работы",
        ResidentActivity.Deceased => "Умер", ResidentActivity.WaitingForActivity => "Ждёт начала",
        ResidentActivity.Flying => "В самолёте", ResidentActivity.Sailing => "На судне", _ => "—"
    };
    public static string EducationTitle(EducationLevel level) => level switch
    { EducationLevel.None => "Нет", EducationLevel.Secondary => "Среднее", EducationLevel.Vocational => "Профессиональное", _ => "Высшее" };
}
