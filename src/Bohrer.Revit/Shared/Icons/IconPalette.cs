using System.Windows.Media;

namespace Bohrer.Revit.Shared.Icons;

/// <summary>Tema da interface do Revit (claro ou escuro).</summary>
public enum IconTheme
{
    Light,
    Dark,
}

/// <summary>Cores dos ícones para cada tema.</summary>
public sealed record IconPalette(Color Stroke, Color Muted, Color Accent, Color AccentFill, Color Danger)
{
    public static IconPalette Light { get; } = new(
        Stroke: Color.FromRgb(0x2B, 0x2B, 0x2B),
        Muted: Color.FromRgb(0x9A, 0xA0, 0xA6),
        Accent: Color.FromRgb(0x1F, 0x6F, 0xC5),
        AccentFill: Color.FromArgb(0x59, 0x1F, 0x6F, 0xC5),
        Danger: Color.FromRgb(0xD0, 0x3A, 0x3A));

    public static IconPalette Dark { get; } = new(
        Stroke: Color.FromRgb(0xE6, 0xE6, 0xE6),
        Muted: Color.FromRgb(0x8A, 0x90, 0x99),
        Accent: Color.FromRgb(0x5A, 0xAE, 0xFF),
        AccentFill: Color.FromArgb(0x66, 0x5A, 0xAE, 0xFF),
        Danger: Color.FromRgb(0xFF, 0x6B, 0x6B));

    public static IconPalette For(IconTheme theme) => theme == IconTheme.Dark ? Dark : Light;
}
