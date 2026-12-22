namespace Adamantium.Graphics.Effects;

/// <summary>What one element of an effect's parameter is bound to, whatever kind of resource it is.</summary>
public interface IBoundResource
{
    uint Slot { get; }

    bool HasLiveSlot { get; }

    bool IsLeftUnbound { get; }
}
