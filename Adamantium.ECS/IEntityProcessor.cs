using Adamantium.Core;

namespace Adamantium.ECS;

public interface IEntityProcessor
{
    public void Update(AppTime appTime);

    /// <summary>The compute phase of a compute service: work handed to the card after every service updated and
    /// before any draws, through the service's device (<see cref="Adamantium.Graphics.Core.IDynamicStateDevice.SubmitCompute"/>).
    /// </summary>
    public void Compute(AppTime appTime);

    // Out-of-render-pass work (e.g. a GPU compute dispatch) recorded in the renderer's beforeRenderPass hook, before
    // the render pass begins and before Draw. No-op for processors that don't need it.
    public void PreRender();

    public void Draw(AppTime appTime);

    public void EndDraw();

    public void LoadContent();

    public void UnloadContent();

    void Attach(IEntityService service);

    void Detach();

    // Draw/update order within a service's processor collection (ascending). Lower runs first
    // (content < adorner < debug overlays ...), so later processors compose on top in the same frame.
    int Order { get; }

    // When false the owning service skips this processor in Update/Draw/EndDraw.
    bool IsEnabled { get; set; }

    /// <summary>Whether a service may have more than one processor of its kind attached. One that may not is refused by
    /// <see cref="EntityService.AttachProcessor"/> while one of its kind is attached: its kind is the class that says it
    /// may not, those derived from that class with it.</summary>
    bool AllowsMultiple => true;
}