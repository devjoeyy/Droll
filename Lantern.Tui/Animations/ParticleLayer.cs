using Lantern.Tui.Rendering;

namespace Lantern.Tui.Animations;

public abstract class ParticleLayer : AnimationLayer
{
    private readonly List<Particle> _particles = [];

    protected abstract int CountIn(Size area);
    protected abstract Particle Create(Size area);
    protected virtual Particle CreateReplacement(Size area) => Create(area);

    public override void Advance(double seconds, Size area)
    {
        var count = CountIn(area);
        if (_particles.Count > count) _particles.RemoveRange(count, _particles.Count - count);
        while (_particles.Count < count) _particles.Add(Create(area));
        for (var i = 0; i < count; i++)
        {
            _particles[i].Move(seconds);
            if (_particles[i].IsGone(area)) _particles[i] = CreateReplacement(area);
        }
    }

    public override void Draw(IDrawSurface surface, double time)
    {
        foreach (var particle in _particles) particle.Draw(surface, time);
    }
}
