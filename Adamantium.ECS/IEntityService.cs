using System;
using System.Collections.Generic;
using Adamantium.Core;

namespace Adamantium.ECS;

public interface IEntityService : IUpdateService, IRenderService
{
    UInt128 Uid { get; }

    /// <summary>
    /// Place of this service in the frame, lower first. States a dependency on other services, which is why it is
    /// one value for the whole cycle rather than one per phase.
    /// </summary>
    int Priority { get; set; }
    
    EntityWorld EntityWorld { get; }
    
    bool IsUpdateService { get; }
    
    bool IsRenderingService { get; }

    /// <summary>Whether the service has a compute phase: <see cref="Compute"/>, every frame after all services updated
    /// and before any draws, whether an output draws or not.</summary>
    bool IsComputeService { get; }

    /// <summary>Hands the service's work to the card: its processors' compute phase.</summary>
    void Compute(AppTime appTime);

    /// <summary>Whether the service takes part in the frame: an inactive one is not updated, computed, drawn or
    /// presented - a sleeping one costs nothing - and is only told the frame ended.</summary>
    bool IsActive { get; set; }

    /// <summary>Whether the service is put to sleep when its <see cref="IUpdateService.Update"/> throws, the others
    /// updated on. One that is not fails the frame, which the universe runs again.</summary>
    bool SleepsWhenUpdateFails { get; }

    EntityServiceType ServiceType { get; }

    void Initialize();

    /// <summary>Called on every service, active or not, once the frame is presented.</summary>
    void FrameEnded();

    /// <summary>At a breakpoint or a step, before the world is drawn there: brings what the drawing reads up to date with
    /// what the game changed so far - no time goes by, nothing steps. Called on another thread, the game's own held; of
    /// the engine's services only, never a game's.</summary>
    void UpdateAtBreakpoint();

    IReadOnlyList<IEntityProcessor> Processors { get; }

    bool HasProcessorsToSync { get; }

    /// <summary>Attaches a processor: between frames in a running world, otherwise at once.</summary>
    void AttachProcessor(IEntityProcessor processor);

    /// <summary>Detaches a processor: between frames in a running world, otherwise at once.</summary>
    void DetachProcessor(IEntityProcessor processor);

    /// <summary>Detaches every processor at once, the last first, as the service leaves the world.</summary>
    void DetachProcessors();

    /// <summary>Detaches and attaches the processors that waited for it: on the world's thread, between frames.</summary>
    void SyncProcessors();
}