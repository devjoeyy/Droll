using Lantern.Tui.Components;

namespace Lantern.Tui.Interaction;

internal class FocusManager(VisualTree tree)
{
    private const int RememberedCount = 16;
    private readonly List<TuiComponent> _focusedBefore = [];
    private bool _neverWithoutFocus;

    public TuiComponent? Focused { get; private set; }

    public TuiComponent? ActivePopupOrRoot => tree.Popups.LastOrDefault(p => p.Modal || Focusable(p).Count > 0) ?? tree.Root;

    public bool Focus(TuiComponent component)
    {
        if (!Focusable(ActivePopupOrRoot).Contains(component)) return false;
        SetFocus(component);
        return true;
    }

    public void FocusFirst()
    {
        _neverWithoutFocus = true;
        Update();
    }

    public void Move(int direction)
    {
        var focusable = Focusable(ActivePopupOrRoot);
        if (focusable.Count == 0) return;
        var current = focusable.FindIndex(c => c.Focused);
        var nothingFocused = current < 0;
        if (nothingFocused) current = direction > 0 ? -1 : 0;
        Focus(focusable[(current + direction + focusable.Count) % focusable.Count]);
    }

    public void Update()
    {
        if (!_neverWithoutFocus) return;
        var path = Focused != null ? PathTo(Focused) : null;
        if (path != null && Focused!.CanFocus && !Focused.MouseOnly) return;
        var focusable = Focusable(ActivePopupOrRoot);
        var inside = path != null ? focusable.Find(c => PathTo(c)!.Contains(Focused!)) : null;
        SetFocus(inside ?? _focusedBefore.LastOrDefault(focusable.Contains) ?? focusable.FirstOrDefault());
    }

    public List<TuiComponent>? PathTo(TuiComponent component)
    {
        List<TuiComponent>? Search(TuiComponent at)
        {
            if (at == component) return [at];
            foreach (var child in at.VisibleChildren)
            {
                var path = Search(child);
                if (path == null) continue;
                path.Insert(0, at);
                return path;
            }
            return null;
        }
        var active = ActivePopupOrRoot;
        return active != null ? Search(active) : null;
    }

    private void SetFocus(TuiComponent? component)
    {
        if (component == Focused) return;
        _neverWithoutFocus = true;
        if (Focused != null)
        {
            Focused.Focused = false;
            _focusedBefore.Remove(Focused);
            _focusedBefore.Add(Focused);
            if (_focusedBefore.Count > RememberedCount) _focusedBefore.RemoveAt(0);
        }
        Focused = component;
        if (component != null) component.Focused = true;
    }

    private static List<TuiComponent> Focusable(TuiComponent? component)
    {
        if (component == null || component.Disabled) return [];
        var focusable = component.VisibleChildren.SelectMany(Focusable).ToList();
        if (component.CanFocus && !component.MouseOnly) focusable.Insert(0, component);
        return focusable;
    }
}
