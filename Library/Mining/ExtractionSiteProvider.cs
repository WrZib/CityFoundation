using System;
using System.Collections.Generic;
using Library.Integration;
using Library.Models;

namespace Library.Mining;

/// <summary>
/// Провайдер рабочих мест для системы населения.
/// Регистрируется в ActivitySiteRegistry через метод Register().
/// </summary>
public class ExtractionSiteProvider : IActivitySiteProvider
{
    private readonly ResourceExtractionSystem _system;

    public ExtractionSiteProvider(ResourceExtractionSystem system)
    {
        _system = system ?? throw new ArgumentNullException(nameof(system));
    }

    /// <summary>
    /// Возвращает список активных предприятий добычи как рабочие места.
    /// </summary>
    public IEnumerable<ActivitySite> GetSites(World world)
    {
        var sites = new List<ActivitySite>();
        foreach (var site in _system.Sites)
        {
            if (site.IsActive)
            {
                // Создаем RoadCell из координат предприятия
                var entrance = new RoadCell(site.CenterX, site.CenterY);

                sites.Add(new ActivitySite(
                    Id: site.Id,
                    Name: $"{site.Type} Extraction Site #{site.Id}",
                    Kind: ActivitySiteKind.Work,
                    Entrance: entrance,
                    Capacity: site.BaseExtractionRate / 5
                ));
            }
        }
        return sites;
    }
}