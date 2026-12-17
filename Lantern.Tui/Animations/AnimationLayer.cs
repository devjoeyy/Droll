using Lantern.Tui.Rendering;

namespace Lantern.Tui.Animations;

public abstract class AnimationLayer
{
    public virtual void Advance(double seconds, Size area) { }
    public abstract void Draw(IDrawSurface surface, double time);
}
