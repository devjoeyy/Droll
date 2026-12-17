using Lantern.Tui.Animations;

namespace Lantern.Tui.Tests;

public class AnimationTests
{
    private const int StepTicks = (int)(TimeSpan.TicksPerSecond / 10);

    private class Drop : Particle
    {
        public override void Move(double seconds) => Y += seconds * 10;
        public override void Draw(IDrawSurface surface, double time) => surface.DrawText((int)X, (int)Math.Round(Y), "o", "drop");
    }

    private class Rain : ParticleLayer
    {
        public int Count { get; set; } = 1;
        protected override int CountIn(Size area) => area.Height > 0 ? Count : 0;
        protected override Particle Create(Size area) => new Drop { X = 1 };
        protected override Particle CreateReplacement(Size area) => new Drop { X = 3 };
    }

    private static Terminal Show(int width, int height, params AnimationLayer[] layers) =>
        new Terminal(new Animation("", "art:fg-#000001 drop:fg-#000002 left:fg-#000000 right:fg-#000000 light:fg-#ffffff") { Layers = [.. layers] }, width, height).Draw();

    [Fact]
    public void Particles_move_and_are_replaced_when_they_leave()
    {
        var rain = new Rain();
        var terminal = Show(5, 3, rain);
        Assert.Equal("", terminal.Text);
        Assert.Equal("\n o", terminal.Draw(StepTicks).Text);
        Assert.Contains("38;2;0;0;2", terminal[1, 1].Style);
        Assert.Equal("\n\n o", terminal.Draw(StepTicks).Text);
        Assert.Equal("   o", terminal.Draw(StepTicks).Text);
        rain.Count = 0;
        Assert.Equal("", terminal.Draw(StepTicks).Text);
    }

    [Fact]
    public void Animations_only_move_once_per_interval()
    {
        var terminal = Show(5, 9, new Rain());
        Assert.Equal("", terminal.Draw(StepTicks / 2).Text);
        Assert.Equal("\n o", terminal.Draw(StepTicks / 2).Text);
        Assert.Equal("\n o", terminal.Draw(StepTicks / 2).Text);
        Assert.Equal("\n\n\n\n\n\n o", terminal.Draw(StepTicks * 100).Text);
    }

    [Fact]
    public void Art_is_centered_and_shows_what_is_behind_its_spaces()
    {
        var behind = new DrawingLayer((surface, _) => surface.DrawText(0, 1, "......."));
        var terminal = Show(7, 3, behind, new ArtLayer("# #", "🎄#") { Top = 1 });
        Assert.Equal("\n..#.#..\n  🎄#", terminal.Text);
        Assert.Contains("38;2;0;0;1", terminal[2, 1].Style);
    }

    [Fact]
    public void Light_moves_over_shining_art()
    {
        var terminal = Show(4, 1, new ShiningArtLayer("####"));
        var before = terminal[0, 0].Style;
        Assert.Equal("####", terminal.Text);
        Assert.Equal(before, terminal[1, 0].Style);
        Assert.NotEqual(before, terminal[2, 0].Style);
        Assert.NotEqual(before, terminal.Draw(StepTicks)[0, 0].Style);
    }

    [Fact]
    public void Drawings_get_the_seconds_since_the_start()
    {
        var terminal = Show(5, 1, new DrawingLayer((surface, time) => surface.DrawText(0, 0, $"{time * 10:0}")));
        Assert.Equal("0", terminal.Text);
        Assert.Equal("1", terminal.Draw(StepTicks).Text);
        Assert.Equal("3", terminal.Draw(StepTicks * 2).Text);
    }

    [Fact]
    public void Animations_are_as_high_as_their_rows()
    {
        var animation = new Animation { AutoHeight = true, Rows = 2 };
        new Terminal(new StackPanel { VisibleChildren = { animation, new Label() } }, 10, 5).Draw();
        Assert.Equal(new Rect(0, 0, 10, 2), animation.ActualRect);
    }
}
