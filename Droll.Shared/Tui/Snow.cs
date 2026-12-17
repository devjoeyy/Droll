using Lantern.Tui.Animations;

namespace Droll.Shared.Tui;

public class Snow(Func<bool> isSnowing) : ParticleLayer
{
    private const int CellsPerFlake = 22;

    protected override int CountIn(Size area) => isSnowing() ? area.Width * area.Height / CellsPerFlake : 0;
    protected override Particle Create(Size area) => FlakeAt(Random.Shared.NextDouble() * area.Height, area);
    protected override Particle CreateReplacement(Size area) => FlakeAt(0, area);

    private static Flake FlakeAt(double y, Size area) => new(nearness: Random.Shared.NextDouble()) { X = Random.Shared.NextDouble() * area.Width, Y = y };
}

public class Flake(double nearness) : Particle
{
    private const double SwaySpeed = 0.8;
    private const double SwayWidth = 1.5;
    private readonly double _speed = 0.6 + nearness * 1.6;
    private readonly double _swayStart = Random.Shared.NextDouble() * Math.Tau;

    public override void Move(double seconds) => Y += _speed * seconds;

    public override void Draw(IDrawSurface surface, double time)
    {
        var x = (int)(X + Math.Sin(time * SwaySpeed + _swayStart) * SwayWidth);
        var y = (int)Y;
        if (nearness > 0.75) surface.DrawText(x, y, "*", "near");
        else if (nearness > 0.4) surface.DrawText(x, y, "•", "middle");
        else surface.DrawText(x, y, "·", "far");
    }
}
