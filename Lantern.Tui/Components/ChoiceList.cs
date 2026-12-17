namespace Lantern.Tui.Components;

public class ChoiceList<T>(string id, string style, Func<IReadOnlyList<T>> source, Func<T, object> key, params Column<T>[] columns)
    : Table<T>(id, style, source, key, columns) where T : class
{
    protected override bool HasHeader => false;
    protected override int ItemNextTo(int item, int direction) => (item + direction + ItemCount) % ItemCount;
    protected override void OnItemClicked(int item, int clicks) => Enter(item);
}
