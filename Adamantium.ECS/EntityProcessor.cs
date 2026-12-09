using Adamantium.Core;

namespace Adamantium.ECS;

public abstract class EntityProcessor<T>: IEntityProcessor where T: class, IEntityService
{
    protected T AssociatedService { get; private set; }

    public virtual int Order => 0;

    public bool IsEnabled { get; set; } = true;

    /// <inheritdoc/>
    public virtual bool AllowsMultiple => true;

    public virtual void Update(AppTime appTime)
    {

    }

    public virtual void Compute(AppTime appTime)
    {

    }

    public virtual void PreRender()
    {

    }

    public virtual void Draw(AppTime appTime)
    {
        
    }

    public virtual void EndDraw()
    {
        
    }

    public virtual void LoadContent()
    {
        
    }

    public virtual void UnloadContent()
    {
        
    }

    public void Attach(IEntityService service)
    {
        AssociatedService = (T)service;
        OnAttached();
    }

    // Told while it still has its service, as it is told once it has it: what it ends on detaching may tell the service.
    public void Detach()
    {
        try
        {
            OnDetached();
        }
        finally
        {
            AssociatedService = null;
        }
    }

    protected virtual void OnAttached()
    {
        
    }

    protected virtual void OnDetached()
    {
        
    }
}