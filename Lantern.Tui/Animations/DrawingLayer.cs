using Lantern.Tui.Rendering;

namespace Lantern.Tui.Animations;

public class DrawingLayer(Action<IDrawSurface, double> draw) : AnimationLayer
{
    public override void Draw(IDrawSurface surface, double time) => draw(surface, time);
}
