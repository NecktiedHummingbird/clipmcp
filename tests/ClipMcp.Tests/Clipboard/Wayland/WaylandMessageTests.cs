using ClipMcp.Clipboard.Wayland;

namespace ClipMcp.Tests.Clipboard.Wayland;

public sealed class WaylandMessageTests
{
    [Fact]
    public void Builder_writes_header_and_padded_string()
    {
        var message = new WaylandMessageBuilder(objectId: 7, opcode: 3).UInt(42).String("abc").Build();

        // header (8) + uint (4) + length (4) + "abc\0" (4, no padding needed)
        Assert.Equal(20, message.Length);
        Assert.Equal(7u, BitConverter.ToUInt32(message, 0));
        Assert.Equal((20u << 16) | 3, BitConverter.ToUInt32(message, 4));
        Assert.Equal(42u, BitConverter.ToUInt32(message, 8));
        Assert.Equal(4u, BitConverter.ToUInt32(message, 12));
        Assert.Equal("abc\0"u8.ToArray(), message[16..20]);
    }

    [Theory]
    [InlineData("", 4)]          // length + "\0" padded to 4
    [InlineData("text/html", 12)] // 9 + NUL = 10 → 12
    [InlineData("UTF8_STRING", 12)]
    public void Strings_are_padded_to_four_bytes(string value, int expectedPayload)
    {
        var message = new WaylandMessageBuilder(1, 0).String(value).Build();

        Assert.Equal(8 + 4 + expectedPayload, message.Length);
    }

    [Fact]
    public void Arguments_read_back_what_the_builder_wrote()
    {
        var message = new WaylandMessageBuilder(1, 0).UInt(5).String("text/plain;charset=utf-8").Int(-3).Build();

        var arguments = new WaylandEvent(1, 0, message[8..]).Arguments();

        Assert.Equal(5u, arguments.UInt());
        Assert.Equal("text/plain;charset=utf-8", arguments.String());
        Assert.Equal(-3, arguments.Int());
    }

    [Fact]
    public void Framer_handles_split_and_combined_messages()
    {
        var first = new WaylandMessageBuilder(2, 0).String("wl_seat").UInt(9).Build();
        var second = new WaylandMessageBuilder(3, 1).Build();
        var stream = first.Concat(second).ToArray();
        var framer = new WaylandFramer();

        framer.Append(stream.AsSpan(0, 5));
        Assert.False(framer.TryRead(out _));

        framer.Append(stream.AsSpan(5));
        Assert.True(framer.TryRead(out var a));
        Assert.True(framer.TryRead(out var b));
        Assert.False(framer.TryRead(out _));

        Assert.Equal((2u, (ushort)0), (a.ObjectId, a.Opcode));
        Assert.Equal("wl_seat", a.Arguments().String());
        Assert.Equal((3u, (ushort)1, 0), (b.ObjectId, b.Opcode, b.Body.Length));
    }

    [Fact]
    public void Framer_grows_for_large_messages()
    {
        var large = new WaylandMessageBuilder(4, 0).String(new string('x', 10_000)).Build();
        var framer = new WaylandFramer();

        framer.Append(large);

        Assert.True(framer.TryRead(out var message));
        Assert.Equal(10_000, message.Arguments().String()!.Length);
    }

    [Fact]
    public void Socket_path_resolution()
    {
        string? Env(string name) => name switch { "WAYLAND_DISPLAY" => "wayland-0", "XDG_RUNTIME_DIR" => "/run/user/1000", _ => null };

        Assert.Equal("/run/user/1000/wayland-0", WaylandSocketPath.Resolve(Env));
        Assert.Equal("/tmp/abs", WaylandSocketPath.Resolve(n => n == "WAYLAND_DISPLAY" ? "/tmp/abs" : null));
        Assert.Null(WaylandSocketPath.Resolve(_ => null));
    }
}
