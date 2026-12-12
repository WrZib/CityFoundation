using Library.Incidents;
using Library.Models;

namespace CityFoundation;

public partial class MainWindow
{
    private TornadoAftermathWindow? aftermathCard;

    private void OpenTornadoTree(TornadoTree tree)
    {
        if (viewModel.World is { } world)
            ShowAftermath(new(this, world, tree, viewModel.RefreshAfterIncident));
    }

    private void OpenTornadoGround(RoadCell cell)
    {
        if (viewModel.World is { } world)
            ShowAftermath(new(this, world, cell, viewModel.RefreshAfterIncident));
    }

    private void ShowAftermath(TornadoAftermathWindow card)
    {
        aftermathCard?.Close();
        aftermathCard = card;
        card.Closed += (_, _) => aftermathCard = null;
        card.Show();
    }
}
