using System.Windows;
using System.Windows.Media;
using System.Runtime.ExceptionServices;
using CityFoundation.Rendering;
using Library.Models;
using Library.Population;
using Library.Transport;
using Xunit;

namespace Library.Tests;

public class MotionRegressionTests
{
    [Fact]
    public void BusNeverJumpsBetweenStopsAndRetainsItsArrivalHeading()
    {
        var city = new TestCity();
        city.World.Roads.Clear();
        for (int y = 10; y <= 70; y++) city.World.Roads.Add(new(new(10, y), RoadType.Ordinary, RoadDirection.TwoWay, RoadAxis.Vertical));
        city.World.RebuildRoadNetwork(); city.Work.Entrance = new(10, 70);
        var line = TransitSystem.CreateLine(city.World, [city.Home.Id, city.Work.Id]);
        var bus = city.World.City.Vehicles.Single(v => v.Id == line.VehicleId);
        var engine = city.Engine();
        double maximumStep = bus.MaximumSpeedKmH / 3.6 / MovementTiming.GameSecondsPerMovementSecond / (city.World.CellSizeMeters * ConstructionGrid.CellSize);
        bool arrived = false;
        for (int i = 0; i < 1000; i++)
        {
            var before = bus.Position;
            engine.AdvanceGameTime(TimeSpan.FromSeconds(1));
            double distance = Math.Sqrt(Math.Pow(bus.Position.X - before.X, 2) + Math.Pow(bus.Position.Y - before.Y, 2));
            Assert.InRange(distance, 0, maximumStep + .000001);
            if (bus.CurrentBuildingId == city.Work.Id && bus.Journey is null)
            {
                Assert.Equal(0, bus.HeadingX); Assert.Equal(1, bus.HeadingY);
                arrived = true; break;
            }
        }
        Assert.True(arrived);
    }

    [Fact]
    public void StreetSpritesFitTheirLanesAndRemainStableWhileBusDwells()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                const double pixels = 10;
                var world = new World();
                var bus = new Vehicle { Id = Guid.NewGuid(), Kind = VehicleKind.Bus, Position = new(5.5, 5.5), HeadingX = 0, HeadingY = 1 };
                world.City.Vehicles.Add(bus);
                var layer = new CityMapLayer(world, pixels) { Width = 100, Height = 100 };
                layer.Measure(new Size(100, 100)); layer.Arrange(new Rect(0, 0, 100, 100)); layer.Refresh(null, null);
                var visual = (DrawingVisual)VisualTreeHelper.GetChild(layer, 3);
                Assert.True(visual.Drawing.Bounds.Width / pixels < .53 && visual.Drawing.Bounds.Height / pixels < .45,
                    "Isometric bus exceeds its projected footprint and body height.");
                Matrix before = visual.Transform.Value;
                for (int i = 0; i < 10; i++) layer.Refresh(null, null);
                Assert.Equal(before, visual.Transform.Value);
                world.City.Residents.Add(new Resident { Id = Guid.NewGuid(), Activity = ResidentActivity.Walking, Position = new(3.5, 3.5) });
                layer.Refresh(null, null);
                var pedestrian = (DrawingVisual)VisualTreeHelper.GetChild(layer, 3);
                Assert.True(pedestrian.Drawing.Bounds.Width / pixels < .13 && pedestrian.Drawing.Bounds.Height / pixels < .22,
                    "Pedestrian sprite exceeds its human-scale footprint or height.");
            }
            catch (Exception ex) { failure = ex; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
