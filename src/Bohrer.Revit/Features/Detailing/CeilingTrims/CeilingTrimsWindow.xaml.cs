using System.Windows;
using Bohrer.Revit.Features.Detailing.FinishLayers;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Features.Detailing.CeilingTrims;

internal partial class CeilingTrimsWindow : Window
{
    private readonly CeilingTrimsViewModel _viewModel;

    public CeilingTrimsWindow(CeilingTrimsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Icon = IconRenderer.Render(IconKeys.Logo, 32, IconTheme.Light);

        // O cabeçalho de cada coluna passa a ser o filtro dela (título + funil).
        foreach (var column in CeilingsGrid.Columns)
        {
            if (column.Header is string title && viewModel.Filters.FirstOrDefault(filter => filter.Title == title) is { } columnFilter)
                column.Header = columnFilter;
        }
    }

    private void OnTabica(object sender, RoutedEventArgs e) => _viewModel.ApplyToSelected(TrimFinish.Tabica);

    private void OnCantoneira(object sender, RoutedEventArgs e) => _viewModel.ApplyToSelected(TrimFinish.Cantoneira);

    private void OnNone(object sender, RoutedEventArgs e) => _viewModel.ApplyToSelected(TrimFinish.None);

    private void OnRun(object sender, RoutedEventArgs e) => DialogResult = true;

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
}
