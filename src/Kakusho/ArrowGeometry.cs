namespace Kakusho;

public readonly record struct GeometryPoint(double X, double Y);

/// <summary>
/// Pure point math for the arrow annotation shape (a thick shaft quad plus a
/// triangular head), kept free of any WPF types so it can be unit tested without
/// a UI thread. The tip always lands exactly on <paramref name="endX"/>/<paramref name="endY"/>
/// in <see cref="Compute"/> — no stroke is involved, so there's no miter-join
/// overshoot past the dragged endpoint.
/// </summary>
public static class ArrowGeometry
{
    /// <summary>
    /// A thicker arrow requests a proportionally longer/wider head; uncapped, that
    /// head can exceed a short arrow's own start-to-end distance, consuming the
    /// entire shaft (or overshooting past <c>start</c>) and making the arrow read as
    /// having visibly shrunk even though <c>start</c>/<c>end</c> never moved. Capping
    /// the head at a fraction of the actual length keeps a visible shaft at any
    /// thickness; the tip still always lands exactly on <c>end</c>, since that's an
    /// input, not something derived from the head size.
    /// </summary>
    private const double MaxHeadLengthFraction = 0.6;

    public static GeometryPoint[] Compute(
        double startX, double startY, double endX, double endY,
        double thickness, double headLength, double headWidth)
    {
        double dx = endX - startX;
        double dy = endY - startY;
        double length = System.Math.Sqrt((dx * dx) + (dy * dy));
        if (length < 0.001)
        {
            dx = 1;
            dy = 0;
            length = 1;
        }

        double maxHeadLength = length * MaxHeadLengthFraction;
        double headScale = headLength > maxHeadLength ? maxHeadLength / headLength : 1;
        double clampedHeadLength = headLength * headScale;
        double clampedHeadWidth = headWidth * headScale;

        double ux = dx / length;
        double uy = dy / length;
        double nx = -uy;
        double ny = ux;

        double baseX = endX - (ux * clampedHeadLength);
        double baseY = endY - (uy * clampedHeadLength);
        double halfX = nx * (thickness / 2);
        double halfY = ny * (thickness / 2);
        double headHalfX = nx * (clampedHeadWidth / 2);
        double headHalfY = ny * (clampedHeadWidth / 2);

        return new[]
        {
            new GeometryPoint(startX + halfX, startY + halfY),
            new GeometryPoint(baseX + halfX, baseY + halfY),
            new GeometryPoint(baseX - halfX, baseY - halfY),
            new GeometryPoint(startX - halfX, startY - halfY),
            new GeometryPoint(endX, endY),
            new GeometryPoint(baseX + headHalfX, baseY + headHalfY),
            new GeometryPoint(baseX - headHalfX, baseY - headHalfY),
        };
    }

    /// <summary>Index of the arrow tip within the array <see cref="Compute"/> returns.</summary>
    public const int TipIndex = 4;

    public static (double MinX, double MinY, double MaxX, double MaxY) BoundingBox(GeometryPoint[] points)
    {
        double minX = points[0].X, minY = points[0].Y, maxX = points[0].X, maxY = points[0].Y;
        foreach (var p in points)
        {
            minX = System.Math.Min(minX, p.X);
            minY = System.Math.Min(minY, p.Y);
            maxX = System.Math.Max(maxX, p.X);
            maxY = System.Math.Max(maxY, p.Y);
        }

        return (minX, minY, maxX, maxY);
    }

    /// <summary>
    /// A container box derived only from <paramref name="startX"/>/<paramref name="startY"/>
    /// and <paramref name="endX"/>/<paramref name="endY"/>, expanded by a fixed
    /// <paramref name="padding"/> on every side. Deliberately NOT the tight bounding
    /// box of <see cref="Compute"/>'s points: that box's extremes flip between the
    /// shaft's and the head's corners as an arrow is shortened or reoriented, which
    /// made the container's origin jump discontinuously while resizing. Using just
    /// start/end keeps X and Y each a continuous function of the endpoint position,
    /// so the annotation no longer appears to move on its own during a resize drag.
    /// <paramref name="padding"/> must be at least half the largest perpendicular
    /// extent (shaft thickness or head width) so the shape never gets clipped.
    /// </summary>
    public static (double X, double Y, double Width, double Height) StableBounds(
        double startX, double startY, double endX, double endY, double padding)
    {
        double x = System.Math.Min(startX, endX) - padding;
        double y = System.Math.Min(startY, endY) - padding;
        double width = System.Math.Abs(endX - startX) + (padding * 2);
        double height = System.Math.Abs(endY - startY) + (padding * 2);
        return (x, y, width, height);
    }
}
