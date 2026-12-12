using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.Core.DependencyInjection;
using Adamantium.Core.Events;
using Adamantium.ECS.Events;
using Adamantium.ECS.Payloads;
using Adamantium.Graphics.Core;
using Adamantium.MVVM;
using Serilog;

namespace Adamantium.ECS
{
    [ViewModel]
    public abstract partial class EntityService : IEntityService
    {
        [Bindable] private bool enabled;
        [Bindable] private ExecutionType updateExecutionType;
        [Bindable] private int priority;
        private int previousPriority;

        private ExecutionType drawExecutionType;
        [Bindable] private bool isVisible;
        private volatile bool isActive = true;
        // A compute service with no output's device makes one of its own, and lets it go on unload.
        private bool ownsGraphicsDevice;

        protected IEventAggregator EventAggregator { get; }

        public EntityWorld EntityWorld { get; private set; }
        
        public IGraphicsDeviceService GraphicsDeviceService { get; protected set; }
        
        public IGraphicsDevice GraphicsDevice { get; protected set; }
        
        public abstract bool IsUpdateService { get; }
        public abstract bool IsRenderingService { get; }

        /// <summary>Whether the service has a compute phase: <see cref="Compute"/>, every frame after all services updated
        /// and before any draws, whether an output draws or not. One with no <see cref="GraphicsDevice"/> of an output's
        /// gets a device of its own when its content loads - with no targets, for work of no frame
        /// (<see cref="IDynamicStateDevice.SubmitCompute"/>) - and lets it go when its content unloads.</summary>
        public virtual bool IsComputeService => false;

        /// <summary>Whether the service takes part in the frame: an inactive one is not updated, computed, drawn or
        /// presented - a sleeping one costs nothing - and is only told the frame ended. Active from the start; set from
        /// any thread.</summary>
        public bool IsActive
        {
            get => isActive;
            set => isActive = value;
        }

        /// <summary>Whether the service is put to sleep when its <see cref="Update"/> throws, the others updated on. One
        /// that is not fails the frame, which the universe runs again.</summary>
        public virtual bool SleepsWhenUpdateFails => false;

        public abstract EntityServiceType ServiceType { get; }
        
        protected AppTime AppTime { get; set; }
        protected IDependencyResolver DependencyResolver { get; }

        /// <summary>
        /// Gets unique identifier for the system
        /// </summary>
        public UInt128 Uid { get; }

        protected EntityService(EntityWorld world)
        {
            Uid = UidGenerator.Generate();
            EntityWorld = world;
            DependencyResolver = EntityWorld.DependencyResolver;
            IsVisible = true;
            Enabled = true;
            EventAggregator = DependencyResolver.Resolve<IEventAggregator>();
            PropertyChanged += OnPropertyChanged;
        }

        /// <summary>
        /// Gets the name of this component.
        /// </summary>
        /// <value>The name.</value>
        public string Name { get; set; }

        partial void OnPriorityChanging(int value)
        {
            if (priority != value) previousPriority = priority;
        }

        public virtual void Submit()
        {
        }

        public ExecutionType DrawExecutionType
        {
            get => drawExecutionType;
            set => drawExecutionType = value;
        }

        public virtual bool CanDisplayContent => true;
        
        private readonly List<IEntityProcessor> processors = [];

        public IReadOnlyList<IEntityProcessor> Processors => processors;

        public virtual void Initialize()
        {
        }

        /// <summary>Attaches <paramref name="processor"/>, in its <see cref="IEntityProcessor.Order"/>, and tells the
        /// service (<see cref="OnProcessorAttached"/>); one the service fails to take is detached again before the throw
        /// goes on.</summary>
        /// <exception cref="InvalidOperationException">It does not allow multiple processors of its kind
        /// (<see cref="IEntityProcessor.AllowsMultiple"/>), and one of its kind is attached.</exception>
        public void AttachProcessor(IEntityProcessor processor)
        {
            if (processor == null || processors.Contains(processor)) return;
            if (!processor.AllowsMultiple && FindOfKind(processor) is { } attached)
            {
                throw new InvalidOperationException($"{GetType().Name} has {attached.GetType().Name} attached, and "
                                                    + $"may have one of its kind only: detach it to attach "
                                                    + $"{processor.GetType().Name}.");
            }

            processor.Attach(this);
            // Insert keeping the collection ordered by Order (stable: equal Order keeps attach order),
            // so draw/update order is deterministic (content < adorner < debug overlays ...).
            var index = processors.Count;
            while (index > 0 && processors[index - 1].Order > processor.Order) index--;
            processors.Insert(index, processor);
            try
            {
                OnProcessorAttached(processor);
            }
            catch
            {
                processors.Remove(processor);
                try
                {
                    Release(processor);
                }
                catch (Exception exception)
                {
                    Log.Logger.Error(exception, "Processor {Processor} failed to detach", processor.GetType().Name);
                }

                throw;
            }
        }

        /// <summary>Detaches <paramref name="processor"/>, telling the service (<see cref="OnProcessorDetached"/>) before
        /// the processor itself.</summary>
        public void DetachProcessor(IEntityProcessor processor)
        {
            if (processor == null || !processors.Remove(processor)) return;
            Release(processor);
        }

        /// <summary>Detaches every processor, the last first - one taking its helpers with it finds them still there; one
        /// failing to detach is logged and the rest detach on.</summary>
        public void DetachProcessors()
        {
            while (processors.Count > 0)
            {
                var processor = processors[^1];
                try
                {
                    DetachProcessor(processor);
                }
                catch (Exception exception)
                {
                    Log.Logger.Error(exception, "Processor {Processor} failed to detach", processor.GetType().Name);
                }
            }
        }

        /// <summary>Called when a processor was attached, in its place among the others: the place to set it going with
        /// what the service does now.</summary>
        protected virtual void OnProcessorAttached(IEntityProcessor processor)
        {
        }

        /// <summary>Called when a processor was taken from the others, before it is detached: the place to end its part in
        /// what the service does now.</summary>
        protected virtual void OnProcessorDetached(IEntityProcessor processor)
        {
        }

        private void Release(IEntityProcessor processor)
        {
            try
            {
                OnProcessorDetached(processor);
            }
            finally
            {
                processor.Detach();
            }
        }

        private IEntityProcessor FindOfKind(IEntityProcessor processor)
        {
            var kind = KindOf(processor);
            for (var i = 0; i < processors.Count; i++)
            {
                if (KindOf(processors[i]) == kind)
                    return processors[i];
            }

            return null;
        }

        // The class that says whether it allows multiple: those derived from it, not saying so again, are of its kind.
        private static Type KindOf(IEntityProcessor processor) =>
            processor.GetType().GetProperty(nameof(IEntityProcessor.AllowsMultiple))?.GetMethod?.DeclaringType
            ?? processor.GetType();

        public virtual void Update(AppTime appTime)
        {
            foreach (var processor in processors)
            {
                if (!processor.IsEnabled) continue;
                try { processor.Update(appTime); }
                catch (Exception ex) { Log.Logger.Error(ex, "Processor Update failed: {Processor}", processor.GetType().Name); }
            }
        }

        /// <summary>The compute phase: each enabled processor's <see cref="IEntityProcessor.Compute"/>, one that throws
        /// logged and the others run on.</summary>
        public virtual void Compute(AppTime appTime)
        {
            foreach (var processor in processors)
            {
                if (!processor.IsEnabled) continue;
                try { processor.Compute(appTime); }
                catch (Exception ex) { Log.Logger.Error(ex, "Processor Compute failed: {Processor}", processor.GetType().Name); }
            }
        }

        public virtual bool BeginDraw()
        {
            return IsVisible;
        }

        public virtual void Draw(AppTime appTime)
        {
            DrawProcessors(appTime);
        }

        public virtual void EndDraw()
        {
            EndDrawProcessors();
        }

        // Runs processors' Update explicitly (e.g. a synchronous one-shot render that doesn't go through the
        // service's own Update loop). Guarded so one processor can't take down the rest.
        protected void UpdateProcessors(AppTime appTime)
        {
            foreach (var processor in processors)
            {
                if (!processor.IsEnabled) continue;
                try { processor.Update(appTime); }
                catch (Exception ex) { Log.Logger.Error(ex, "Processor Update failed: {Processor}", processor.GetType().Name); }
            }
        }

        // Out-of-render-pass pass: a rendering service calls this from its BeginDraw beforeRenderPass hook so
        // processors can dispatch compute (e.g. the GPU stroke expander) before the render pass begins.
        protected void PreRenderProcessors()
        {
            foreach (var processor in processors)
            {
                if (!processor.IsEnabled) continue;
                try { processor.PreRender(); }
                catch (Exception ex) { Log.Logger.Error(ex, "Processor PreRender failed: {Processor}", processor.GetType().Name); }
            }
        }

        // Guarded, ordered iteration shared with rendering services that own the frame and call these
        // between their own BeginDraw/EndDraw. A throwing processor is logged and skipped so it cannot
        // take down the rest of the frame.
        protected void DrawProcessors(AppTime appTime)
        {
            foreach (var processor in processors)
            {
                if (!processor.IsEnabled) continue;
                try { processor.Draw(appTime); }
                catch (Exception ex) { Log.Logger.Error(ex, "Processor Draw failed: {Processor}", processor.GetType().Name); }
            }
        }

        protected void EndDrawProcessors()
        {
            foreach (var processor in processors)
            {
                if (!processor.IsEnabled) continue;
                try { processor.EndDraw(); }
                catch (Exception ex) { Log.Logger.Error(ex, "Processor EndDraw failed: {Processor}", processor.GetType().Name); }
            }
        }

        /// <summary>Loads the processors; a compute service with no device first gets one of its own.</summary>
        public virtual void LoadContent()
        {
            MakeComputeDevice();
            foreach (var processor in processors)
            {
                processor.LoadContent();
            }
        }

        /// <summary>Unloads the processors, then lets go of the device the service made for itself, if it did.</summary>
        public virtual void UnloadContent()
        {
            foreach (var processor in processors)
            {
                processor.UnloadContent();
            }

            if (ownsGraphicsDevice)
            {
                GraphicsDevice.Dispose();
                GraphicsDevice = null;
                ownsGraphicsDevice = false;
            }
        }

        public virtual void Present()
        {

        }

        public virtual void FrameEnded()
        {

        }

        public virtual void UpdateAtBreakpoint()
        {
        }

        // A compute service with no device gets one of its own when its content loads; with no card ready then, it has
        // none - its processors work without - until its content loads again.
        private void MakeComputeDevice()
        {
            if (!IsComputeService || GraphicsDevice != null)
                return;

            if (GraphicsDeviceService == null && EntityWorld.Satellites.TryGet<IGraphicsDeviceService>(out var service))
                GraphicsDeviceService = service;

            if (GraphicsDeviceService is not { IsReady: true })
                return;

            GraphicsDevice = GraphicsDeviceService.CreateRenderDevice();
            ownsGraphicsDevice = GraphicsDevice != null;
        }

        private void OnPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(IsVisible):
                    EventAggregator.GetEvent<ProcessorVisibilityChangedEvent>().Publish(new ProcessorStatePayload(this, IsVisible));
                    break;
                case nameof(Enabled):
                    EventAggregator.GetEvent<ProcessorEnabledChangedEvent>().Publish(new ProcessorStatePayload(this, Enabled));
                    break;
                case nameof(Priority):
                    EntityWorld.ServiceManager.OnServicePriorityChanged();
                    EventAggregator.GetEvent<ProcessorPriorityChangedEvent>().Publish(new ProcessorPriorityPayload(this, previousPriority, Priority));
                    break;
                case nameof(UpdateExecutionType):
                    {
                        var prevResult = UpdateExecutionType == ExecutionType.Sync ? ExecutionType.Async : ExecutionType.Sync;
                        EventAggregator.GetEvent<ProcessorExecutionTypeChangedEvent>().Publish(new ProcessorExecutionTypePayload(this, ProcessorType.Update, prevResult, UpdateExecutionType));
                        break;
                    }
                case nameof(DrawExecutionType):
                    {
                        var prevResult = DrawExecutionType == ExecutionType.Sync ? ExecutionType.Async : ExecutionType.Sync;
                        EventAggregator.GetEvent<ProcessorExecutionTypeChangedEvent>().Publish(new ProcessorExecutionTypePayload(this, ProcessorType.Draw, prevResult, DrawExecutionType));
                        break;
                    }
            }
        }
    }


}