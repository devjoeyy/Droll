using Lantern.Tui.Eventing;
using Lantern.Tui.Formatting;
using Lantern.Tui.Rendering;
using Lantern.Tui.Styling;

namespace Lantern.Tui.Components;

public class Dialog : PopupBase
{
    private const int ButtonGap = 2;
    private readonly List<Button> _buttons = [];

    public Dialog(string title, string style = "") : base(style)
    {
        Title = title;
        PWidth = 60;
        PHeight = 80;
    }

    public string Title { get; set; }
    public string ButtonStyle { get; set; } = "";
    public override bool Modal => true;
    public Func<ConsoleKeyInfo, bool>? OnKey { get; set; }
    public override List<TuiComponent> VisibleChildren => [.. base.VisibleChildren, .. _buttons];

    // Every button closes the dialog before its command runs
    public void AddButton(string text, Action? command = null) => _buttons.Add(new Button("", ButtonStyle)
    {
        Text = $" {text} ",
        Command = () =>
        {
            Close();
            command?.Invoke();
        },
    });

    protected internal override Rect AreaIn(Rect screen)
    {
        var width = AutoWidth ? ContentWidthIn(screen) : PercentOf(screen.Width, PWidth);
        return screen.Align(width, ContentHeightIn(screen, width), HorizontalAlignment.Center, VerticalAlignment.Center);
    }

    private int ButtonsWidth => _buttons.Sum(b => Cells.Of(b.Text)) + ButtonGap * Math.Max(0, _buttons.Count - 1);
    private int ButtonRowsWithGap => _buttons.Count > 0 ? 2 : 0;
    public override int MeasureWidth(int available) => Math.Max(4 + Math.Max(Child?.MeasureWidth(available - 4) ?? 0, ButtonsWidth), Border.WidthOfTitle(Title));
    public override int MeasureHeight(int width) => 2 + (Child?.MeasureHeight(width - 4) ?? 0) + ButtonRowsWithGap;

    protected override void LayoutChildren(Rect area)
    {
        var inside = new Rect(area.X + 2, area.Y + 1, area.Width - 4, area.Height - 2);
        Child?.Layout(inside with { Height = inside.Height - ButtonRowsWithGap });

        var rightAligned = inside.X + inside.Width - ButtonsWidth;
        var x = rightAligned;
        foreach (var button in _buttons)
        {
            var width = Cells.Of(button.Text);
            button.Layout(new Rect(x, inside.Y + inside.Height - 1, width, 1));
            x += width + ButtonGap;
        }
    }

    public override void Draw(int deltaTicks, IDrawSurface surface) => Border.Draw(surface, Style, StateSpecifier, Title);

    public override void OnKeyPressed(KeyEvent keyEvent)
    {
        if (OnKey?.Invoke(keyEvent.Key) == true)
        {
            keyEvent.Handled = true;
            return;
        }
        base.OnKeyPressed(keyEvent);
        if (keyEvent.Handled || !_buttons.Exists(b => b.Focused)) return;
        if (keyEvent.Key.Key == ConsoleKey.LeftArrow) Tree?.FocusPrevious();
        else if (keyEvent.Key.Key == ConsoleKey.RightArrow) Tree?.FocusNext();
        else return;
        keyEvent.Handled = true;
    }
}
