using System.Drawing;
using Clipber.Services;
using Xunit;

namespace Clipber.Tests;

public class PopupPlacementTests
{
    [Theory]
    [InlineData(1900, 1000, 0, 0, 1920, 1040, 1.0, 1424, 474)]
    [InlineData(2870, 1550, 0, 0, 2880, 1560, 1.5, 2136, 711)]
    [InlineData(-1915, 5, -1920, 0, 1920, 1040, 1.0, -1912, 8)]
    [InlineData(100, 100, 0, 0, 400, 300, 1.0, 8, 8)]
    public void Place_keeps_popup_inside_work_area(
        int cursorX, int cursorY, int left, int top, int width, int height, double scale, int x, int y)
        => Assert.Equal(new Point(x, y), PopupPlacement.Place(
            new Point(cursorX, cursorY), new Rectangle(left, top, width, height), scale, 480, 550));
}
