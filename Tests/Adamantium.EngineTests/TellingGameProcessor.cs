using System.Collections.Generic;
using Adamantium.ECS;

namespace Adamantium.EngineTests;

/// <summary>A game processor of any service that does nothing but say what it was told of the game, in order; as many of
/// it as wanted may be attached to one service.</summary>
internal sealed class TellingGameProcessor : EntityProcessor<EntityService>, IGameProcessor
{
    public List<string> Told { get; } = [];

    public void Start(Scene scene) => Told.Add("start");

    public void Stop() => Told.Add("stop");

    public void Pause() => Told.Add("pause");

    public void Resume() => Told.Add("resume");
}
