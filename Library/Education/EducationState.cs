using Library.Models;
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Library.Education
{
    public sealed class EducationState
    {
        public List<EducationFacility> Facilities { get; set; } = new();
        public DateTime LastProcessedDate { get; set; } = DateTime.MinValue;
        [JsonIgnore] public long Revision { get; private set; }
        public void Touch() => Revision++;
    }

    public sealed class EducationFacility
    {
        public Guid BuildingId { get; set; }
        public bool Enabled { get; set; } = true;
        public FacilityStats Stats { get; set; } = new();
        public List<FacilityEvent> History { get; set; } = new();
    }

    public sealed class FacilityStats
    {
        public long Enrolled { get; set; } //Зачислено за всё время
        public long Graduated { get; set; } //Выпустилось за всё время
    }

    public sealed record FacilityEvent(DateTime Date, string Message);
}