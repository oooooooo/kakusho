using System;
using Kakusho;

namespace Kakusho.Tests;

public class ArrowStableBoundsTests
{
    private const double Thickness = 8;
    private const double HeadLength = 19.2;
    private const double HeadWidth = 28.8;
    private const double Padding = (Thickness > HeadWidth ? Thickness : HeadWidth) / 2 + 2;

    [Theory]
    [InlineData(0, 0, 100, 40)]
    [InlineData(0, 0, 10, 0)]
    [InlineData(50, 50, 20, 5)]
    public void ContainsEveryComputedPoint(double startX, double startY, double endX, double endY)
    {
        var points = ArrowGeometry.Compute(startX, startY, endX, endY, Thickness, HeadLength, HeadWidth);
        var (x, y, width, height) = ArrowGeometry.StableBounds(startX, startY, endX, endY, Padding);

        foreach (var p in points)
        {
            Assert.InRange(p.X, x, x + width);
            Assert.InRange(p.Y, y, y + height);
        }
    }

    [Fact]
    public void OriginDoesNotJumpAsTheArrowShortensPastTheHeadLength()
    {
        // Regression test: computing the origin from the *tight* bounding box of
        // Compute()'s points (the old approach) flips which point is the extreme as
        // an arrow shrinks below the head's own size, causing a discontinuous jump
        // in the container's position mid-resize. StableBounds must vary smoothly
        // with the endpoint instead, since it's derived only from start/end.
        double previousX = double.NaN;
        for (double length = 5; length <= 40; length += 0.5)
        {
            var (x, _, _, _) = ArrowGeometry.StableBounds(0, 0, length, 0, Padding);
            if (!double.IsNaN(previousX))
            {
                Assert.True(
                    Math.Abs(x - previousX) <= 0.51,
                    $"origin X jumped by {Math.Abs(x - previousX)} at length {length}");
            }

            previousX = x;
        }
    }

    [Fact]
    public void OriginTracksWhicheverEndpointIsFurthestOnEachAxis()
    {
        var (x, y, width, height) = ArrowGeometry.StableBounds(100, 100, 20, 130, Padding);

        Assert.Equal(20 - Padding, x, precision: 6);
        Assert.Equal(100 - Padding, y, precision: 6);
        Assert.Equal(80 + (Padding * 2), width, precision: 6);
        Assert.Equal(30 + (Padding * 2), height, precision: 6);
    }
}
