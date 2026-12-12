using System.Windows;
using Library.Incidents;
using Library.Models;

namespace CityFoundation;

internal sealed partial class TornadoAftermathWindow : Window
{
    private readonly Func<bool> restore;
    private readonly Func<bool> secondary;
    private readonly Action refresh;

    // Настраивает карточку дерева, показывает его тип и подключает возврат и удаление.
    internal TornadoAftermathWindow(Window owner, World world, TornadoTree tree, Action refresh)
        : this(owner, refresh, () => TornadoAftermath.ResolveTree(world, tree, restore: true),
            () => TornadoAftermath.ResolveTree(world, tree, restore: false))
    {
        Title = Heading.Text = "Поваленное дерево";
        string type = tree.Type switch
        {
            TreeModelType.Spruce => "Ель",
            TreeModelType.Poplar => "Тополь",
            _ => "Лиственное дерево"
        };
        Details.Text = $"{type}\nДерево повалено торнадо.";
        TreeActions.Visibility = Visibility.Visible;
    }

    // Настраивает карточку следа и подключает восстановление одной клетки и всей карты.
    internal TornadoAftermathWindow(Window owner, World world, RoadCell cell, Action refresh)
        : this(owner, refresh, () => TornadoAftermath.RestoreGround(world, cell),
            () => TornadoAftermath.RestoreAllGround(world))
    {
        Title = Heading.Text = "След торнадо";
        Details.Text = $"Клетка ({cell.X}, {cell.Y})\nТорнадо снял растительный покров и оставил голую землю.";
        GroundActions.Visibility = Visibility.Visible;
    }

    // Инициализирует окно и сохраняет действия, доступные в этой карточке.
    private TornadoAftermathWindow(Window owner, Action refresh, Func<bool> restore, Func<bool> secondary)
    {
        InitializeComponent();
        Owner = owner;
        this.restore = restore;
        this.secondary = secondary;
        this.refresh = refresh;
    }

    // Выполняет восстановление дерева или выбранной клетки.
    private void Restore_Click(object sender, RoutedEventArgs e) => Apply(restore);
    // Удаляет дерево или восстанавливает все следы в зависимости от открытой карточки.
    private void Secondary_Click(object sender, RoutedEventArgs e) => Apply(secondary);

    // Обновляет карту после успешного действия и закрывает карточку.
    private void Apply(Func<bool> action)
    {
        if (action()) refresh();
        Close();
    }
}
