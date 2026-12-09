using System.Windows;
using System.Windows.Threading;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Features.Visualization.CreateViews;

internal partial class CreateViewsWindow : Window
{
    private readonly CreateViewsViewModel _viewModel;

    public CreateViewsWindow(CreateViewsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Icon = IconRenderer.Render(IconKeys.Logo, 32, IconTheme.Light);
        Loaded += (_, _) => FocusName();
    }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        _viewModel.Add();
        FocusName();
    }

    private void OnRemove(object sender, RoutedEventArgs e) => _viewModel.RemoveSelected();

    private void OnCreate(object sender, RoutedEventArgs e)
    {
        if (_viewModel.CanCreate)
            DialogResult = true;
    }

    /// <summary>Cursor no fim do nome, para continuar depois de "3D-IFC-".</summary>
    private void FocusName() =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            NameBox.Focus();
            NameBox.CaretIndex = NameBox.Text.Length;
        });
}
