using System.Runtime.InteropServices;

namespace Adamantium.Core;

/// <summary>Linux <c>struct dma_buf_export_sync_file</c>: which accesses to wait for, and the sync file the kernel
/// returns for them.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DmaBufSyncFile
{
    public uint Flags;
    public int Fd;
}
