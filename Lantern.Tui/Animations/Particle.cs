using Lantern.Tui.Rendering;

namespace Lantern.Tui.Animations;

public abstract class Particle
{
    public double X { get; set; }
    public double Y { get; set; }

    public abstract void Move(double seconds);
    public abstract void Draw(IDrawSurface surface, double time);

    public virtual bool IsGone(Size area) => X < 0 || Y < 0 || X >= area.Width || Y >= area.Height;
}
