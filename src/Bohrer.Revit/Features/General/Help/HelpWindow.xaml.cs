using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Bohrer.Core.Help;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.Features.General.Help;

/// <summary>
/// Janela de Ajuda: uma aba por botão, montada a partir de <see cref="HelpCatalog"/>. Cada aba tem o cabeçalho do botão
/// (ícone, para que serve, painel e onde funciona) e, em duas colunas, Antes de usar e Passo a passo; Regras e Atenção.
/// </summary>
internal partial class HelpWindow : Window
{
    private static readonly Brush Accent = Hex("#1F6FC5");
    private static readonly Brush AccentText = Hex("#174E8C");
    private static readonly Brush Subtle = Hex("#5F6368");
    private static readonly Brush Body = Hex("#3C4043");
    private static readonly Brush Divider = Hex("#E5E7EA");
    private static readonly Brush Tile = Hex("#F2F2F2");
    private static readonly Brush ChipGray = Hex("#EEF0F2");
    private static readonly Brush ChipBlue = Hex("#E3EEFA");
    private static readonly Brush Bullet = Hex("#8A9099");
    private static readonly Brush CodeBackground = Hex("#F1F3F4");

    private readonly IReadOnlyList<HelpTopic> _topics;
    private readonly Dictionary<string, TabItem> _tabs = new();

    public HelpWindow(IReadOnlyList<HelpTopic> topics)
    {
        InitializeComponent();
        _topics = topics;
        Icon = IconRenderer.Render(IconKeys.Logo, 32, IconTheme.Light);

        foreach (var topic in topics)
        {
            var tab = new TabItem { Header = topic.Tab, Content = Page(topic) };
            _tabs[topic.Id] = tab;
            Tabs.Items.Add(tab);
        }

        Tabs.SelectedIndex = 0;
    }

    /// <summary>Abre a aba de um botão (ex.: pela tabela da aba Início).</summary>
    public void ShowTopic(string id)
    {
        if (_tabs.TryGetValue(id, out var tab))
            Tabs.SelectedItem = tab;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private UIElement Page(HelpTopic topic)
    {
        var page = new StackPanel { Margin = new Thickness(16, 14, 16, 16) };
        page.Children.Add(Header(topic));

        var columns = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(topic.IsOverview ? 1.25 : 1.2, GridUnitType.Star) });

        var (left, right) = topic.IsOverview ? Overview(topic) : ButtonPage(topic);
        Grid.SetColumn(left, 0);
        Grid.SetColumn(right, 2);
        columns.Children.Add(left);
        columns.Children.Add(right);
        page.Children.Add(columns);

        return new ScrollViewer
        {
            Content = page,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
    }

    private static UIElement Header(HelpTopic topic)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var tile = new Border
        {
            Width = 58,
            Height = 58,
            CornerRadius = new CornerRadius(8),
            Background = Tile,
            VerticalAlignment = VerticalAlignment.Top,
            Child = IconImage(topic.Icon, 44),
        };
        grid.Children.Add(tile);

        var text = new StackPanel { Margin = new Thickness(14, 0, 0, 0) };
        text.Children.Add(new TextBlock { Text = topic.Title, FontSize = 16, FontWeight = FontWeights.SemiBold });
        var purpose = Rich(topic.Purpose);
        purpose.Foreground = Body;
        purpose.Margin = new Thickness(0, 2, 0, 0);
        purpose.MaxWidth = 820;
        purpose.HorizontalAlignment = HorizontalAlignment.Left;
        text.Children.Add(purpose);

        var chips = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        if (topic.IsOverview)
        {
            chips.Children.Add(Pill("Leia antes do primeiro uso", ChipBlue, AccentText));
        }
        else
        {
            chips.Children.Add(Pill("Painel " + topic.Panel, ChipGray, Body));
            chips.Children.Add(Pill("Funciona em: " + topic.Where, ChipBlue, AccentText));
        }

        text.Children.Add(chips);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        return new Border
        {
            BorderBrush = Divider,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 12),
            Child = grid,
        };
    }

    private static (FrameworkElement Left, FrameworkElement Right) ButtonPage(HelpTopic topic)
    {
        var left = new StackPanel();
        UIElement before = topic.Before.Count > 0
            ? Checklist(topic.Before)
            : new TextBlock { Text = "Nada a preparar.", Foreground = Subtle };
        left.Children.Add(Section("Antes de usar", before));
        left.Children.Add(Section("Passo a passo", Numbered(topic.Steps, StepNumber, 29, 1), first: false));

        var rules = new StackPanel();
        if (topic.RulesInOrder.Count > 0)
        {
            if (topic.RulesIntro is { } intro)
            {
                var introText = Rich(intro);
                introText.Margin = new Thickness(0, 0, 0, 6);
                rules.Children.Add(introText);
            }

            var order = Numbered(topic.RulesInOrder, OrderNumber, 24, 0);
            order.Margin = new Thickness(0, 0, 0, 4);
            rules.Children.Add(order);
        }

        if (topic.Rules.Count > 0)
            rules.Children.Add(Bullets(topic.Rules));

        for (var i = 0; i < topic.RuleGroups.Count; i++)
        {
            var group = topic.RuleGroups[i];
            rules.Children.Add(new TextBlock
            {
                Text = group.Title,
                FontWeight = FontWeights.SemiBold,
                Foreground = AccentText,
                Margin = new Thickness(0, i == 0 ? 0 : 10, 0, 5),
            });
            rules.Children.Add(Bullets(group.Items));
        }

        var right = new StackPanel();
        right.Children.Add(Section("Regras", rules));
        if (topic.Warnings.Count > 0)
            right.Children.Add(Warning(topic.Warnings));

        return (left, right);
    }

    private (FrameworkElement Left, FrameworkElement Right) Overview(HelpTopic overview)
    {
        var left = new StackPanel();
        left.Children.Add(Section("O que o modelo precisa ter", Checklist(overview.Before)));
        left.Children.Add(Section("Vale para todos os botões", Bullets(overview.Rules), first: false));

        var table = new Grid();
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });

        var buttons = _topics.Where(topic => !topic.IsOverview).ToList();
        AddRow(table, 0, true, new TextBlock { Text = "Botão" }, new TextBlock { Text = "Painel" }, new TextBlock { Text = "Funciona em" });
        for (var i = 0; i < buttons.Count; i++)
        {
            var topic = buttons[i];
            var link = new Hyperlink(new Run(topic.Title)) { Foreground = Accent, TextDecorations = null };
            link.Click += (_, _) => ShowTopic(topic.Id);
            link.MouseEnter += (_, _) => link.TextDecorations = TextDecorations.Underline;
            link.MouseLeave += (_, _) => link.TextDecorations = null;

            var name = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = IconImage(topic.Icon, 20);
            icon.Margin = new Thickness(0, 0, 7, 0);
            name.Children.Add(icon);
            name.Children.Add(new TextBlock(link) { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });

            AddRow(table, i + 1, false, name, Wrapped(topic.Panel), Wrapped(topic.Where));
        }

        var right = new StackPanel();
        var hint = new TextBlock
        {
            Text = "Clique no nome do botão para abrir a explicação dele.",
            Foreground = Subtle,
            FontSize = 11.5,
            Margin = new Thickness(0, 8, 0, 0),
        };
        right.Children.Add(Section("Onde cada botão funciona", new StackPanel { Children = { table, hint } }));
        return (left, right);
    }

    private static void AddRow(Grid table, int row, bool header, params FrameworkElement[] cells)
    {
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var column = 0; column < cells.Length; column++)
        {
            if (header && cells[column] is TextBlock title)
            {
                title.FontWeight = FontWeights.SemiBold;
                title.Foreground = Subtle;
            }

            var cell = new Border
            {
                BorderBrush = header ? Hex("#D0D4D9") : Divider,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(column == 0 ? 2 : 8, 5, 8, 5),
                Child = cells[column],
            };
            cells[column].VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, column);
            table.Children.Add(cell);
        }
    }

    private static FrameworkElement Section(string title, UIElement body, bool first = true)
    {
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        heading.Children.Add(new Border
        {
            Width = 4,
            Height = 15,
            CornerRadius = new CornerRadius(2),
            Background = Accent,
            Margin = new Thickness(0, 0, 8, 0),
        });
        heading.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold });

        var section = new StackPanel { Margin = new Thickness(0, first ? 0 : 16, 0, 0) };
        section.Children.Add(heading);
        section.Children.Add(body);
        return section;
    }

    /// <summary>Lista de conferência: as caixas podem ser marcadas enquanto o usuário prepara o modelo.</summary>
    private static StackPanel Checklist(IEnumerable<string> items)
    {
        var list = new StackPanel();
        foreach (var item in items)
        {
            list.Children.Add(new CheckBox
            {
                Content = Rich(item),
                VerticalContentAlignment = VerticalAlignment.Top,
                Padding = new Thickness(7, -2, 0, 0),
                Margin = new Thickness(0, 0, 0, 7),
                Focusable = false,
            });
        }

        return list;
    }

    private static StackPanel Numbered(IReadOnlyList<string> items, Func<int, UIElement> marker, double indent, double textTop)
    {
        var list = new StackPanel();
        for (var i = 0; i < items.Count; i++)
            list.Children.Add(Item(marker(i + 1), indent, items[i], 7, textTop));
        return list;
    }

    private static StackPanel Bullets(IEnumerable<string> items)
    {
        var list = new StackPanel();
        foreach (var item in items)
        {
            var dot = new Ellipse
            {
                Width = 5,
                Height = 5,
                Fill = Bullet,
                Margin = new Thickness(2, 7, 0, 0),
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            list.Children.Add(Item(dot, 14, item, 6, 0));
        }

        return list;
    }

    private static UIElement StepNumber(int number) => new Border
    {
        Width = 20,
        Height = 20,
        CornerRadius = new CornerRadius(10),
        Background = Accent,
        VerticalAlignment = VerticalAlignment.Top,
        HorizontalAlignment = HorizontalAlignment.Left,
        Child = new TextBlock
        {
            Text = number.ToString(),
            Foreground = Brushes.White,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        },
    };

    private static UIElement OrderNumber(int number) => new TextBlock
    {
        Text = number + ".",
        FontWeight = FontWeights.SemiBold,
        Foreground = AccentText,
        Margin = new Thickness(4, 0, 0, 0),
    };

    /// <summary>Linha de lista: marcador à esquerda, texto com quebra à direita.</summary>
    private static Grid Item(UIElement marker, double indent, string text, double spacing, double textTop)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, spacing) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(indent) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(marker);
        var body = Rich(text);
        body.Margin = new Thickness(0, textTop, 0, 0);
        Grid.SetColumn(body, 1);
        grid.Children.Add(body);
        return grid;
    }

    private static Border Warning(IReadOnlyList<string> warnings)
    {
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = "Atenção", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        if (warnings.Count == 1)
            content.Children.Add(Rich(warnings[0]));
        else
            content.Children.Add(Bullets(warnings));

        return new Border
        {
            Background = Hex("#FFF4E5"),
            BorderBrush = Hex("#F0B45A"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(12, 9, 12, 5),
            Margin = new Thickness(0, 16, 0, 0),
            Child = content,
        };
    }

    private static Border Pill(string text, Brush background, Brush foreground) => new()
    {
        Background = background,
        CornerRadius = new CornerRadius(10),
        Padding = new Thickness(9, 1, 9, 2),
        Margin = new Thickness(0, 0, 6, 0),
        Child = new TextBlock { Text = text, FontSize = 11.5, Foreground = foreground },
    };

    private static TextBlock Wrapped(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    /// <summary>Texto com **negrito**, *itálico* e `código` (ver <see cref="InlineMarkup"/>).</summary>
    private static TextBlock Rich(string markup)
    {
        var block = new TextBlock { TextWrapping = TextWrapping.Wrap };
        foreach (var run in InlineMarkup.Parse(markup))
        {
            var inline = new Run(run.Text);
            switch (run.Style)
            {
                case InlineStyle.Bold:
                    inline.FontWeight = FontWeights.SemiBold;
                    break;
                case InlineStyle.Italic:
                    inline.FontStyle = FontStyles.Italic;
                    break;
                case InlineStyle.Code:
                    inline.FontFamily = new FontFamily("Consolas");
                    inline.Background = CodeBackground;
                    break;
            }

            block.Inlines.Add(inline);
        }

        return block;
    }

    private static Image IconImage(string key, int size) => new()
    {
        Source = IconRenderer.Render(key, size, IconTheme.Light),
        Width = size,
        Height = size,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static Brush Hex(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }
}
