namespace Droll.Shared.Tui;

public static class Theme
{
    public static readonly Color Background = Color.Parse("#0f1320");
    public static readonly Color Text = Color.Parse("#d8deee");
    public static readonly Color Dim = Color.Parse("#74809f");
    public static readonly Color Faint = Color.Parse("#55638a");
    public static readonly Color Accent = Color.Parse("#ffb454");
    public static readonly Color Cool = Color.Parse("#7cc7ff");
    public static readonly Color Good = Color.Parse("#86d993");
    public static readonly Color Bad = Color.Parse("#ff7a7a");
    public static readonly Color Selected = Color.Parse("#263252");
    public static readonly Color Hovered = Color.Mix(Background, Selected, 0.6);
    public static readonly Color Code = Color.Parse("#161b2d");
    public static readonly Color Gauge = Color.Mix(Background, Faint, 0.6);

    public static readonly string Words = $"""
        title:fg-{Accent} title:w-bold label:fg-{Dim} hint:fg-{Dim} detail:fg-{Faint} mark:fg-{Accent}
        info:fg-{Cool} ok:fg-{Good} warning:fg-{Accent} error:fg-{Bad}
        """;
    public static readonly string Brand = $"brand:fg-{Background} brand:bg-{Accent} brand:w-bold";
    public static readonly string Gauges = $"gauge:fg-{Accent} gauge:bg-{Gauge} gauge-full:fg-{Bad}";
    public static readonly string Banner = "left:fg-#ff6a3d right:fg-#ff9e5e light:fg-#ffe29a near:fg-#c9d6f5 middle:fg-#7f8db5 far:fg-#4a567a";
    public static readonly string Root = $"fg-{Text} bg-{Background} title:fg-{Accent} detail:fg-{Dim}";
    public static readonly string Border = $"border-rounded fg-border-{Faint} focus:fg-border-{Accent}";
    public static readonly string ActiveBorder = $"{Border} hover:fg-border-{Color.Mix(Faint, Text, 0.5)}";
    public static readonly string Dialog = $"{Words} border-rounded fg-border-{Accent} bg-{Code}";
    public static readonly string Button = $"bg-{Selected} hover:bg-{Color.Mix(Selected, Text, 0.15)} focus:bg-{Accent} focus:fg-{Background}";
    public static readonly string FlatButton = $"hover:bg-{Selected} focus:bg-{Accent} focus:fg-{Background}";
    public static readonly string Rows = $"""
        {Words}
        selected:bg-{Selected} inactive:bg-{Color.Mix(Background, Selected, 0.85)} hover:bg-{Hovered} header:fg-{Dim} empty:fg-{Dim}
        selected-label:fg-{Accent} arrows:fg-{Accent} help:fg-{Dim}
        """;
    public static readonly string Choices = $"{Rows} selected:fg-{Accent}";
    public static readonly string Tabs = $"fg-{Dim} hover:fg-{Text} hover:bg-{Hovered} active:fg-{Text} active:bg-{Selected} active:w-bold number:fg-{Faint} number:w-normal active-number:fg-{Accent}";
    public static readonly string Notice = $"fg-{Accent} error:fg-{Bad}";
    public static readonly string ScrollBar = $"bar:fg-{Gauge} thumb:fg-{Faint} thumb-hover:fg-{Accent}";
    public static readonly string Input = $"placeholder:fg-{Dim} placeholder:w-italic";
    public static readonly string Editor = $"bg-{Selected}";
    public static readonly string Menu = $"{Choices} inactive:bg-{Selected} bg-{Code}";
    public static readonly string Markdown = $"""
        heading:fg-{Accent} heading:w-bold subheading:fg-{Cool} subheading:w-bold bold:fg-#ffffff bold:w-bold strikethrough:fg-{Dim}
        code:fg-{Cool} code:bg-{Code} codeblock:bg-{Code} link:fg-{Cool} url:fg-{Dim} quote:fg-{Dim} marker:fg-{Accent} line:fg-{Faint}
        comment:fg-#64719a number:fg-#e0b3ff type:fg-{Cool} added:fg-{Good} removed:fg-{Bad}
        """;
}
