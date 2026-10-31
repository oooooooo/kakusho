using System;
using System.Collections.Generic;
using System.Linq;
using Kakusho;

namespace Kakusho.Tests;

public class FreehandGeometryTests
{
    [Fact]
    public void Simplify_OnEmptyInputReturnsEmpty()
    {
        var result = FreehandGeometry.Simplify(Array.Empty<GeometryPoint>(), minDistance: 3);
        Assert.Empty(result);
    }

    [Fact]
    public void Simplify_OnSingleInputReturnsThatPoint()
    {
        var points = new[] { new GeometryPoint(5, 5) };
        var result = FreehandGeometry.Simplify(points, minDistance: 3);

        Assert.Single(result);
        Assert.Equal(points[0], result[0]);
    }

    [Fact]
    public void Simplify_KeepsFirstAndLastPointEvenWhenCloserThanThreshold()
    {
        var points = new[]
        {
            new GeometryPoint(0, 0),
            new GeometryPoint(0.1, 0),
            new GeometryPoint(0.2, 0),
        };

        var result = FreehandGeometry.Simplify(points, minDistance: 3);

        Assert.Equal(points[0], result[0]);
        Assert.Equal(points[^1], result[^1]);
    }

    [Fact]
    public void Simplify_DropsIntermediatePointsCloserThanThreshold()
    {
        var points = new[]
        {
            new GeometryPoint(0, 0),
            new GeometryPoint(1, 0), // 1px from the last kept point — dropped (< 3)
            new GeometryPoint(2, 0), // still only 2px from the last kept point — dropped
            new GeometryPoint(10, 0), // 10px away — kept
        };

        var result = FreehandGeometry.Simplify(points, minDistance: 3);

        Assert.Equal(new[] { new GeometryPoint(0, 0), new GeometryPoint(10, 0) }, result);
    }

    [Fact]
    public void Smooth_OnFewerThanTwoPointsReturnsEmpty()
    {
        Assert.Empty(FreehandGeometry.Smooth(Array.Empty<GeometryPoint>()));
        Assert.Empty(FreehandGeometry.Smooth(new[] { new GeometryPoint(1, 1) }));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void Smooth_SegmentCountEqualsInputPointCount(int pointCount)
    {
        var points = Enumerable.Range(0, pointCount)
            .Select(i => new GeometryPoint(i * 10, i % 2 == 0 ? 0 : 20))
            .ToArray();

        var segments = FreehandGeometry.Smooth(points);

        Assert.Equal(pointCount, segments.Length);
    }

    [Fact]
    public void Smooth_FirstAndLastSegmentsAreStraightLines()
    {
        var points = new[] { new GeometryPoint(0, 0), new GeometryPoint(10, 10), new GeometryPoint(20, 0) };
        var segments = FreehandGeometry.Smooth(points);

        Assert.Null(segments[0].Control);
        Assert.Null(segments[^1].Control);
    }

    [Fact]
    public void Smooth_InteriorSegmentsAreQuadraticWithRawPointAsControl()
    {
        var points = new[] { new GeometryPoint(0, 0), new GeometryPoint(10, 10), new GeometryPoint(20, 0) };
        var segments = FreehandGeometry.Smooth(points);

        Assert.Equal(points[1], segments[1].Control);
    }

    [Fact]
    public void Smooth_LastSegmentEndsExactlyAtFinalRawPoint()
    {
        var points = new[] { new GeometryPoint(0, 0), new GeometryPoint(10, 10), new GeometryPoint(20, 0) };
        var segments = FreehandGeometry.Smooth(points);

        Assert.Equal(points[^1], segments[^1].End);
    }

    /// <summary>
    /// The crux test for "doesn't overshoot the drawn trajectory": a quadratic Bezier
    /// curve is mathematically confined to the convex hull (triangle) of its
    /// start/control/end points, so every sampled point along every interior segment
    /// must fall within (or on) the triangle formed by that segment's own three
    /// defining points. Uses a sharply zigzagging path — the case where an
    /// interpolating spline (e.g. Catmull-Rom) would overshoot past the local point
    /// bounds on the sharp turns.
    /// </summary>
    [Fact]
    public void Smooth_EveryQuadraticSegmentStaysWithinTheTriangleOfItsThreeDefiningPoints()
    {
        var points = new[]
        {
            new GeometryPoint(0, 0),
            new GeometryPoint(10, 40),
            new GeometryPoint(20, -30),
            new GeometryPoint(30, 50),
            new GeometryPoint(40, -20),
            new GeometryPoint(50, 0),
        };

        var segments = FreehandGeometry.Smooth(points);
        var current = points[0];

        foreach (var segment in segments)
        {
            if (segment.Control is { } control)
            {
                foreach (double t in new[] { 0, 0.1, 0.25, 0.5, 0.75, 0.9, 1.0 })
                {
                    var sample = QuadraticBezier(current, control, segment.End, t);
                    Assert.True(
                        PointInOrOnTriangle(sample, current, control, segment.End, epsilon: 1e-6),
                        $"sample at t={t} escaped the triangle {current}/{control}/{segment.End}");
                }
            }

            current = segment.End;
        }
    }

    [Fact]
    public void Smooth_OverallCurveBoundingBoxNeverExceedsRawPointsBoundingBox()
    {
        var points = new[]
        {
            new GeometryPoint(5, 60),
            new GeometryPoint(15, 10),
            new GeometryPoint(25, 55),
            new GeometryPoint(35, 5),
            new GeometryPoint(45, 60),
        };

        var (rawMinX, rawMinY, rawMaxX, rawMaxY) = FreehandGeometry.BoundingBox(points);
        var (curveMinX, curveMinY, curveMaxX, curveMaxY) = SampleCurveBoundingBox(points);

        const double epsilon = 1e-6;
        Assert.True(curveMinX >= rawMinX - epsilon);
        Assert.True(curveMinY >= rawMinY - epsilon);
        Assert.True(curveMaxX <= rawMaxX + epsilon);
        Assert.True(curveMaxY <= rawMaxY + epsilon);
    }

    [Fact]
    public void BoundingBox_TightlyWrapsAllPoints()
    {
        var points = new[]
        {
            new GeometryPoint(5, 60),
            new GeometryPoint(-3, 10),
            new GeometryPoint(25, 55),
            new GeometryPoint(35, -8),
        };

        var (minX, minY, maxX, maxY) = FreehandGeometry.BoundingBox(points);

        foreach (var p in points)
        {
            Assert.InRange(p.X, minX, maxX);
            Assert.InRange(p.Y, minY, maxY);
        }

        Assert.Contains(points, p => p.X == minX);
        Assert.Contains(points, p => p.X == maxX);
        Assert.Contains(points, p => p.Y == minY);
        Assert.Contains(points, p => p.Y == maxY);
    }

    /// <summary>
    /// Closest analogue to real mouse input: a jittery, oversampled zigzag fed through
    /// Simplify then Smooth together, asserting the combined pipeline still never
    /// escapes the raw points' own bounding box.
    /// </summary>
    [Fact]
    public void Simplify_ThenSmooth_OnJitteryZigzagStaysWithinRawBounds()
    {
        var random = new Random(42);
        var basePoints = new[]
        {
            new GeometryPoint(0, 0),
            new GeometryPoint(20, 40),
            new GeometryPoint(40, -10),
            new GeometryPoint(60, 30),
        };

        var raw = new List<GeometryPoint>();
        for (int i = 0; i < basePoints.Length - 1; i++)
        {
            for (int step = 0; step < 10; step++)
            {
                double t = step / 10.0;
                double x = basePoints[i].X + ((basePoints[i + 1].X - basePoints[i].X) * t) + (random.NextDouble() - 0.5);
                double y = basePoints[i].Y + ((basePoints[i + 1].Y - basePoints[i].Y) * t) + (random.NextDouble() - 0.5);
                raw.Add(new GeometryPoint(x, y));
            }
        }

        raw.Add(basePoints[^1]);

        var simplified = FreehandGeometry.Simplify(raw, minDistance: 3);
        Assert.True(simplified.Length >= 2);

        var (rawMinX, rawMinY, rawMaxX, rawMaxY) = FreehandGeometry.BoundingBox(raw);
        var (curveMinX, curveMinY, curveMaxX, curveMaxY) = SampleCurveBoundingBox(simplified);

        const double epsilon = 1e-6;
        Assert.True(curveMinX >= rawMinX - epsilon);
        Assert.True(curveMinY >= rawMinY - epsilon);
        Assert.True(curveMaxX <= rawMaxX + epsilon);
        Assert.True(curveMaxY <= rawMaxY + epsilon);
    }

    private static (double MinX, double MinY, double MaxX, double MaxY) SampleCurveBoundingBox(GeometryPoint[] points)
    {
        var segments = FreehandGeometry.Smooth(points);
        var current = points[0];
        double minX = current.X, minY = current.Y, maxX = current.X, maxY = current.Y;

        foreach (var segment in segments)
        {
            var samples = segment.Control is { } control
                ? Enumerable.Range(0, 21).Select(i => QuadraticBezier(current, control, segment.End, i / 20.0))
                : new[] { segment.End };

            foreach (var sample in samples)
            {
                minX = Math.Min(minX, sample.X);
                minY = Math.Min(minY, sample.Y);
                maxX = Math.Max(maxX, sample.X);
                maxY = Math.Max(maxY, sample.Y);
            }

            current = segment.End;
        }

        return (minX, minY, maxX, maxY);
    }

    private static GeometryPoint QuadraticBezier(GeometryPoint start, GeometryPoint control, GeometryPoint end, double t)
    {
        double u = 1 - t;
        double x = (u * u * start.X) + (2 * u * t * control.X) + (t * t * end.X);
        double y = (u * u * start.Y) + (2 * u * t * control.Y) + (t * t * end.Y);
        return new GeometryPoint(x, y);
    }

    private static bool PointInOrOnTriangle(GeometryPoint p, GeometryPoint a, GeometryPoint b, GeometryPoint c, double epsilon)
    {
        double d1 = Sign(p, a, b);
        double d2 = Sign(p, b, c);
        double d3 = Sign(p, c, a);

        bool hasNeg = d1 < -epsilon || d2 < -epsilon || d3 < -epsilon;
        bool hasPos = d1 > epsilon || d2 > epsilon || d3 > epsilon;

        return !(hasNeg && hasPos);
    }

    private static double Sign(GeometryPoint p1, GeometryPoint p2, GeometryPoint p3) =>
        ((p1.X - p3.X) * (p2.Y - p3.Y)) - ((p2.X - p3.X) * (p1.Y - p3.Y));
}
