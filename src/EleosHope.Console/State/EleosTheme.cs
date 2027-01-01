using MudBlazor;

namespace EleosHope.Console.State;

/// <summary>MudBlazor theme in Eleos colours: deep teal header,
/// green actions, warm paper background — the same identity the
/// hand-written console and the /unirse page already wear.</summary>
public static class EleosTheme
{
    public static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#1f6f5c",
            Secondary = "#0f3542",
            Background = "#f7f3ea",
            Surface = "#ffffff",
            AppbarBackground = "#0f3542",
            AppbarText = "#ffffff",
            TextPrimary = "#17323c",
            TextSecondary = "#52676f",
            Error = "#8a2a1b",
            LinesDefault = "#e4ded0"
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "0.8rem"
        }
    };
}
