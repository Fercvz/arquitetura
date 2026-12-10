using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using Bohrer.Revit.Features.Detailing.FinishLayers;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Features.General.Settings;

internal partial class SettingsWindow : Window
{
    private const double CategoryColumnWidth = 32;

    private readonly SettingsViewModel _viewModel;

    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Icon = IconRenderer.Render(IconKeys.Logo, 32, IconTheme.Light);
        AddCategoryColumns(viewModel.ParameterMatrix);
        Loaded += (_, _) => SearchBox.Focus();

        // Aba Camadas: o cabeçalho de cada coluna passa a ser o filtro dela (caixa da coluna, título e funil).
        foreach (var column in WallsGrid.Columns)
        {
            if (column.Header is string title && viewModel.Finish.Filters.FirstOrDefault(filter => filter.Title == title) is { } columnFilter)
                column.Header = columnFilter;
        }
    }

    /// <summary>Uma coluna de caixas de marcação por categoria (a quantidade vem do código, não do XAML).</summary>
    private void AddCategoryColumns(ParameterMatrixViewModel matrix)
    {
        var headerTemplate = (DataTemplate)FindResource("Matrix.Header");
        foreach (var column in matrix.Columns)
        {
            MatrixGrid.Columns.Add(new DataGridTemplateColumn
            {
                Header = column,
                HeaderTemplate = headerTemplate,
                CellTemplate = CellTemplate(column.Index),
                Width = new DataGridLength(CategoryColumnWidth),
                CanUserResize = false,
                CanUserSort = false,
            });
        }
    }

    /// <summary>Caixa de marcação da célula; fundo cinza quando os elementos da categoria não têm o parâmetro.</summary>
    private static DataTemplate CellTemplate(int index)
    {
        var xaml = $$"""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
              <Border>
                <Border.Style>
                  <Style TargetType="Border">
                    <Setter Property="Background" Value="Transparent" />
                    <Style.Triggers>
                      <DataTrigger Binding="{Binding Cells[{{index}}].HasParameter}" Value="False">
                        <Setter Property="Background" Value="#F1F3F4" />
                        <Setter Property="ToolTip" Value="Os elementos desta categoria não têm o parâmetro. Se marcar, todos aparecem como sem valor." />
                      </DataTrigger>
                    </Style.Triggers>
                  </Style>
                </Border.Style>
                <CheckBox HorizontalAlignment="Center" VerticalAlignment="Center"
                          IsChecked="{Binding Cells[{{index}}].IsChecked, UpdateSourceTrigger=PropertyChanged}" />
              </Border>
            </DataTemplate>
            """;
        return (DataTemplate)XamlReader.Parse(xaml);
    }

    private void OnHeaderClick(object sender, RoutedEventArgs e)
    {
        if (sender is DataGridColumnHeader { Column.Header: MatrixColumn column })
            _viewModel.ParameterMatrix.ToggleColumn(column.Index);
    }

    /// <summary>Aba Camadas: o funil do cabeçalho abre a lista de valores da coluna.</summary>
    private void OnFilterClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true; // não ordena a coluna
        if (sender is not FrameworkElement { DataContext: ColumnFilter filter } button)
            return;

        _viewModel.Finish.LoadFilter(filter);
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

    private void OnSelectAll(object sender, RoutedEventArgs e) => _viewModel.ParameterMatrix.SetAllVisible(true);

    private void OnSelectNone(object sender, RoutedEventArgs e) => _viewModel.ParameterMatrix.SetAllVisible(false);

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (_viewModel.CanSave)
            DialogResult = true;
    }
}
