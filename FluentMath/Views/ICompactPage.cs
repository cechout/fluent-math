using Windows.Foundation;

namespace FluentMath.Views
{
    // a page compact mode can show
    // (MainWindow owns compact mode, the page brings its sizes)
    public interface ICompactPage
    {
        // in px; the size of the window in compact mode until the page has a saved one
        Size CompactStartSize { get; }

        // in px; the least size of the page in compact mode, without the title bar and the resize border
        Size CompactMinSize { get; }

        // lays the page out for compact mode, or back for the full window
        void SetCompactLayout(bool compact);
    }
}
