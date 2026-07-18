using Wketch;

namespace Wketch.Tests;

public class ArrowGeometryTests
{
    [Theory]
    [InlineData(0, 0, 100, 0)]
    [InlineData(0, 0, 0, 100)]
    [InlineData(10, 10, 110, 60)]
    [InlineData(50, 50, 20, 5)]
    public void TipLandsExactlyOnTheDraggedEndpoint(double startX, double startY, double endX, double endY)
    {
        var points = ArrowGeometry.Compute(startX, startY, endX, endY, thickness: 8, headLength: 19.2, headWidth: 28.8);
        var tip = points[ArrowGeometry.TipIndex];

        Assert.Equal(endX, tip.X, precision: 6);
        Assert.Equal(endY, tip.Y, precision: 6);
    }

    [Fact]
    public void DegenerateZeroLengthDragDoesNotThrow()
    {
        var points = ArrowGeometry.Compute(5, 5, 5, 5, thickness: 8, headLength: 19.2, headWidth: 28.8);

        Assert.Equal(5, points[ArrowGeometry.TipIndex].X, precision: 6);
        Assert.Equal(5, points[ArrowGeometry.TipIndex].Y, precision: 6);
    }

    [Fact]
    public void BoundingBoxTightlyWrapsAllPoints()
    {
        var points = ArrowGeometry.Compute(0, 0, 100, 40, thickness: 8, headLength: 19.2, headWidth: 28.8);
        var (minX, minY, maxX, maxY) = ArrowGeometry.BoundingBox(points);

        foreach (var p in points)
        {
            Assert.InRange(p.X, minX, maxX);
            Assert.InRange(p.Y, minY, maxY);
        }

        // At least one point must touch each edge of the box (it's the *tight* box).
        Assert.Contains(points, p => p.X == minX);
        Assert.Contains(points, p => p.X == maxX);
        Assert.Contains(points, p => p.Y == minY);
        Assert.Contains(points, p => p.Y == maxY);
    }
}
