namespace Bohrer.Revit.Commands;

/// <summary>
/// Coloca um comando na faixa de opções do Bohrer.
/// </summary>
/// <example>
/// <code>
/// [Transaction(TransactionMode.Manual)]
/// [RibbonCommand(PanelIds.Verification, "Meu\nComando", IconKeys.Logo, Order = 30, ToolTip = "O que o comando faz.")]
/// public sealed class MyCommand : BohrerCommand { ... }
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class RibbonCommandAttribute : Attribute
{
    /// <param name="panelId">Painel onde o botão aparece (ver <see cref="App.PanelIds"/>).</param>
    /// <param name="text">Texto do botão. Use \n para quebrar em duas linhas.</param>
    /// <param name="icon">Chave do ícone (ver <see cref="Shared.Icons.IconKeys"/>).</param>
    public RibbonCommandAttribute(string panelId, string text, string icon)
    {
        PanelId = panelId;
        Text = text;
        Icon = icon;
    }

    public string PanelId { get; }

    public string Text { get; }

    public string Icon { get; }

    /// <summary>Posição do botão dentro do painel (menor primeiro).</summary>
    public int Order { get; set; }

    /// <summary>Texto curto mostrado ao passar o mouse.</summary>
    public string? ToolTip { get; set; }

    /// <summary>Texto longo mostrado quando o mouse fica parado sobre o botão.</summary>
    public string? Description { get; set; }

    /// <summary>Classe <c>IExternalCommandAvailability</c> que decide quando o botão fica habilitado.</summary>
    public Type? Availability { get; set; }

    /// <summary>
    /// Botão com seta em que o comando entra, em vez de ter um botão próprio (ver <see cref="App.ButtonGroupIds"/>).
    /// O botão do grupo fica na posição do comando de menor <see cref="Order"/>, que também é a ação do clique direto.
    /// </summary>
    public string? Group { get; set; }
}
