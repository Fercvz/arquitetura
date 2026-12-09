using System.Windows;
using System.Windows.Input;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Features.Visualization.IsolateStorey;

internal partial class IsolateStoreyWindow : Window
{
    private readonly IsolateStoreyViewModel _viewModel;

    public IsolateStoreyWindow(IsolateStoreyViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Icon = IconRenderer.Render(IconKeys.Logo, 32, IconTheme.Light);
    }

    private void OnApply(object sender, RoutedEventArgs e) => Confirm();

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: StoreyOption })
            Confirm();
    }

    private void Confirm()
    {
        if (_viewModel.CanApply)
            DialogResult = true;
    }
}
