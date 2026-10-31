using System;
using System.Collections.Generic;

namespace Kakusho;

/// <summary>
/// Pure point math for smoothing a freehand (pen) stroke's raw mouse-move points into
/// a quadratic-Bezier curve, kept free of any WPF types so it can be unit tested
/// without a UI thread — mirrors <see cref="ArrowGeometry"/>.
/// </summary>
public static class FreehandGeometry
{
    /// <summary>
    /// One segment of the smoothed curve. <see cref="Control"/> is null for the first
    /// and last segments (plain lines to/from the first/last raw point); every other
    /// segment is a quadratic Bezier using a raw point as its control point.
    /// </summary>
    public readonly record struct Segment(GeometryPoint? Control, GeometryPoint End);

    /// <summary>
    /// Drops points closer than <paramref name="minDistance"/> to the last kept point,
    /// filtering oversampled jitter out of the raw mouse-move stream before smoothing.
    /// The first point is always kept; the last point is always kept too (even if
    /// closer than the threshold), so the stroke still ends exactly where the mouse
    /// was released.
    /// </summary>
    public static GeometryPoint[] Simplify(IReadOnlyList<GeometryPoint> points, double minDistance)
    {
        if (points.Count == 0)
        {
            return Array.Empty<GeometryPoint>();
        }

        var kept = new List<GeometryPoint> { points[0] };
        for (int i = 1; i < points.Count - 1; i++)
        {
            if (Distance(kept[^1], points[i]) >= minDistance)
            {
                kept.Add(points[i]);
            }
        }

        if (points.Count > 1 && kept[^1] != points[^1])
        {
            kept.Add(points[^1]);
        }

        return kept.ToArray();
    }

    /// <summary>
    /// Builds a smoothed curve through <paramref name="points"/> (P0..Pn) as a sequence
    /// of quadratic Bezier segments: a line to the midpoint of P0/P1, then for each
    /// interior point a quadratic Bezier from the previous midpoint to the next
    /// midpoint using that point as the control, then a final line to Pn. Because a
    /// quadratic Bezier curve is confined to the convex hull (triangle) of its
    /// start/control/end points, and those three points are always a subset of 3
    /// consecutive raw points, the smoothed curve can never travel outside the region
    /// actually spanned by the user's drawn trajectory. The returned array's length
    /// always equals <paramref name="points"/>'s length (fewer than 2 points yields an
    /// empty array; the caller must treat that as "nothing to draw").
    /// </summary>
    public static Segment[] Smooth(GeometryPoint[] points)
    {
        if (points.Length < 2)
        {
            return Array.Empty<Segment>();
        }

        var midpoints = new GeometryPoint[points.Length - 1];
        for (int i = 0; i < points.Length - 1; i++)
        {
            midpoints[i] = Midpoint(points[i], points[i + 1]);
        }

        var segments = new Segment[points.Length];
        segments[0] = new Segment(null, midpoints[0]);
        for (int i = 1; i < points.Length - 1; i++)
        {
            segments[i] = new Segment(points[i], midpoints[i]);
        }

        segments[^1] = new Segment(null, points[^1]);
        return segments;
    }

    public static (double MinX, double MinY, double MaxX, double MaxY) BoundingBox(IReadOnlyList<GeometryPoint> points)
    {
        if (points.Count == 0)
        {
            return (0, 0, 0, 0);
        }

        double minX = points[0].X, minY = points[0].Y, maxX = points[0].X, maxY = points[0].Y;
        foreach (var p in points)
        {
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X);
            maxY = Math.Max(maxY, p.Y);
        }

        return (minX, minY, maxX, maxY);
    }

    private static GeometryPoint Midpoint(GeometryPoint a, GeometryPoint b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private static double Distance(GeometryPoint a, GeometryPoint b) =>
        Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));
}
