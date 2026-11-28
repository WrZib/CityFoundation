using System.Diagnostics;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using CityFoundation.Rendering;
using Library.Models;
using Library.Population;
using Library.Transport;
using Xunit;
using Xunit.Abstractions;

namespace Library.Tests;

public class RenderingPerformanceTests(ITestOutputHelper output)
{
    [Fact]
    public void MeasureSteadyStateCityFrames()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var world = new World(42, 1, 1);
                for (int i = 0; i < 500; i++) world.City.Buildings.Add(new CityBuilding { Id = Guid.NewGuid(), Name = "Дом",
                    Cell = new(i % 100, i / 100 + 10), Entrance = new(i % 100, i / 100 + 9), Kind = BuildingKind.Home });
                for (int i = 0; i < 100; i++) world.City.Residents.Add(new Resident { Id = Guid.NewGuid(), Name = "Житель",
                    Position = new(i % 50 + .5, i / 50 + .5), Activity = ResidentActivity.Walking });
                var route = Enumerable.Range(0, 200).Select(x => new RoadCell(x, 0)).ToArray();
                var layer = new CityMapLayer(world, 2.5) { Width = 512, Height = 512 };
                layer.Measure(new Size(512, 512)); layer.Arrange(new Rect(0, 0, 512, 512));
                for (int i = 0; i < 10; i++) Frame();
                long before = GC.GetAllocatedBytesForCurrentThread();
                var watch = Stopwatch.StartNew();
                for (int i = 0; i < 120; i++) Frame();
                watch.Stop();
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.True(allocated / 120 < 512_000, "Steady-state drawing allocates over 512 KB per frame; static drawings may be rebuilt.");
                string result = $"City layer, 500 buildings / 100 pedestrians / 200 route cells: {watch.Elapsed.TotalMilliseconds / 120:F3} ms/frame, {allocated / 120} bytes/frame.";
                output.WriteLine(result);
                var path = Environment.GetEnvironmentVariable("CITY_PERFORMANCE_LOG");
                if (!string.IsNullOrEmpty(path)) File.AppendAllText(path, result + Environment.NewLine);

                void Frame()
                {
                    foreach (var person in world.City.Residents) person.Position = person.Position with { X = person.Position.X + .001 };
                    layer.Refresh(null, route); layer.UpdateLayout();
                }
            }
            catch (Exception ex) { failure = ex; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)));
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
