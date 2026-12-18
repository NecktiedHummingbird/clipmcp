using ClipMcp.Imaging;

namespace ClipMcp.Tests.Imaging;

public sealed class DibTests
{
    [Fact]
    public void Create_writes_header_and_flips_rows()
    {
        byte[] topDown = [1, 1, 1, 1, /* row 2 */ 2, 2, 2, 2];

        var dib = Dib.Create(1, 2, topDown);

        Assert.Equal(40 + 8, dib.Length);
        Assert.Equal(40, BitConverter.ToInt32(dib, 0));
        Assert.Equal(32, BitConverter.ToInt16(dib, 14));
        Assert.Equal(2, dib[40]); // bottom row comes first
        Assert.Equal(1, dib[44]);
    }
}
