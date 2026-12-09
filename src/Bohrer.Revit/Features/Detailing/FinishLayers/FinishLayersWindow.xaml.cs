using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Features.Detailing.FinishLayers;

internal partial class FinishLayersWindow : Window
{
    private readonly FinishLayersViewModel _viewModel;

    public FinishLayersWindow(FinishLayersViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Icon = IconRenderer.Render(IconKeys.Logo, 32, IconTheme.Light);

        // O cabeçalho de cada coluna passa a ser o filtro dela (título + funil).
        foreach (var column in RoomsGrid.Columns)
        {
            if (column.Header is string title && viewModel.Filters.FirstOrDefault(filter => filter.Title == title) is { } columnFilter)
                column.Header = columnFilter;
        }
    }

    /// <summary>
    /// Marcar uma linha não troca a linha selecionada, que é a origem do "Copiar para as marcadas": o DataGrid
    /// seleciona a linha de qualquer célula clicada, até a da caixa de marcar, então a seleção volta logo depois.
    /// </summary>
    private void OnMarkMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.CurrentRow is not { } current)
            return;

        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (RoomsGrid.Items.Contains(current))
                RoomsGrid.SelectedItem = current;
        }));
    }

    private void OnFilterClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true; // não ordena a coluna
        if (sender is not FrameworkElement { DataContext: ColumnFilter filter } button)
            return;

        _viewModel.LoadFilter(filter);
        FilterPopup.DataContext = filter;
        FilterPopup.PlacementTarget = button;
        FilterPopup.IsOpen = true;
    }

    private void OnFilterClear(object sender, RoutedEventArgs e)
    {
        (FilterPopup.DataContext as ColumnFilter)?.Clear();
        FilterPopup.IsOpen = false;
    }

    private void OnFilterClose(object sender, RoutedEventArgs e) => FilterPopup.IsOpen = false;

    private void OnSelectAll(object sender, RoutedEventArgs e) => _viewModel.SelectAll(true);

    private void OnSelectNone(object sender, RoutedEventArgs e) => _viewModel.SelectAll(false);

    private void OnCopy(object sender, RoutedEventArgs e) => _viewModel.CopyCurrentToSelected();

    private void OnCreate(object sender, RoutedEventArgs e) => Finish(FinishAction.Create, _viewModel.CanCreate);

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.CanRemove)
            return;

        var answer = MessageBox.Show(
            this,
            "Apagar as camadas que o Bohrer criou nos ambientes marcados?\n\nAcabamentos feitos à mão não são tocados. Um Ctrl+Z no Revit desfaz.",
            "Bohrer",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (answer == MessageBoxResult.Yes)
            Finish(FinishAction.Remove, true);
    }

    private void Finish(FinishAction action, bool allowed)
    {
        if (!allowed)
            return;

        _viewModel.Action = action;
        DialogResult = true;
    }
}
