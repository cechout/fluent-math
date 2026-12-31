namespace FluentMath.Persistence.Models
{
    // the bounds of one window as saved to window-state.json:
    // in px, under a key that names the window
    // (while the window is maximized, the rect stays the one it returns to)
    public class WindowState
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public bool IsMaximized { get; set; }
    }
}
