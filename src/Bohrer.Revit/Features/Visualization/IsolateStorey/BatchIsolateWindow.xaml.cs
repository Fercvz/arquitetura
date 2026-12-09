using System.Windows;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

internal partial class BatchIsolateWindow : Window
{
    private readonly BatchIsolateViewModel _viewModel;

    public BatchIsolateWindow(BatchIsolateViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Icon = IconRenderer.Render(IconKeys.Logo, 32, IconTheme.Light);
    }

    private void OnSuggest(object sender, RoutedEventArgs e)
    {
        var filled = _viewModel.SuggestByName();
        if (filled == 0)
            MessageBox.Show(this, "Não encontrei pavimentos pelo nome das vistas sem pavimento.", "Bohrer", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OnSelectAll(object sender, RoutedEventArgs e) => _viewModel.SelectAll(true);

    private void OnSelectNone(object sender, RoutedEventArgs e) => _viewModel.SelectAll(false);

    private void OnIsolate(object sender, RoutedEventArgs e) => Finish(BatchAction.Isolate, _viewModel.CanIsolate);

    private void OnRestore(object sender, RoutedEventArgs e) => Finish(BatchAction.Restore, _viewModel.CanRestore);

    private void Finish(BatchAction action, bool allowed)
    {
        if (!allowed)
            return;

        _viewModel.Action = action;
        DialogResult = true;
    }
}
