using Adamantium.Core;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Effects;

/// <summary>A resource bound to one element of an effect's parameter, and what the back end made of it when it was.</summary>
public sealed class ResourceInfo<T> : IBoundResource where T : class
{
    private const uint NoSlot = uint.MaxValue;

    public T Resource { get; private set; }

    public bool IsLeftUnbound { get; private set; }

    public uint Slot { get; set; } = NoSlot;

    public object Handle { get; set; }

    public bool HasLiveSlot =>
        Slot != NoSlot && Resource is not (GraphicsResource { IsRetired: true } or DisposableObject { IsDisposed: true });

    /// <summary>Binds <paramref name="resource"/>; its slot and handle are the back end's to set.</summary>
    public void Set(T resource)
    {
        Resource = resource;
        IsLeftUnbound = false;
    }

    /// <summary>Binds nothing: by mistake, or on purpose when <paramref name="leftUnbound"/>.</summary>
    public void Clear(bool leftUnbound = false)
    {
        Resource = null;
        Slot = NoSlot;
        Handle = null;
        IsLeftUnbound = leftUnbound;
    }
}
