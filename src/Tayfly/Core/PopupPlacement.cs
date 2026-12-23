namespace Tayfly.Core;

/// <summary>Rectangle in physical screen pixels.</summary>
public readonly record struct RectPx(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool Contains(int x, int y, int slack = 0) =>
        x >= Left - slack && x < Right + slack && y >= Top - slack && y < Bottom + slack;
}

public static class PopupPlacement
{
    /// <summary>Puts the popup above and to the right of the anchor, moving it when it would leave the screen.</summary>
    public static (int X, int Y) Place(RectPx anchor, int width, int height, RectPx screen)
    {
        const int gap = 10, edge = 5;

        int x;
        if (anchor.Right + gap + width + edge < screen.Right) x = anchor.Right + gap;
        else if (anchor.Left - gap - width - edge > screen.Left) x = anchor.Left - gap - width;
        else if (anchor.Left + gap + width + edge < screen.Right) x = anchor.Left;
        else x = screen.Left + edge;

        int y;
        if (anchor.Top - gap - height - edge > screen.Top) y = anchor.Top - gap - height;
        else if (anchor.Bottom + gap + height + edge < screen.Bottom) y = anchor.Bottom + gap;
        else y = screen.Top + edge;

        return (x, y);
    }
}
