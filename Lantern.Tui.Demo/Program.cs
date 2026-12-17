using Lantern.Tui;
using Lantern.Tui.Animations;
using Lantern.Tui.Components;
using Lantern.Tui.Eventing;
using Lantern.Tui.Rendering;
using Lantern.Tui.Styling;

const string InputStyle = "hover:bg-#303050 focus:fg-cyan focus:w-bold disabled:fg-gray disabled:w-dim";
const string StatusStyle = "bg-#202840";
const string RowStyle = "header:fg-gray selected:bg-#005f87 inactive:bg-#303050 hover:bg-#303050 label:fg-gray selected-label:fg-white arrows:fg-yellow help:fg-gray";
const string SampleText = """
    # Markdown
    Text with **bold**, *italic*, ~~gone~~ and `code`, and a [link](https://example.com).

    - lists
      1. inside of lists
    - [x] and things that are done

    > Quotes stand out a little.

    | Language | Width |
    | --- | --- |
    | 日本語 | two cells for each character |
    | emoji 🎄 | two as well |

    ```csharp
    // code is highlighted
    public int Answer(string question) => question.Length > 0 ? 42 : throw new ArgumentException("Ask something");
    ```

    ## Text that is still arriving
    Unfinished Markdown is fine: call `Append` for every piece. It is only formatted again when something changed.
    """;

var app = new TuiApp();
app.UseAnsiRendering();

var status = new Label("status", StatusStyle) { Text = " Ready", AutoHeight = true };
var input = new TextBox("input", "placeholder:fg-gray placeholder:w-italic") { Placeholder = "Edit me" };
input.OnSubmitted = text =>
{
    Say($"TextBox submitted: {text}");
    input.Text = "";
};
var spinner = new Spinner("spinner", "fg-yellow") { Text = "Idle", Spinning = false };
var workButton = new Button("work", InputStyle) { AutoHeight = true, Text = "< Start background work >" };
workButton.Command = StartWork;
var lockedButton = new Button("locked", InputStyle) { AutoHeight = true, Text = "< Locked button >", Disabled = true, Command = () => Say("The locked button was pressed") };

var menuButton = new Button("menu", InputStyle) { AutoHeight = true, AutoWidth = true, Text = "< Open a menu >" };
var menu = new Popup(menuButton, "bg-#202840") { AutoWidth = true };
menu.Child = new OptionsList("drinks", "hover:bg-#303050 selected:bg-#005f87") { Options = [" Tea ", " Coffee ", " Hot chocolate with marshmallows "], SelectedIndex = 0, OnSubmitted = Order };
menuButton.Command = () =>
{
    if (menu.IsOpen) menu.Close();
    else app.VisualTree.Show(menu);
};

var widgetsPage = new DockPanel
{
    Left = Panel("OptionsList", width: 35, child: new OptionsList("options", "hover:bg-#303050 selected:bg-#005f87 selected:w-bold")
    {
        Options = [.. Enumerable.Range(1, 40).Select(i => OptionsList.Option.Create($"Option {i}", i))],
        SelectedIndex = 0,
        OnSelectionChanged = option => Say($"OptionsList selection: {option?.Text}"),
        OnSubmitted = option => Say($"OptionsList submitted: {option.Text} (value {option.As(0)})"),
    }),
    Fill = new DockPanel
    {
        Top = Panel("TextBox", height: 25, child: input),
        Bottom = Panel("Spinner", height: 20, child: spinner),
        Fill = new DockPanel
        {
            Top = Panel("Checkbox", height: 40, child: new StackPanel
            {
                VisibleChildren =
                {
                    new Checkbox("unlock", InputStyle)
                    {
                        AutoHeight = true,
                        Text = "Unlock the button",
                        OnToggled = isChecked =>
                        {
                            lockedButton.Disabled = !isChecked;
                            Say($"The button is {(isChecked ? "unlocked" : "locked")}");
                        },
                    },
                    new Checkbox("bold", InputStyle)
                    {
                        AutoHeight = true,
                        Text = "Bold status bar",
                        OnToggled = isChecked => status.Style = DrawStyle.Parse(isChecked ? $"{StatusStyle} w-bold" : StatusStyle),
                    },
                },
            }),
            Fill = Panel("Button", new StackPanel
            {
                VisibleChildren =
                {
                    workButton,
                    lockedButton,
                    new Button("read", InputStyle) { AutoHeight = true, Text = "< Read the text box >", Command = () => Say($"The text box contains: {input.Text}") },
                    new Button("dialog", InputStyle) { AutoHeight = true, Text = "< Open a dialog >", Command = OpenDialog },
                    menuButton,
                },
            }),
        },
    },
};

var stylesPage = new DockPanel
{
    Right = new DockPanel
    {
        PWidth = 34,
        Top = Panel("Spinners", height: 52, child: Stack(Enum.GetNames<SpinnerStyle>()
            .Select(name => $"spinner-{name.ToLower()}")
            .Select(style => new Spinner(style, $"fg-yellow {style}") { Text = style }))),
        Fill = Panel("Checkboxes", Stack(Enum.GetNames<CheckboxStyle>()
            .Select(name => $"checkbox-{name.ToLower()}")
            .Select(style => new Checkbox(style, $"{InputStyle} {style}") { Text = style, IsChecked = true }))),
    },
    Fill = new StackPanel
    {
        VisibleChildren =
        {
            new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VisibleChildren =
                {
                    Sample("border-single", "halign-content-left valign-content-top", "w-bold"),
                    Sample("border-double", "halign-content-right valign-content-top", "w-italic"),
                },
            },
            new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VisibleChildren =
                {
                    Sample("border-rounded", "halign-content-left valign-content-bottom", "w-underline"),
                    Sample("border-ascii", "halign-content-center valign-content-center", "w-inverse"),
                },
            },
        },
    },
};

var markdownPage = Panel("Markdown in a ScrollPanel", new ScrollPanel("scroll", "bar:fg-gray thumb:fg-cyan thumb-hover:fg-yellow")
{
    VisibleChildren = { new Markdown("text") { Text = SampleText } },
});

var (volume, loud, name) = (40.0, false, "Lantern");
Planet[] planets = [new("Mercury", 0.4, 0), new("Venus", 0.7, 0), new("Earth", 1, 1), new("Mars", 1.5, 2), new("Jupiter", 5.2, 97), new("Saturn", 9.6, 274)];
FormField[] fields =
[
    FormField.Text("Name", "Enter edits it, and Enter again saves.", () => name, value => name = value),
    FormField.Number("Volume", "The arrow keys change it, or type a number from 0 to 100.", () => volume, value => volume = value, 0, 100, 5),
    FormField.Toggle("Loud", "Space changes it.", () => loud, value => loud = value),
];
var dataPage = new DockPanel
{
    Fill = Panel("Table", new Table<Planet>("planets", RowStyle, () => planets, p => p.Name,
        new("Planet", 0, p => p.Name), new("Distance", 10, p => $"{p.Distance:0.0} AU", Right: true), new("Moons", 6, p => $"{p.Moons}", Right: true))
    {
        OnEnter = planet => Say($"Table: {planet.Name}"),
    }),
    Right = Panel("Form", width: 45, child: new Form("form", RowStyle, () => fields, Say)),
};

string[] logo =
[
    "██╗      █████╗ ███╗   ██╗████████╗███████╗██████╗ ███╗   ██╗",
    "██║     ██╔══██╗████╗  ██║╚══██╔══╝██╔════╝██╔══██╗████╗  ██║",
    "██║     ███████║██╔██╗ ██║   ██║   █████╗  ██████╔╝██╔██╗ ██║",
    "██║     ██╔══██║██║╚██╗██║   ██║   ██╔══╝  ██╔══██╗██║╚██╗██║",
    "███████╗██║  ██║██║ ╚████║   ██║   ███████╗██║  ██║██║ ╚████║",
    "╚══════╝╚═╝  ╚═╝╚═╝  ╚═══╝   ╚═╝   ╚══════╝╚═╝  ╚═╝╚═╝  ╚═══╝",
];
var animationPage = Panel("Animation", new Animation("night", "left:fg-#ff6a3d right:fg-#ff9e5e light:fg-#ffe29a firefly:fg-#d7ff5f water:fg-#005f87")
{
    Layers = { new DrawingLayer(DrawWater), new Fireflies(), new ShiningArtLayer(logo) { Top = 2 } },
});

var pages = new SwitchPanel("pages") { Children = { widgetsPage, stylesPage, markdownPage, dataPage, animationPage } };

var pointer = new Canvas(surface => surface.DrawText(0, 0, app.MouseActive ? " The mouse works here: click, scroll, drag, and select text to copy it with Ctrl+C" : " This terminal does not report the mouse", Color.Parse("gray"))) { AutoHeight = true };

var tabs = new TabBar("tabs", "bg-#005f87 hover:bg-#0087af active:bg-#00afd7 active:fg-black active:w-bold", "Widgets", "Styles", "Markdown", "Table and form", "Animation") { ShowNumbers = true, AutoHeight = true };
tabs.OnSelected = page => pages.Switch(pages.Children[page].Id);

app.OnCopied = text => Say($"Copied {text.Length} characters");
app.VisualTree.Root = new DemoRoot(app, tabs)
{
    Top = tabs,
    Bottom = new StackPanel
    {
        AutoHeight = true,
        VisibleChildren = { status, new Label("help", "fg-gray") { Text = " 1-5 or F1-F5: page  Tab: next  Enter/Space: activate  Alt+Enter: new line  Esc: quit", AutoHeight = true }, pointer },
    },
    Fill = pages,
};

await app.Run("Lantern.Tui demo");

void Say(string text) => status.Text = " " + text;

void Order(OptionsList.Option option)
{
    menu.Close();
    Say($"One {option.Text.Trim()}, please");
}

void OpenDialog()
{
    var dialog = new Dialog("Dialog", "border-rounded fg-border-cyan bg-#202840")
    {
        Child = new Label { Text = "Dialogs are as high as their text. Does this one look good?" },
        ButtonStyle = "bg-#303050 hover:bg-#005f87 focus:bg-#00afd7 focus:fg-black",
    };
    dialog.AddButton("Yes", () => Say("Thank you"));
    dialog.AddButton("No", () => Say("Then change its style"));
    app.VisualTree.Show(dialog);
}

static void DrawWater(IDrawSurface surface, double time)
{
    const string Heights = "▁▂▃▄▅▆▇";
    for (var x = 0; x < surface.Width; x++)
    {
        var wave = (Math.Sin(x * 0.25 + time) + Math.Sin(x * 0.11 - time * 0.6) + 2) / 4;
        var height = (int)Math.Round(wave * (Heights.Length - 1));
        surface.DrawText(x, surface.Height - 1, Heights[height].ToString(), "water");
    }
}

void StartWork()
{
    Say("Background work started");
    workButton.Disabled = true;
    spinner.Spinning = true;
    app.Workers.Enqueue(token =>
    {
        for (var percent = 0; percent < 100 && !token.IsCancellationRequested; percent += 2)
        {
            var text = $"Working... {percent}%";
            app.Post(() => spinner.Text = text);
            token.WaitHandle.WaitOne(60);
        }
        app.Post(() =>
        {
            spinner.Text = "Done";
            spinner.Spinning = false;
            workButton.Disabled = false;
        });
    });
}

static StackPanel Stack(IEnumerable<TuiComponent> items)
{
    var stack = new StackPanel();
    stack.VisibleChildren.AddRange(items);
    return stack;
}

static BorderPanel Panel(string title, TuiComponent child, int width = 100, int height = 100) =>
    new()
    {
        Style = DrawStyle.Parse("border-rounded fg-border-gray hover:fg-border-white focus:fg-border-cyan"),
        Title = title,
        Child = child,
        PWidth = width,
        PHeight = height,
    };

static BorderPanel Sample(string border, string alignment, string weight) =>
    new()
    {
        Style = DrawStyle.Parse($"{border} fg-border-yellow {alignment}"),
        Title = border,
        Child = new Label(weight, $"bg-#303050 {weight}") { Text = weight, PWidth = 50, PHeight = 50 },
    };

class DemoRoot(TuiApp app, TabBar tabs) : DockPanel
{
    public override void OnKeyPressed(KeyEvent keyEvent)
    {
        if (keyEvent.Key.Key == ConsoleKey.Escape) app.Quit();
        else if (!tabs.TrySelect(keyEvent.Key)) return;
        keyEvent.Handled = true;
    }
}

record Planet(string Name, double Distance, int Moons);

class Fireflies : ParticleLayer
{
    protected override int CountIn(Size area) => area.Width * area.Height / 60;
    protected override Particle Create(Size area) => new Firefly { X = Random.Shared.NextDouble() * area.Width, Y = Random.Shared.NextDouble() * area.Height };
}

class Firefly : Particle
{
    private readonly double _direction = Random.Shared.NextDouble() * Math.Tau;
    private double _secondsLeft = 1 + Random.Shared.NextDouble() * 4;

    public override void Move(double seconds)
    {
        X += Math.Cos(_direction) * 2 * seconds;
        Y += Math.Sin(_direction) * seconds;
        _secondsLeft -= seconds;
    }

    public override bool IsGone(Size area) => _secondsLeft <= 0 || base.IsGone(area);

    public override void Draw(IDrawSurface surface, double time) => surface.DrawText((int)X, (int)Y, _secondsLeft < 1 ? "·" : "•", "firefly");
}
