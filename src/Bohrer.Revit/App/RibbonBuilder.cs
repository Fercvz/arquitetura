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
    private readonly List<(PushButton Button, string Icon)> _buttons = new();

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
            foreach (var (type, attribute) in panelCommands)
                AddButton(panel, assembly, type, attribute, theme);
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

    private void AddButton(RibbonPanel panel, Assembly assembly, Type type, RibbonCommandAttribute attribute, IconTheme theme)
    {
        var data = new PushButtonData(type.FullName, attribute.Text, assembly.Location, type.FullName)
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

        if (panel.AddItem(data) is PushButton button)
            _buttons.Add((button, attribute.Icon));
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
