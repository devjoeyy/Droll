using Lantern.Tui.Animations;

namespace Droll.Shared.Tui;

public class Banner : Animation
{
    private static readonly string[] Logo =
    [
        "██████╗  ██████╗   ██████╗  ██╗      ██╗     ",
        "██╔══██╗ ██╔══██╗ ██╔═══██╗ ██║      ██║     ",
        "██║  ██║ ██████╔╝ ██║   ██║ ██║      ██║     ",
        "██║  ██║ ██╔══██╗ ██║   ██║ ██║      ██║     ",
        "██████╔╝ ██║  ██║ ╚██████╔╝ ███████╗ ███████╗",
        "╚═════╝  ╚═╝  ╚═╝  ╚═════╝  ╚══════╝ ╚══════╝",
    ];

    public Banner(Func<bool> snow) : base("banner", Theme.Banner)
    {
        Rows = Logo.Length + 3;
        Layers = [new Snow(() => snow() && DateTime.Now.Month == 12), new ShiningArtLayer(Logo) { Top = 1 }];
    }
}
