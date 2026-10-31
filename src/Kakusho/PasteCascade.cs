namespace Kakusho;

/// <summary>
/// Tracks how far consecutive Ctrl+V pastes of the same copied annotation should be
/// offset from the original, so pasting repeatedly cascades outward instead of
/// stacking every copy exactly on top of the last one. Call <see cref="Reset"/>
/// whenever a new item is copied or cut.
/// </summary>
public sealed class PasteCascade
{
    private int _count;

    public void Reset() => _count = 0;

    public double NextOffset(double step)
    {
        _count++;
        return step * _count;
    }
}
