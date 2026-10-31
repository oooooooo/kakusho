using System;
using Kakusho;

namespace Kakusho.Tests;

public class ArrowGeometryTests
{
    private const double Thickness = 8;
    private const double HeadLength = 19.2;
    private const double HeadWidth = 28.8;

    [Theory]
    [InlineData(0, 0, 50, 0)]
    [InlineData(0, 0, 500, 0)]
    [InlineData(0, 0, 100, 100)]
    [InlineData(0, 0, 5, 0)]
    public void ShaftWidthIsIndependentOfArrowLength(double startX, double startY, double endX, double endY)
    {
        var points = ArrowGeometry.Compute(startX, startY, endX, endY, Thickness, HeadLength, HeadWidth);
        Assert.Equal(Thickness, Distance(points[0], points[3]), precision: 6);
    }

    [Theory]
    [InlineData(0, 0, 50, 0)]
    [InlineData(0, 0, 500, 0)]
    [InlineData(0, 0, 100, 100)]
    public void HeadWidthIsIndependentOfArrowLength(double startX, double startY, double endX, double endY)
    {
        var points = ArrowGeometry.Compute(startX, startY, endX, endY, Thickness, HeadLength, HeadWidth);
        Assert.Equal(HeadWidth, Distance(points[5], points[6]), precision: 6);
    }

    private static double Distance(GeometryPoint a, GeometryPoint b) =>
        Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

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
    public void HeadLengthIsClampedSoItNeverConsumesTheWholeShaft()
    {
        // headLength (19.2) alone would exceed this 10px-long arrow's total length,
        // pushing the shaft/head boundary past the start point entirely — which is
        // what made a short arrow look like it shrank when its thickness increased.
        var points = ArrowGeometry.Compute(0, 0, 10, 0, thickness: 8, headLength: 19.2, headWidth: 28.8);
        double baseX = points[1].X;

        Assert.InRange(baseX, 0, 10);
    }

    [Fact]
    public void TipStillLandsExactlyOnEndpointWhenHeadLengthIsClamped()
    {
        var points = ArrowGeometry.Compute(0, 0, 10, 0, thickness: 8, headLength: 19.2, headWidth: 28.8);
        var tip = points[ArrowGeometry.TipIndex];

        Assert.Equal(10, tip.X, precision: 6);
        Assert.Equal(0, tip.Y, precision: 6);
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
