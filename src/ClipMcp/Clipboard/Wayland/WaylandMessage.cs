using System.Buffers.Binary;
using System.Text;

namespace ClipMcp.Clipboard.Wayland;

/// <summary>
/// Builds one Wayland request in the wire format:
/// <c>[object id: u32][size &lt;&lt; 16 | opcode: u32][arguments…]</c>, all little endian,
/// strings as length (including NUL) + bytes, padded to 4 bytes.
/// File descriptors are not part of the message body (we never send any).
/// </summary>
internal sealed class WaylandMessageBuilder(uint objectId, ushort opcode)
{
    private readonly List<byte> _body = [];

    public WaylandMessageBuilder UInt(uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        _body.AddRange(buffer);
        return this;
    }

    public WaylandMessageBuilder Int(int value) => UInt(unchecked((uint)value));

    /// <summary>An object reference or a new object id. 0 means null.</summary>
    public WaylandMessageBuilder Object(uint id) => UInt(id);

    public WaylandMessageBuilder String(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        UInt((uint)bytes.Length + 1);
        _body.AddRange(bytes);
        _body.Add(0);
        Pad();
        return this;
    }

    public byte[] Build()
    {
        var message = new byte[8 + _body.Count];
        BinaryPrimitives.WriteUInt32LittleEndian(message, objectId);
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(4), ((uint)message.Length << 16) | opcode);
        _body.CopyTo(message, 8);
        return message;
    }

    private void Pad()
    {
        while (_body.Count % 4 != 0)
        {
            _body.Add(0);
        }
    }
}

/// <summary>An event received from the compositor. Arguments are read in order with <see cref="WaylandArguments"/>.</summary>
internal sealed record WaylandEvent(uint ObjectId, ushort Opcode, byte[] Body)
{
    public WaylandArguments Arguments() => new(Body);
}

/// <summary>Reads event arguments in declaration order.</summary>
internal ref struct WaylandArguments(ReadOnlySpan<byte> body)
{
    private ReadOnlySpan<byte> _rest = body;

    public uint UInt()
    {
        var value = BinaryPrimitives.ReadUInt32LittleEndian(_rest);
        _rest = _rest[4..];
        return value;
    }

    public int Int() => unchecked((int)UInt());

    /// <summary>Null for a null string (length 0).</summary>
    public string? String()
    {
        var length = (int)UInt();
        if (length == 0)
        {
            return null;
        }

        var value = Encoding.UTF8.GetString(_rest[..(length - 1)]); // without the NUL terminator
        _rest = _rest[((length + 3) & ~3)..];
        return value;
    }
}

/// <summary>
/// Splits the byte stream from the socket into complete messages. A message can arrive
/// in pieces, and one read can contain several messages.
/// </summary>
internal sealed class WaylandFramer
{
    private byte[] _buffer = new byte[4096];
    private int _length;

    public void Append(ReadOnlySpan<byte> data)
    {
        if (_length + data.Length > _buffer.Length)
        {
            Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, _length + data.Length));
        }

        data.CopyTo(_buffer.AsSpan(_length));
        _length += data.Length;
    }

    public bool TryRead(out WaylandEvent message)
    {
        message = null!;
        if (_length < 8)
        {
            return false;
        }

        var objectId = BinaryPrimitives.ReadUInt32LittleEndian(_buffer);
        var sizeAndOpcode = BinaryPrimitives.ReadUInt32LittleEndian(_buffer.AsSpan(4));
        var size = (int)(sizeAndOpcode >> 16);
        if (size < 8)
        {
            throw new InvalidDataException($"Invalid Wayland message size {size}.");
        }

        if (_length < size)
        {
            return false;
        }

        message = new WaylandEvent(objectId, (ushort)(sizeAndOpcode & 0xFFFF), _buffer[8..size]);
        _buffer.AsSpan(size, _length - size).CopyTo(_buffer);
        _length -= size;
        return true;
    }
}
