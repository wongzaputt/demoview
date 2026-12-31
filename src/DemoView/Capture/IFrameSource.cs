namespace DemoView.Capture;

// Where the picture of the main screen comes from. Used on the view thread.
public interface IFrameSource : IDisposable
{
    // Puts the newest frame in the Gpu's picture. False = nothing new.
    bool Update();
}
