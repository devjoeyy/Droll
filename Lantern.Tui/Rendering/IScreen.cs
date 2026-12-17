namespace Lantern.Tui.Rendering;

public interface IScreen
{
    void BeginSession(string title);
    void EndSession();

    // Returns an empty buffer to draw into, which EndFrame shows
    ScreenBuffer BeginFrame(int width, int height);
    void EndFrame();
}
