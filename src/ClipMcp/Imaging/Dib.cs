using System.Buffers.Binary;

namespace ClipMcp.Imaging;

/// <summary>Device-independent bitmap (DIB) as used by the Windows clipboard format CF_DIB.</summary>
public static class Dib
{
    /// <summary>BITMAPINFOHEADER + 32-bit pixels, rows bottom-up as DIBs expect.</summary>
    public static byte[] Create(int width, int height, byte[] bgraTopDown)
    {
        const int headerSize = 40;
        var stride = width * 4;
        var dib = new byte[headerSize + stride * height];
        var header = dib.AsSpan(0, headerSize);

        BinaryPrimitives.WriteInt32LittleEndian(header, headerSize);              // biSize
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], width);              // biWidth
        BinaryPrimitives.WriteInt32LittleEndian(header[8..], height);             // biHeight (positive = bottom-up)
        BinaryPrimitives.WriteInt16LittleEndian(header[12..], 1);                 // biPlanes
        BinaryPrimitives.WriteInt16LittleEndian(header[14..], 32);                // biBitCount
        BinaryPrimitives.WriteInt32LittleEndian(header[16..], 0);                 // biCompression = BI_RGB
        BinaryPrimitives.WriteInt32LittleEndian(header[20..], stride * height);   // biSizeImage

        for (var y = 0; y < height; y++)
        {
            bgraTopDown.AsSpan(y * stride, stride).CopyTo(dib.AsSpan(headerSize + (height - 1 - y) * stride));
        }

        return dib;
    }
}
