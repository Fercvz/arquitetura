using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Shared.UI;

/// <summary>Tipo da mensagem: define o ícone e a cor.</summary>
internal enum MessageKind
{
    Success,
    Info,
    Warning,
    Error,
    Question,
}

/// <summary>Botão extra de uma mensagem (ex.: "Abrir relatório"). Fecha a janela e executa a ação.</summary>
internal sealed record MessageAction(string Label, Action Run);

/// <summary>Janela de mensagem do Bohrer: título, uma ou duas linhas e detalhes recolhidos.</summary>
internal partial class MessageWindow : Window
{
    public MessageWindow(
        MessageKind kind,
        string title,
        string? message,
        IReadOnlyList<string>? details,
        IReadOnlyList<MessageAction> actions,
        string primaryLabel,
        string? secondaryLabel)
    {
        InitializeComponent();
        Icon = IconRenderer.Render(IconKeys.Logo, 32, IconTheme.Light);

        var (color, glyph) = kind switch
        {
            MessageKind.Success => ("#2E7D32", "✓"),
            MessageKind.Warning => ("#E08600", "!"),
            MessageKind.Error => ("#C62828", "✕"),
            MessageKind.Question => ("#1F6FC5", "?"),
            _ => ("#1F6FC5", "i"),
        };
        IconCircle.Fill = (Brush)new BrushConverter().ConvertFromString(color)!;
        IconGlyph.Text = glyph;

        TitleText.Text = title;
        MessageText.Text = message ?? string.Empty;
        MessageText.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;

        if (details is { Count: > 0 })
            DetailsText.Text = string.Join(Environment.NewLine, details);
        else
            DetailsExpander.Visibility = Visibility.Collapsed;

        PrimaryButton.Content = primaryLabel;
        if (secondaryLabel is null)
        {
            SecondaryButton.Visibility = Visibility.Collapsed;
            PrimaryButton.IsCancel = true;
        }
        else
        {
            SecondaryButton.Content = secondaryLabel;
        }

        foreach (var action in actions)
        {
            var button = new Button { Content = action.Label, Style = (Style)FindResource("Bohrer.Button"), Margin = new Thickness(0, 0, 8, 0) };
            button.Click += (_, _) =>
            {
                ChosenAction = action.Run;
                DialogResult = false;
            };
            ActionsPanel.Children.Add(button);
        }
    }

    /// <summary>Ação escolhida num botão extra; roda depois que a janela fecha.</summary>
    public Action? ChosenAction { get; private set; }

    private void OnPrimary(object sender, RoutedEventArgs e) => DialogResult = true;
}
