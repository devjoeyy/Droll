using System.Globalization;

namespace Lantern.Tui.Components;

public record FormField(string Label, string Help, Func<string> Display)
{
    public Func<string>? Edit { get; init; }
    public Action<string>? Save { get; init; }
    public Action<int>? Step { get; init; }

    public static FormField Text(string label, string help, Func<string> get, Action<string> set, string empty = "not set", bool secret = false)
    {
        string Show()
        {
            var value = get();
            if (string.IsNullOrEmpty(value)) return empty;
            return secret ? new string('•', 12) : value;
        }
        return new(label, help, Show) { Edit = secret ? () => "" : get, Save = set };
    }

    public static FormField Toggle(string label, string help, Func<bool> get, Action<bool> set, string on = "on", string off = "off") =>
        new(label, help, () => get() ? on : off) { Step = _ => set(!get()) };

    public static FormField Number(string label, string help, Func<double> get, Action<double> set, double minimum, double maximum, double step, Func<double, string>? format = null) =>
        new(label, help, () => format?.Invoke(get()) ?? get().ToString("0.##", CultureInfo.InvariantCulture))
        {
            Edit = () => get().ToString("0.##", CultureInfo.InvariantCulture),
            Save = text =>
            {
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || value < minimum || value > maximum)
                    throw new FieldException(string.Create(CultureInfo.InvariantCulture, $"{label} must be a number from {minimum} to {maximum}"));
                set(step % 1 == 0 ? Math.Round(value) : value);
            },
            Step = direction => set(Math.Round(Math.Clamp(get() + direction * step, minimum, maximum), 2)),
        };
}
