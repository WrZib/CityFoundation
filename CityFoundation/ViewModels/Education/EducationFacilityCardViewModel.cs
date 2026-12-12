using Library.Education;
using Library.Models;
using Library.Population;
using System.Collections.ObjectModel;
using System.Linq;

namespace CityFoundation.ViewModels.Education;

public sealed class EducationFacilityCardViewModel : ModuleViewModel
{
    private bool exists;

    public Guid BuildingId { get; }
    public string FacilityName { get; private set; } = "";
    public string Summary { get; private set; } = "";

    public string KindLabel { get; private set; } = "";
    public string CellLabel { get; private set; } = "";
    public string EducationLabel { get; private set; } = "";
    public string StatusLabel { get; private set; } = "Открыто";

    public int Students { get; private set; }
    public int Capacity { get; private set; }
    public string StudentsLabel => $"{Students}/{Capacity}";

    public long Enrolled { get; private set; }
    public long Graduated { get; private set; }

    public double OccupancyPercent => Capacity == 0 ? 0 : (double)Students / Capacity * 100;
    public string OccupancyLabel => $"{Students} из {Capacity} мест занято";

    // Списки для вкладок
    public ObservableCollection<StudentRow> StudentList { get; } = new();
    public ObservableCollection<HistoryRow> History { get; } = new();

    public RelayCommand ToggleCommand { get; }

    protected override bool ObjectExists => exists;

    public EducationFacilityCardViewModel(MainViewModel city, Guid id) : base(city)
    {
        BuildingId = id;
        ToggleCommand = new(ExecuteToggle, _ => IsEditable && exists);
        Refresh(true);
    }

    private void ExecuteToggle(object? param)
    {
        Run("Открыть / закрыть заведение", () =>
        {
            var facility = EducationFacilityService.Get(Context, BuildingId);
            facility.Enabled = !facility.Enabled;
            Context.City.Education.Touch();
        });
    }

    protected override void ReadSnapshot(bool force)
    {
        var facility = EducationFacilityService.Find(Context, BuildingId);
        exists = facility != null;

        if (facility == null) return;

        var summary = EducationFacilityService.Describe(Context, BuildingId).FirstOrDefault();
        if (summary != null)
        {
            FacilityName = summary.Name;
            KindLabel = summary.KindLabel;
            CellLabel = summary.CellLabel;
            EducationLabel = summary.EducationLabel;
            StatusLabel = summary.StatusLabel;
            Students = summary.Students;
            Capacity = summary.Capacity;
            Enrolled = summary.Enrolled;
            Graduated = summary.Graduated;
        }

        Summary = $"Заполнено: {Students}/{Capacity} · Выпущено: {Graduated}";

        StudentList.Clear();
        var students = Context.City.Residents
            .Where(r => r.IsAlive && r.Education.SchoolId == BuildingId)
            .OrderBy(r => r.Name)
            .ToList();

        foreach (var s in students)
        {
            StudentList.Add(new StudentRow(
                Name: s.Name,
                Age: s.AgeAt(Context.Clock.Now),
                EducationLabel: ResidentRow.EducationTitle(s.Education.Level),
                StudyDays: s.Education.StudyDays,
                StatusLabel: s.Activity == ResidentActivity.Studying ? "На занятиях" : "Отсутствует"
            ));
        }

        Notify(nameof(StudentList));

        History.Clear();
        for (int i = facility.History.Count - 1; i >= 0; i--)
        {
            var h = facility.History[i];
            History.Add(new HistoryRow(h.Date.ToString("dd.MM HH:mm"), h.Message));
        }
        Notify(nameof(History));

        // Обновляем остальные свойства
        Notify(nameof(FacilityName)); Notify(nameof(Summary)); Notify(nameof(KindLabel));
        Notify(nameof(CellLabel)); Notify(nameof(EducationLabel)); Notify(nameof(StatusLabel));
        Notify(nameof(StudentsLabel)); Notify(nameof(Enrolled)); Notify(nameof(Graduated));
        Notify(nameof(Students)); Notify(nameof(Capacity)); Notify(nameof(OccupancyPercent)); Notify(nameof(OccupancyLabel));

        ToggleCommand.RaiseCanExecuteChanged();
    }

    protected override void RefreshCommands()
    {
        ToggleCommand.RaiseCanExecuteChanged();
    }
}

public sealed record StudentRow(string Name, int Age, string EducationLabel, int StudyDays, string StatusLabel);
public sealed record HistoryRow(string Date, string Message);