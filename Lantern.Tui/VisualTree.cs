using Lantern.Tui.Components;
using Lantern.Tui.Eventing;
using Lantern.Tui.Interaction;
using Lantern.Tui.Rendering;

namespace Lantern.Tui;

public class VisualTree
{
    private readonly List<PopupBase> _popups = [];
    private readonly FocusManager _focus;
    private readonly TextSelection _selection;
    private readonly MouseRouter _mouse;
    private readonly KeyRouter _keys;

    public VisualTree()
    {
        _focus = new FocusManager(this);
        _selection = new TextSelection(this);
        _mouse = new MouseRouter(this, _focus, _selection);
        _keys = new KeyRouter(this, _focus, _selection);
    }

    public TuiComponent? Root { get; set; }
    public IReadOnlyList<PopupBase> Popups => _popups;
    public int ScreenHeight { get; private set; }

    public void Show(PopupBase popup)
    {
        _popups.Remove(popup);
        _popups.Add(popup);
        popup.Tree = this;
    }

    internal void Close(PopupBase popup)
    {
        _popups.Remove(popup);
        popup.Tree = null;
        popup.OnClosed?.Invoke();
    }

    public void Handle(EventBase e)
    {
        if (e.Handled) return;
        if (e is MouseEvent mouseEvent) _mouse.Handle(mouseEvent);
        else if (e is KeyEvent keyEvent) _keys.Handle(keyEvent);
    }

    public void Update(int deltaTime)
    {
        ClosePopupsWithoutAnchor();
        _focus.Update();
        _selection.Update(deltaTime);
        _mouse.UpdateHovered();
        Visit(c => c.Update(deltaTime));
    }

    public void Layout(int width, int height)
    {
        ScreenHeight = height;
        var screen = new Rect(0, 0, width, height);
        Root?.Layout(screen.Align(Root.WidthIn(screen), Root.HeightIn(screen)));
        foreach (var popup in _popups) popup.Layout(popup.AreaIn(screen));
    }

    public void Draw(int deltaTicks, ScreenBuffer frame)
    {
        if (Root != null) new TreeRenderer(frame, deltaTicks).Draw(Root, _popups);
    }

    public TuiComponent? Focused => _focus.Focused;
    public bool Focus(TuiComponent component) => _focus.Focus(component);
    public void FocusFirst() => _focus.FocusFirst();
    public void FocusNext() => _focus.Move(1);
    public void FocusPrevious() => _focus.Move(-1);

    public void ForgetPointer() => _mouse.ForgetPointer();

    public Action<string>? OnCopied { get; set; }
    public string? SelectedText => _selection.Exists ? _selection.Text : Shown().Select(c => c.SelectedText).FirstOrDefault(t => t != null);

    public bool Copy()
    {
        var text = SelectedText;
        if (string.IsNullOrEmpty(text)) return false;
        Clipboard.SetText(text);
        _selection.Clear();
        OnCopied?.Invoke(text);
        return true;
    }

    public void Deselect()
    {
        _selection.Clear();
        foreach (var component in Shown()) component.Deselect();
    }

    public void Visit(Action<TuiComponent> action)
    {
        Root?.Visit(action);
        foreach (var popup in _popups.ToList()) popup.Visit(action);
    }

    public List<TuiComponent> Shown()
    {
        var shown = new List<TuiComponent>();
        Visit(c =>
        {
            if (c.IsShown) shown.Add(c);
        });
        return shown;
    }

    public List<TuiComponent> HitTest(int x, int y)
    {
        var path = new List<TuiComponent>();
        var component = _popups.FindLast(p => p.Modal || p.VisibleRect.Contains(x, y)) ?? Root;
        while (component != null && component.VisibleRect.Contains(x, y))
        {
            path.Insert(0, component);
            component = component.VisibleChildren.LastOrDefault(c => c.VisibleRect.Contains(x, y));
        }
        return path;
    }

    private void ClosePopupsWithoutAnchor()
    {
        foreach (var popup in _popups.OfType<Popup>().Where(p => !IsVisible(p.Anchor)).ToList()) popup.Close();
    }

    private bool IsVisible(TuiComponent component)
    {
        var found = false;
        Visit(c => found |= c == component);
        return found;
    }
}
