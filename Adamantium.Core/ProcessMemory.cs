using System;

namespace Adamantium.Core;

/// <summary>The machine's memory the process holds.</summary>
public static class ProcessMemory
{
    public static ulong Bytes => (ulong)Environment.WorkingSet;

    public static ulong ManagedBytes => (ulong)GC.GetTotalMemory(false);
}
