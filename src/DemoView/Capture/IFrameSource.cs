namespace DemoView.Capture;

// Where the picture comes from: the main screen or one window. Used on the view thread.
public interface IFrameSource : IDisposable
{
    // Puts the newest frame in the Gpu's picture. False = nothing new.
    bool Update();

    // The place on the screen that the picture shows, for the mouse.
    Rectangle Area { get; }

    // Whether the mouse, at this place of the screen, is on what is shown.
    bool Under(int x, int y) => Area.Contains(x, y);
}
