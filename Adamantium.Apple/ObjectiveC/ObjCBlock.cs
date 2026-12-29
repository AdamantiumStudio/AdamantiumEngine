using System;
using System.Runtime.InteropServices;

namespace Adamantium.Apple.ObjectiveC;

/// <summary>Objective-C blocks that capture nothing, one pointer or one object: functions the system calls back.
/// </summary>
public static unsafe class ObjCBlock
{
    // Of the runtime's Block_private.h; the references are counted from the second bit on.
    private const int IsGlobal = 1 << 28;
    private const int HasCopyDispose = 1 << 25;
    private const int NeedsFree = 1 << 24;
    private const int OneReference = 1 << 1;

    private static readonly IntPtr SystemLibrary = NativeLibrary.Load("/usr/lib/libSystem.B.dylib");

    private static readonly IntPtr GlobalClass = NativeLibrary.GetExport(SystemLibrary, "_NSConcreteGlobalBlock");

    private static readonly IntPtr MallocClass = NativeLibrary.GetExport(SystemLibrary, "_NSConcreteMallocBlock");

    private static readonly Descriptor* SharedDescriptor = CreateDescriptor();

    private static readonly Descriptor* OwnedDescriptor = CreateOwnedDescriptor();

    /// <summary>A block that calls <paramref name="function"/>, an unmanaged function taking the block first. It is there
    /// for good: made once for each function.</summary>
    public static IntPtr Create(IntPtr function)
    {
        var block = (Layout*)NativeMemory.AllocZeroed((nuint)sizeof(Layout));
        block->Class = GlobalClass;
        block->Flags = IsGlobal;
        block->Function = function;
        block->Descriptor = SharedDescriptor;
        return (IntPtr)block;
    }

    /// <summary>A block as <see cref="Create(IntPtr)"/> makes, which carries <paramref name="context"/> for its
    /// function to find by <see cref="ContextOf"/>.</summary>
    public static IntPtr Create(IntPtr function, IntPtr context)
    {
        var block = Create(function);
        ((Layout*)block)->Context = context;
        return block;
    }

    /// <summary>A block of one call, owned by the caller (<see cref="Foundation.NSObject.Release"/>): it holds
    /// <paramref name="target"/> for <see cref="TargetOf{T}"/> until the last who has it lets go.</summary>
    public static IntPtr CreateOwned(IntPtr function, object target)
    {
        // The runtime frees it with free(), as it does one it copied itself.
        var block = (Layout*)NativeMemory.AllocZeroed((nuint)sizeof(Layout));
        block->Class = MallocClass;
        block->Flags = NeedsFree | HasCopyDispose | OneReference;
        block->Function = function;
        block->Descriptor = OwnedDescriptor;
        block->Context = GCHandle.ToIntPtr(GCHandle.Alloc(target));
        return (IntPtr)block;
    }

    /// <summary>What <paramref name="block"/>, one of <see cref="Create(IntPtr, IntPtr)"/>, carries.</summary>
    public static IntPtr ContextOf(IntPtr block) => ((Layout*)block)->Context;

    /// <summary>What <paramref name="block"/>, one of <see cref="CreateOwned"/>, holds.</summary>
    public static T TargetOf<T>(IntPtr block) where T : class => GCHandle.FromIntPtr(ContextOf(block)).Target as T;

    /// <summary>The function of a block of the system's, which takes the block first.</summary>
    public static IntPtr FunctionOf(IntPtr block) => ((Layout*)block)->Function;

    private static Descriptor* CreateOwnedDescriptor()
    {
        var descriptor = CreateDescriptor();
        descriptor->Copy = (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, void>)&OnCopied;
        descriptor->Dispose = (IntPtr)(delegate* unmanaged<IntPtr, void>)&OnDisposed;
        return descriptor;
    }

    // Never of one on the heap already, which is only counted.
    [UnmanagedCallersOnly]
    private static void OnCopied(IntPtr copy, IntPtr block)
    {
    }

    [UnmanagedCallersOnly]
    private static void OnDisposed(IntPtr block) => GCHandle.FromIntPtr(ContextOf(block)).Free();

    private static Descriptor* CreateDescriptor()
    {
        var descriptor = (Descriptor*)NativeMemory.AllocZeroed((nuint)sizeof(Descriptor));
        descriptor->Size = (nuint)sizeof(Layout);
        return descriptor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Layout
    {
        public IntPtr Class;
        public int Flags;
        public int Reserved;
        public IntPtr Function;
        public Descriptor* Descriptor;
        public IntPtr Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Descriptor
    {
        public nuint Reserved;
        public nuint Size;
        public IntPtr Copy;
        public IntPtr Dispose;
    }
}
