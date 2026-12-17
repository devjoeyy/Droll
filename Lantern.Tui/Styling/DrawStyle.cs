using Lantern.Tui.Extensions;

namespace Lantern.Tui.Styling;

public class DrawStyle
{
    private Dictionary<string, object?> _styleValues = [];
    private readonly Dictionary<string, TextStyle> _texts = [];

    public Ty Get<Ty>(string specifier, string key, Ty defaultValue)
    {
        if (TryGet<Ty>(specifier, key, out var value)) return value;
        return TryGet<Ty>("", key, out var fallback) ? fallback : defaultValue;
    }

    private bool TryGet<Ty>(string specifier, string key, out Ty value)
    {
        foreach (var part in specifier.AsSpan().Split(' '))
        {
            if (!_styleValues.TryGetValue($"{specifier.AsSpan(part)}:{key}", out var raw) || raw is not Ty found) continue;
            value = found;
            return true;
        }
        value = default!;
        return false;
    }

    public TextStyle GetText(string specifier, TextStyle fallback = default)
    {
        if (!_texts.TryGetValue(specifier, out var text))
        {
            Ty? Value<Ty>(string key) where Ty : struct => TryGet<Ty>(specifier, key, out var value) ? value : null;
            _texts[specifier] = text = new TextStyle(Value<Color>("fg"), Value<Color>("bg"), Value<TextWeight>("w"));
        }
        return text.Or(fallback);
    }

    public void Set<Ty>(string specifier, string key, Ty value)
    {
        _styleValues[$"{specifier}:{key}"] = value;
        _texts.Clear();
    }

    public void SetOrCombine<Ty>(string specifier, string key, Func<Ty> set, Func<Ty, Ty> combine)
    {
        if (_styleValues.TryGetValue($"{specifier}:{key}", out var existing) && existing is Ty tyVal)
        {
            Set(specifier, key, combine(tyVal));
            return;
        }
        Set(specifier, key, set());
    }

    public static DrawStyle Parse(string s)
    {
        var styleClasses = s.Split(' ', '\r', '\n', '\t');
        var style = new DrawStyle();
        foreach (var c in styleClasses) ParseStyleClass(style, c);
        return style;
    }

    private static void ParseStyleClass(DrawStyle style, string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return;
        var (specifier, sClass) = s.Contains(':') ? s.SplitOnFirst(':') : ("", s);
        if (sClass == "border") style.Set(specifier, "border", BorderStyle.Single);
        else if (sClass == "bg-fill") style.Set(specifier, "bg-fill", true);
        else if (sClass == "bg-nofill") style.Set(specifier, "bg-fill", false);
        var (head, tail) = sClass.SplitOnLast('-');
        ParseValueStyle(style, specifier, head, tail);
    }
    private static string[] SupportedColorKeys = ["fg", "bg", "fg-border", "bg-border"];
    private static void ParseValueStyle(DrawStyle style, string specifier, string key, string value)
    {
        if (SupportedColorKeys.Contains(key) && Color.TryParse(value, out var color)) style.Set(specifier, key, color);
        else if (key == "pd" && int.TryParse(value, out var padding)) style.Set(specifier, "pd", new Padding(padding));
        else if (key == "px" && int.TryParse(value, out var px)) style.SetOrCombine(specifier, "pd", () => new Padding(px, 0), pd => pd.Px(px));
        else if (key == "py" && int.TryParse(value, out var py)) style.SetOrCombine(specifier, "pd", () => new Padding(0, py), pd => pd.Py(py));
        else if (key == "pt" && int.TryParse(value, out var pt)) style.SetOrCombine(specifier, "pd", () => new Padding(0, 0, pt, 0), pd => { pd.Top = pt; return pd; });
        else if (key == "pb" && int.TryParse(value, out var pb)) style.SetOrCombine(specifier, "pd", () => new Padding(0, 0, 0, pb), pd => { pd.Bottom = pb; return pd; });
        else if (key == "pl" && int.TryParse(value, out var pl)) style.SetOrCombine(specifier, "pd", () => new Padding(pl, 0, 0, 0), pd => { pd.Left = pl; return pd; });
        else if (key == "pr" && int.TryParse(value, out var pr)) style.SetOrCombine(specifier, "pd", () => new Padding(0, pr, 0, 0), pd => { pd.Right = pr; return pd; });
        else if (key == "pd-content" && int.TryParse(value, out var content_padding)) style.Set(specifier, "pd-content", new Padding(content_padding));
        else if (key == "px-content" && int.TryParse(value, out var content_px)) style.SetOrCombine(specifier, "pd-content", () => new Padding(content_px, 0), pd => pd.Px(content_px));
        else if (key == "py-content" && int.TryParse(value, out var content_py)) style.SetOrCombine(specifier, "pd-content", () => new Padding(0, content_py), pd => pd.Py(content_py));
        else if (key == "pt-content" && int.TryParse(value, out var content_pt)) style.SetOrCombine(specifier, "pd-content", () => new Padding(0, 0, content_pt, 0), pd => { pd.Top = content_pt; return pd; });
        else if (key == "pb-content" && int.TryParse(value, out var content_pb)) style.SetOrCombine(specifier, "pd-content", () => new Padding(0, 0, 0, content_pb), pd => { pd.Bottom = content_pb; return pd; });
        else if (key == "pl-content" && int.TryParse(value, out var content_pl)) style.SetOrCombine(specifier, "pd-content", () => new Padding(content_pl, 0, 0, 0), pd => { pd.Left = content_pl; return pd; });
        else if (key == "pr-content" && int.TryParse(value, out var content_pr)) style.SetOrCombine(specifier,  "pd-content", () => new Padding(0, content_pr, 0, 0), pd => { pd.Right = content_pr; return pd; });
        else if (key == "halign-content" && Enum.TryParse<HorizontalAlignment>(value, true, out var hAlign)) style.Set(specifier, key, hAlign);
        else if (key == "valign-content" && Enum.TryParse<VerticalAlignment>(value, true, out var vAlign)) style.Set(specifier, key, vAlign);
        else if (key == "w" && Enum.TryParse<TextWeight>(value, true, out var w)) style.SetOrCombine(specifier, key, () => w, weight => weight | w);
        else if (key == "border" && Enum.TryParse<BorderStyle>(value, true, out var border)) style.Set(specifier, key, border);
        else if (key == "spinner" && Enum.TryParse<SpinnerStyle>(value, true, out var spinner)) style.Set(specifier, key, spinner);
        else if (key == "checkbox" && Enum.TryParse<CheckboxStyle>(value, true, out var checkbox)) style.Set(specifier, key, checkbox);
    }
}
