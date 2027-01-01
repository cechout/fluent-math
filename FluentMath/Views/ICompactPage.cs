using Windows.Foundation;

namespace FluentMath.Views
{
    // a page that can be shown in compact mode
    // (MainWindow owns compact mode, the page brings its sizes)
    public interface ICompactPage
    {
        // in px
        Size CompactStartSize { get; } // the window in compact mode, until a size is saved for the page
        Size CompactMinSize { get; } // the least size of the page in compact mode, without the title bar and the resize border

        // lays the page out for compact mode, or back for the full window
        void SetCompactLayout(bool compact);
    }
}
