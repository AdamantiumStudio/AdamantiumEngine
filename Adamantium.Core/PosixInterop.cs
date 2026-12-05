using System.Runtime.InteropServices;

namespace Adamantium.Core;

/// <summary>
/// P/Invoke into the C standard library for POSIX calls used on Linux and macOS. The library name "libc" is
/// resolved by the .NET runtime on both: <c>libc.so.6</c> on Linux and <c>libc.dylib</c> (libSystem) on macOS.
/// Windows code paths must not call these.
/// </summary>
public static unsafe class PosixInterop
{
    private const string LibC = "libc";

    private const nuint DmaBufIoctlExportSyncFile = 0xC0086202;
    private const uint DmaBufSyncRead = 1;
    private const int AtEmptyPath = 0x1000;
    private const uint StatXInode = 0x100;
    private const int StatXInodeOffset = 32;

    public const short PollIn = 0x001;

    public const int ProtRead = 1;

    public const int MapPrivate = 2;

    public const int EventFdNonBlock = 0x800;

    public const int EventFdCloseOnExec = 0x80000;

    public const int OpenCloseOnExec = 0x80000;

    public const int OpenReadOnly = 0;

    public const int OpenNonBlock = 0x800;

    public const int ErrorAgain = 11;

    public const int ErrorInterrupted = 4;

    public const uint MemFdCloseOnExec = 0x1;

    public static readonly nint MapFailed = -1;

    /// <summary>For <see cref="GetSocketOption"/> on Linux: the socket level.</summary>
    public const int SocketLevel = 1;

    /// <summary>For <see cref="GetSocketOption"/> on Linux: the peer's credentials of a Unix socket, a ucred (pid, uid,
    /// gid).</summary>
    public const int SocketPeerCredentials = 17;

    /// <summary>For <see cref="GetSocketOption"/> on macOS: the level of local (Unix) sockets.</summary>
    public const int LocalSocketLevel = 0;

    /// <summary>For <see cref="GetSocketOption"/> on macOS: the peer's process id of a Unix socket.</summary>
    public const int LocalPeerProcessId = 2;

    /// <summary>POSIX <c>getsockopt(2)</c>: reads option <paramref name="option"/> of <paramref name="level"/> of the
    /// socket <paramref name="socket"/> into <paramref name="value"/>.</summary>
    [DllImport(LibC, EntryPoint = "getsockopt", SetLastError = true)]
    public static extern int GetSocketOption(int socket, int level, int option, void* value, ref uint length);

    /// <summary>POSIX <c>close(2)</c>: closes a file descriptor (e.g. an exported Vulkan memory/semaphore fd).</summary>
    [DllImport(LibC, EntryPoint = "close", SetLastError = true)]
    public static extern int Close(int fd);

    /// <summary>POSIX <c>dup(2)</c>: a second descriptor for the same file - for a consumer that must hand over a
    /// descriptor it does not own, as a Vulkan fd import takes the one it is given.</summary>
    [DllImport(LibC, EntryPoint = "dup", SetLastError = true)]
    public static extern int Dup(int fd);

    /// <summary>POSIX <c>setenv(3)</c>: a variable native code in this process reads with <c>getenv</c> - which .NET's
    /// own <c>Environment.SetEnvironmentVariable</c> does not reach on Linux and macOS.</summary>
    [DllImport(LibC, EntryPoint = "setenv", SetLastError = true)]
    public static extern int SetEnvironment([MarshalAs(UnmanagedType.LPStr)] string name,
        [MarshalAs(UnmanagedType.LPStr)] string value, int overwrite);

    /// <summary>POSIX <c>getenv(3)</c>: the variable as native code in this process sees it, a UTF-8 string libc keeps
    /// (read it, never free it); zero when unset.</summary>
    [DllImport(LibC, EntryPoint = "getenv")]
    public static extern nint GetEnvironment([MarshalAs(UnmanagedType.LPStr)] string name);

    [DllImport(LibC, EntryPoint = "read", SetLastError = true)]
    public static extern nint Read(int fd, void* buffer, nuint count);

    [DllImport(LibC, EntryPoint = "write", SetLastError = true)]
    public static extern nint Write(int fd, void* buffer, nuint count);

    [DllImport(LibC, EntryPoint = "poll", SetLastError = true)]
    public static extern int Poll(PosixPollFd* fds, nuint count, int timeout);

    [DllImport(LibC, EntryPoint = "pipe2", SetLastError = true)]
    public static extern int Pipe2(int* fds, int flags);

    [DllImport(LibC, EntryPoint = "eventfd", SetLastError = true)]
    public static extern int EventFd(uint initial, int flags);

    [DllImport(LibC, EntryPoint = "memfd_create", SetLastError = true)]
    public static extern int MemFdCreate(string name, uint flags);

    [DllImport(LibC, EntryPoint = "mmap", SetLastError = true)]
    public static extern nint Mmap(nint address, nuint length, int protection, int flags, int fd, long offset);

    [DllImport(LibC, EntryPoint = "munmap", SetLastError = true)]
    public static extern int Munmap(nint address, nuint length);

    [DllImport(LibC, EntryPoint = "open", SetLastError = true)]
    public static extern int Open(string path, int flags);

    [DllImport(LibC, EntryPoint = "ioctl", SetLastError = true)]
    public static extern int Ioctl(int fd, nuint request, void* argument);

    [DllImport(LibC, EntryPoint = "getuid")]
    public static extern uint GetUid();

    [DllImport(LibC, EntryPoint = "statx", SetLastError = true)]
    private static extern int StatX(int directory, [MarshalAs(UnmanagedType.LPStr)] string path, int flags, uint mask,
        byte* result);

    /// <summary>Linux: the inode of the file behind <paramref name="fd"/> - two descriptors of one file give the same,
    /// two files of one filesystem different ones; 0 when it cannot be read. Read by <c>statx(2)</c>, whose struct is
    /// laid out the same on every architecture, unlike <c>stat</c>'s.</summary>
    public static ulong InodeOf(int fd)
    {
        var result = stackalloc byte[256];
        return StatX(fd, "", AtEmptyPath, StatXInode, result) == 0 ? *(ulong*)(result + StatXInodeOffset) : 0;
    }

    /// <summary>Linux 6.0: the writes still pending on the DMA-BUF <paramref name="fd"/>, as a sync file of the caller's
    /// (<c>DMA_BUF_IOCTL_EXPORT_SYNC_FILE</c>); -1 where the kernel cannot say.</summary>
    public static int ExportDmaBufSyncFile(int fd)
    {
        var request = new DmaBufSyncFile { Flags = DmaBufSyncRead, Fd = -1 };
        return Ioctl(fd, DmaBufIoctlExportSyncFile, &request) == 0 ? request.Fd : -1;
    }

    /// <summary>macOS <c>setxattr(2)</c>, which takes a position and options Linux's does not: names and replaces an
    /// extended attribute of a file, such as its quarantine mark.</summary>
    [DllImport(LibC, EntryPoint = "setxattr", SetLastError = true)]
    public static extern int SetMacExtendedAttribute([MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        [MarshalAs(UnmanagedType.LPStr)] string name, byte* value, nuint size, uint position, int options);
}
