namespace Droll.Client.Tui;

public record PickerItem(string Label, string Detail, Action Pick);

public class Picker : Dialog
{
    public Picker(string title, List<PickerItem> items, int selected) : base(title, Theme.Dialog)
    {
        PWidth = 80;
        PHeight = 60;
        var list = new ChoiceList<PickerItem>("picker", Theme.Choices, () => items, i => i, new("", 0, i => i.Label), new("", Column<PickerItem>.Fit, i => i.Detail, _ => "hint"))
        {
            OnEnter = item =>
            {
                Close();
                item.Pick();
            },
        };
        list.SelectKey(items[selected]);
        Child = list;
    }
}
