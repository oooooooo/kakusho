using Kakusho;

namespace Kakusho.Tests;

public class PasteCascadeTests
{
    [Fact]
    public void OffsetsIncreaseOnEachConsecutivePaste()
    {
        var cascade = new PasteCascade();

        Assert.Equal(10, cascade.NextOffset(10));
        Assert.Equal(20, cascade.NextOffset(10));
        Assert.Equal(30, cascade.NextOffset(10));
    }

    [Fact]
    public void ResetRestartsTheCascade()
    {
        var cascade = new PasteCascade();
        cascade.NextOffset(10);
        cascade.NextOffset(10);

        cascade.Reset();

        Assert.Equal(10, cascade.NextOffset(10));
    }
}
