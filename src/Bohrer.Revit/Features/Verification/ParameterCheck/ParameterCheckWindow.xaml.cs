using System.Windows;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Features.Verification.ParameterCheck;

internal partial class ParameterCheckWindow : Window
{
    private readonly ParameterCheckViewModel _viewModel;

    public ParameterCheckWindow(ParameterCheckViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Icon = IconRenderer.Render(IconKeys.Logo, 32, IconTheme.Light);
        Loaded += (_, _) => SearchBox.Focus();
    }

    private void OnSelectAll(object sender, RoutedEventArgs e) => _viewModel.SelectAllVisible(true);

    private void OnSelectNone(object sender, RoutedEventArgs e) => _viewModel.SelectAllVisible(false);

    private void OnCreate(object sender, RoutedEventArgs e)
    {
        if (_viewModel.CanCreate)
            DialogResult = true;
    }
}
