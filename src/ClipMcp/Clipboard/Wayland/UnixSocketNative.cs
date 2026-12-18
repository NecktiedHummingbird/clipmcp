using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ClipMcp.Clipboard.Wayland;

/// <summary>
/// <c>recvmsg</c> with SCM_RIGHTS: Wayland passes file descriptors (here: the pipe we
/// write clipboard data into) as ancillary data, which .NET's Socket API cannot read.
/// </summary>
[SupportedOSPlatform("linux")]
internal static unsafe partial class UnixSocketNative
{
    private const int SolSocket = 1;
    private const int ScmRights = 1;
    private const int Eintr = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct IoVec
    {
        public void* Base;
        public nuint Length;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MsgHdr
    {
        public void* Name;
        public uint NameLength;
        public IoVec* Iov;
        public nuint IovLength;
        public void* Control;
        public nuint ControlLength;
        public int Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CmsgHdr
    {
        public nuint Length;
        public int Level;
        public int Type;
    }

    /// <summary>
    /// Blocking read. Returns the number of bytes read (0 = connection closed) and
    /// appends received file descriptors to <paramref name="fds"/>.
    /// </summary>
    public static int Receive(nint socket, Span<byte> buffer, List<int> fds)
    {
        const int controlSize = 512;
        var control = stackalloc byte[controlSize];

        fixed (byte* data = buffer)
        {
            var iov = new IoVec { Base = data, Length = (nuint)buffer.Length };
            var header = new MsgHdr { Iov = &iov, IovLength = 1, Control = control, ControlLength = controlSize };

            nint received;
            do
            {
                received = recvmsg((int)socket, &header, 0);
            }
            while (received < 0 && Marshal.GetLastPInvokeError() == Eintr);

            if (received < 0)
            {
                throw new IOException($"recvmsg failed (errno {Marshal.GetLastPInvokeError()}).");
            }

            ReadFileDescriptors(header, fds);
            return (int)received;
        }
    }

    private static void ReadFileDescriptors(MsgHdr header, List<int> fds)
    {
        var align = (nuint)sizeof(nuint);
        var headerSize = ((nuint)sizeof(CmsgHdr) + align - 1) & ~(align - 1);
        var offset = (nuint)0;

        while (offset + headerSize <= header.ControlLength)
        {
            var cmsg = (CmsgHdr*)((byte*)header.Control + offset);
            if (cmsg->Length < headerSize)
            {
                break;
            }

            if (cmsg->Level == SolSocket && cmsg->Type == ScmRights)
            {
                var count = (int)((cmsg->Length - headerSize) / sizeof(int));
                var data = (int*)((byte*)cmsg + headerSize);
                for (var i = 0; i < count; i++)
                {
                    fds.Add(data[i]);
                }
            }

            offset += (cmsg->Length + align - 1) & ~(align - 1);
        }
    }

    [LibraryImport("libc", SetLastError = true)]
    private static partial nint recvmsg(int socket, MsgHdr* message, int flags);

    [LibraryImport("libc", SetLastError = true)]
    public static partial int close(int fd);
}
