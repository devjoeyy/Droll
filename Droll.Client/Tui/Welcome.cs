namespace Droll.Client.Tui;

public class Welcome(Func<List<Fact>> facts, Action<string> onExample) : TuiComponent
{
    private const int BannerHeight = 8;
    private readonly Banner _banner = new(() => true);
    private readonly Facts _facts = new(9, facts);
    private readonly Button[] _examples = [.. new[] { "Explain how this project is organized", "Find out why the tests fail and fix it", "Add a --verbose option and document it" }
        .Select(text => new Button("", $"fg-{Theme.Dim} w-italic hover:fg-{Theme.Accent} hover:bg-{Theme.Hovered}") { Text = $"❯ {text}", MouseOnly = true, Command = () => onExample(text) })];

    public override List<TuiComponent> VisibleChildren => [_banner, _facts, .. _examples];

    protected override void LayoutChildren(Rect area)
    {
        var width = Math.Min(76, area.Width - 4);
        var x = area.X + (area.Width - width) / 2;
        var rows = _facts.MeasureHeight(width);
        var y = area.Y + 1;
        var space = area.Height - BannerHeight - rows - 6;
        if (space >= 0)
        {
            var bannerHeight = BannerHeight + space / 3;
            _banner.Layout(area with { Height = bannerHeight });
            y += bannerHeight;
        }
        _facts.Layout(new Rect(x, y, width, rows));
        y += rows + 1;
        foreach (var example in _examples) example.Layout(new Rect(x, y++, Cells.Of(example.Text), 1));
    }
}
