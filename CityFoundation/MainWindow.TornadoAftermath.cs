using Library.Incidents;
using Library.Models;

namespace CityFoundation;

public partial class MainWindow
{
    private TornadoAftermathWindow? aftermathCard;

    // Открывает карточку выбранного дерева с действиями для текущей карты.
    private void OpenTornadoTree(TornadoTree tree)
    {
        if (viewModel.World is { } world)
            ShowAftermath(new(this, world, tree, viewModel.RefreshAfterIncident));
    }

    // Открывает карточку выбранной клетки со следом торнадо.
    private void OpenTornadoGround(RoadCell cell)
    {
        if (viewModel.World is { } world)
            ShowAftermath(new(this, world, cell, viewModel.RefreshAfterIncident));
    }

    // Показывает новую карточку и закрывает предыдущую, чтобы они не накапливались.
    private void ShowAftermath(TornadoAftermathWindow card)
    {
        aftermathCard?.Close();
        aftermathCard = card;
        card.Closed += (_, _) => aftermathCard = null;
        card.Show();
    }
}
