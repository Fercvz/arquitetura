using System.Reflection;
using Autodesk.Revit.UI;
using Bohrer.Revit.Commands;
using Bohrer.Revit.Infrastructure.Logging;
using Bohrer.Revit.Shared.Icons;

namespace Bohrer.Revit.App;

/// <summary>
/// Monta a aba do Bohrer a partir dos comandos marcados com <see cref="RibbonCommandAttribute"/>.
/// Um comando novo aparece sozinho na faixa de opções, sem mexer neste arquivo.
/// </summary>
internal sealed class RibbonBuilder
{
    private const int LargeIconSize = 32;
    private const int SmallIconSize = 16;

    private readonly UIControlledApplication _application;
    private readonly List<(RibbonButton Button, string Icon)> _buttons = new();

    public RibbonBuilder(UIControlledApplication application) => _application = application;

    public void Build(Assembly assembly)
    {
        var commands = DiscoverCommands(assembly);
        var theme = CurrentTheme();
        CreateTab();

        foreach (var panelDefinition in RibbonLayout.Panels)
        {
            var panelCommands = commands
                .Where(command => command.Attribute.PanelId == panelDefinition.Id)
                .OrderBy(command => command.Attribute.Order)
                .ThenBy(command => command.Attribute.Text, StringComparer.CurrentCulture)
                .ToList();

            if (panelCommands.Count == 0)
                continue;

            var panel = _application.CreateRibbonPanel(RibbonLayout.TabName, panelDefinition.Title);
            foreach (var (group, members) in Slots(panelCommands))
            {
                if (group is null)
                    AddButton(panel, assembly, members[0].Type, members[0].Attribute, theme);
                else
                    AddGroup(panel, assembly, group, members, theme);
            }
        }

        foreach (var orphan in commands.Where(command => RibbonLayout.Panels.All(panel => panel.Id != command.Attribute.PanelId)))
            Log.Warn($"O comando {orphan.Type.FullName} aponta para o painel '{orphan.Attribute.PanelId}', que não existe em RibbonLayout.");

        Log.Info($"Faixa de opções montada com {_buttons.Count} botões.");
    }

    /// <summary>Redesenha os ícones quando o usuário troca entre tema claro e escuro.</summary>
    public void RefreshIcons()
    {
        var theme = CurrentTheme();
        foreach (var (button, icon) in _buttons)
        {
            button.LargeImage = IconRenderer.Render(icon, LargeIconSize, theme);
            button.Image = IconRenderer.Render(icon, SmallIconSize, theme);
        }
    }

    /// <summary>
    /// Posições do painel, na ordem: um comando sozinho ou um botão com seta com os comandos do grupo (na posição do
    /// primeiro deles).
    /// </summary>
    private static List<(ButtonGroupDefinition? Group, List<(Type Type, RibbonCommandAttribute Attribute)> Members)> Slots(
        IEnumerable<(Type Type, RibbonCommandAttribute Attribute)> commands)
    {
        var slots = new List<(ButtonGroupDefinition? Group, List<(Type Type, RibbonCommandAttribute Attribute)> Members)>();
        foreach (var command in commands)
        {
            var group = command.Attribute.Group is { } id ? RibbonLayout.Groups.FirstOrDefault(item => item.Id == id) : null;
            if (command.Attribute.Group is not null && group is null)
                Log.Warn($"O comando {command.Type.FullName} aponta para o grupo '{command.Attribute.Group}', que não existe em RibbonLayout.");

            var existing = group is null ? -1 : slots.FindIndex(slot => slot.Group == group);
            if (existing >= 0)
                slots[existing].Members.Add(command);
            else
                slots.Add((group, new List<(Type Type, RibbonCommandAttribute Attribute)> { command }));
        }

        return slots;
    }

    private void AddButton(RibbonPanel panel, Assembly assembly, Type type, RibbonCommandAttribute attribute, IconTheme theme)
    {
        if (panel.AddItem(ButtonData(assembly, type, attribute, theme, attribute.Text)) is PushButton button)
            _buttons.Add((button, attribute.Icon));
    }

    /// <summary>
    /// Botão com seta, como o 3D View do Revit: mostra o nome e o ícone do grupo; o clique faz o primeiro comando e a
    /// seta abre a lista com todos.
    /// </summary>
    private void AddGroup(RibbonPanel panel, Assembly assembly, ButtonGroupDefinition group,
        List<(Type Type, RibbonCommandAttribute Attribute)> members, IconTheme theme)
    {
        // Botão com seta, com nome e ícone do grupo (como o "3D View" do Revit): a seta abre os comandos. O botão
        // dividido da API (SplitButton) mostraria sempre o nome do primeiro comando.
        var data = new PulldownButtonData($"Bohrer.Group.{group.Id}", group.Text)
        {
            LargeImage = IconRenderer.Render(group.Icon, LargeIconSize, theme),
            Image = IconRenderer.Render(group.Icon, SmallIconSize, theme),
            ToolTip = group.ToolTip,
        };

        if (panel.AddItem(data) is not PulldownButton pulldown)
            return;

        foreach (var (type, attribute) in members)
        {
            // Na lista, uma linha só por item.
            if (pulldown.AddPushButton(ButtonData(assembly, type, attribute, theme, attribute.Text.Replace('\n', ' '))) is { } button)
                _buttons.Add((button, attribute.Icon));
        }

        _buttons.Add((pulldown, group.Icon));
    }

    private static PushButtonData ButtonData(Assembly assembly, Type type, RibbonCommandAttribute attribute, IconTheme theme, string text)
    {
        var data = new PushButtonData(type.FullName, text, assembly.Location, type.FullName)
        {
            LargeImage = IconRenderer.Render(attribute.Icon, LargeIconSize, theme),
            Image = IconRenderer.Render(attribute.Icon, SmallIconSize, theme),
        };

        if (!string.IsNullOrWhiteSpace(attribute.ToolTip))
            data.ToolTip = attribute.ToolTip;
        if (!string.IsNullOrWhiteSpace(attribute.Description))
            data.LongDescription = attribute.Description;
        if (attribute.Availability is { } availability)
            data.AvailabilityClassName = availability.FullName;
        return data;
    }

    private void CreateTab()
    {
        try
        {
            _application.CreateRibbonTab(RibbonLayout.TabName);
        }
        catch (Autodesk.Revit.Exceptions.ArgumentException)
        {
            // A aba já existe (por exemplo, criada por outra versão do plugin).
        }
    }

    private static IconTheme CurrentTheme() =>
        UIThemeManager.CurrentTheme == UITheme.Dark ? IconTheme.Dark : IconTheme.Light;

    private static List<(Type Type, RibbonCommandAttribute Attribute)> DiscoverCommands(Assembly assembly)
    {
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = ex.Types.OfType<Type>().ToArray();
        }

        return types
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IExternalCommand).IsAssignableFrom(type))
            .Select(type => (Type: type, Attribute: type.GetCustomAttribute<RibbonCommandAttribute>()))
            .Where(item => item.Attribute is not null)
            .Select(item => (item.Type, item.Attribute!))
            .ToList();
    }
}
