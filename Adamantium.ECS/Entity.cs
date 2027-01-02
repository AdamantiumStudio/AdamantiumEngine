using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Adamantium.Core;
using Adamantium.Core.Collections;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.MVVM;
using Microsoft.Extensions.ObjectPool;
using IComponent = Adamantium.ECS.Components.IComponent;

namespace Adamantium.ECS
{
    using IComponent = Components.IComponent;

    /// <summary>
    /// Class containing information about entity and its components
    /// </summary>
    [ViewModel]
    public sealed partial class Entity :
       IIdentifiable,
       INamedObject,
       IEnable,
       IControllableComponent,
       IDisposable,
       IEntitySearch
    {
        public Entity(Entity owner = null, String name = "") : this(owner, name, UidGenerator.Generate())
        {
        }

        /// <summary>An entity with the id <paramref name="uid"/> - one a scene file gave it, which others refer to it
        /// by.</summary>
        public Entity(Entity owner, String name, UInt128 uid)
        {
            dependencies = new TrackingCollection<Entity>();
            dependenciesReadOnly = new ReadOnlyTrackingCollection<Entity>(dependencies);
            this.uid = uid;
            rootUid = uid;
            IsEnabled = true;
            Visible = true;
            IsExpanded = true;
            Name = name;
            IconKey = EntityIconKeys.Entity;
            Transform = new Transform();
            componentCollection = new EntityComponentCollection(this);
            componentCollection.Add(Transform);
            readOnlyComponents = new ReadOnlyTrackingCollection<IComponent>(componentCollection);
            Owner = owner;
        }

        private Entity owner;
        private Scene scene;
        private readonly UInt128 uid;
        private UInt128 rootUid;
        private readonly TrackingCollection<Entity> dependencies;
        private readonly ReadOnlyTrackingCollection<Entity> dependenciesReadOnly;
        private EntityComponentCollection componentCollection;
        private ReadOnlyTrackingCollection<IComponent> readOnlyComponents;
        private List<IInitializable> pendingComponents = new List<IInitializable>();
        private long changeCount;

        public Transform Transform { get; internal set; }

        public UInt128 Uid => uid;
        
        public UInt128 RootUid => rootUid;

        public bool IgnoreInCollisionDetection { get; set; }

        [Bindable]
        public partial string Name { get; set; }

        /// <summary>The resource key of the icon an editor shows for this entity - one of <see cref="EntityIconKeys"/>,
        /// set by whatever makes an entity of that kind.</summary>
        [Bindable]
        public partial string IconKey { get; set; }

        public bool HasName => !string.IsNullOrEmpty(Name);

        /// <summary>Whatever its maker keeps with the entity - a service's own record of it. The engine neither reads nor
        /// saves it; a copy of the entity holds the same.</summary>
        public object Tag { get; set; }

        /// <summary>Whether the entity is made again whenever it is needed - a piece of terrain, from its seed - so a scene
        /// saved leaves it out, with what stands under it. Only what is generated is transient.</summary>
        public bool IsTransient { get; set; }

        public bool IsNameImmutable { get; private set; }

        [Bindable]
        public partial bool Visible { get; set; }

        [Bindable]
        public partial bool IsEnabled { get; set; }

        [Bindable]
        public partial bool IsSelected { get; set; }

        /// <summary>The file the entity was made from - a model's path, say; null for one made in the scene. An editor
        /// shows it beside the entity's name rather than in it.</summary>
        [Bindable]
        public partial string Source { get; set; }

        /// <summary>Whether an inspector shows the entity's own section open; open to begin with.</summary>
        [Bindable]
        public partial bool IsExpanded { get; set; }

        /// <summary>The entity this one hangs under; null for a root. Changed through
        /// <see cref="EntityManager.SetOwner"/> and <see cref="EntityManager.RemoveOwner"/>.</summary>
        public Entity Owner
        {
            get => owner;
            internal set
            {
                if (owner == value) return;
                var previousScene = Scene;
                var before = previousScene?.World;
                OnOwnerChanged(owner, value);
                owner = value;
                rootUid = GetRoot().rootUid;
                // Told as its other properties are, for a binding to follow; counted as changed above already.
                base.RaisePropertyChanged(nameof(Owner));
                (World ?? before)?.EntityManager.NoteOwnerChanged(this, previousScene);
                before?.Changed(UniverseChangedEventArgs.OneFrame);
                if (World != before)
                {
                    NotifyUpdated();
                }
            }
        }

        /// <summary>The world this entity is part of: its scene's; null outside any.</summary>
        public EntityWorld World => Scene?.World;

        /// <summary>The scene this entity is part of: its root's, once the root is added to one; null outside any.
        /// </summary>
        public Scene Scene => owner != null ? owner.Scene : scene;

        // A root's own scene, remembered while it hangs under an owner: the one it comes back to once it has none.
        internal Scene OwnScene => scene;

        internal void SetScene(Scene value) => scene = value;

        // The index of components the entity is in: its scene's, once it has joined.
        internal SceneComponents ComponentIndex { get; set; }

        // Which recording of its scene's changes noted it changed last.
        internal int ChangedDuringRecording { get; set; }

        /// <summary>Tells <see cref="World"/> that what it shows has changed, for one frame.</summary>
        public void NotifyUpdated() => World?.Changed(UniverseChangedEventArgs.OneFrame);

        /// <summary>Tells <see cref="World"/> that what it shows has changed, for the next <paramref name="frames"/>
        /// frames.</summary>
        public void NotifyUpdated(int frames) => World?.Changed(new UniverseChangedEventArgs(frames));

        /// <summary>Tells <see cref="World"/> that what it shows keeps changing for <paramref name="duration"/>.</summary>
        public void NotifyUpdated(TimeSpan duration) => World?.Changed(new UniverseChangedEventArgs(duration));

        /// <summary>Whether what is set on the entity now is worked out from other values of the scene: its changes are
        /// told to its world as <see cref="UniverseChangedEventArgs.IsWorkedOut"/>. Set back by whoever set it.
        /// </summary>
        public bool IsBeingWorkedOut { get; set; }

        /// <summary>How many times the entity changed: a value of it or of its components, a component added or taken off,
        /// an entity hung under it or taken from it. Only grows; compare it with a count read earlier.</summary>
        public long ChangeCount => changeCount;

        /// <summary>Tells the entity that a value of it or of one of its components changed, a component came or went, or
        /// its place did: its scene's changes and its world are told. A <see cref="Components.Component"/> tells it by
        /// itself; a component with values of its own kind - a control of the scene - calls this. Runs on every value set.
        /// </summary>
        public void NoteChanged()
        {
            // Not atomic: two changes at once may count as one, still a change.
            changeCount++;
            if (Scene is not { } own)
                return;

            own.Changes.NoteChanged(this);
            own.World?.Changed(IsBeingWorkedOut
                ? UniverseChangedEventArgs.WorkedOut
                : UniverseChangedEventArgs.OneFrame);
        }

        protected override void RaisePropertyChanged([CallerMemberName] string propertyName = "")
        {
            base.RaisePropertyChanged(propertyName);
            NoteChanged();
        }

        private void OnOwnerChanged(Entity oldOwner, Entity newOwner)
        {
            //Remove this entity from dependeciew of old parent entity
            oldOwner?.RemoveDependency(this);
            //Add current entity as dependency for its parent
            newOwner?.AddDependency(this);
            changeCount++;
            if (oldOwner != null)
                oldOwner.changeCount++;
            if (newOwner != null)
                newOwner.changeCount++;

            OwnerChanged?.Invoke(this, new OwnerChangedEventArgs(oldOwner, newOwner));
        }

        // Renamed in its world: said there, for whoever finds entities by name.
        partial void OnNameChanged(string value) => Scene?.World?.EntityManager.NoteRenamed(this);

        // Turned off, its colliders weigh on no body.
        partial void OnIsEnabledChanged(bool value) => RigidBody.ReweighAbove(Owner);

        public event EventHandler<OwnerChangedEventArgs> OwnerChanged;

        public ReadOnlyTrackingCollection<Entity> Dependencies => dependenciesReadOnly;

        public EntityComponentCollection Components => componentCollection;

        public Entity GetRoot()
        {
            if (Owner == null)
            {
                return this;
            }

            Entity root = Owner;
            bool rootFound = false;
            while (!rootFound)
            {
                if (root.Owner != null)
                {
                    root = root.Owner;
                }
                else
                {
                    rootFound = true;
                }
            }

            return root;
        }

        public Entity Get(string name)
        {
            Queue<Entity> queue = new Queue<Entity>();
            queue.Enqueue(this);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (current.Name.Equals(name, StringComparison.InvariantCultureIgnoreCase))
                {
                    return current;
                }

                foreach (var entity in current.Dependencies)
                {
                    queue.Enqueue(entity);
                }
            }
            return null;
        }

        public T GetOrCreateComponent<T>() where T : class, IComponent, new()
        {
            T component = componentCollection.Get<T>();
            if (component == null)
            {
                component = new T();
                AddComponent(component);
            }

            return component;
        }

        public void AddComponent(IComponent component)
        {
            lock (componentCollection)
            {
                // One refused - a second of its kind - is not given this entity as its owner.
                if (ContainsComponent(component.GetType()) || componentCollection.Contains(component))
                    return;

                if (component is IEntityOwner owned)
                {
                    owned.Owner = this;
                }

                var customAttribute = component.GetType().GetCustomAttributes(typeof(RequiredComponentAttribute), true);
                foreach (RequiredComponentAttribute attribute in customAttribute)
                {
                    if (!ContainsComponent(attribute.Component))
                    {
                        var required = (IComponent)Activator.CreateInstance(attribute.Component);
                        if (required is IEntityOwner entityOwner)
                        {
                            entityOwner.Owner = this;
                        }

                        if (required is IInitializable init)
                        {
                            pendingComponents.Add(init);
                        }
                        else
                        {
                            componentCollection.Add(required);
                        }
                    }
                }

                // Emptied however it ends: a component whose Initialize throws must not leave the next AddComponent to
                // add and initialize its required components a second time.
                try
                {
                    foreach (var pendingComponent in pendingComponents)
                    {
                        if (pendingComponent is IComponent pending)
                        {
                            componentCollection.Add(pending);
                        }
                        pendingComponent.Initialize();
                    }

                    componentCollection.Add(component);
                    if (component is IInitializable initializable)
                    {
                        initializable.Initialize();
                    }
                }
                finally
                {
                    pendingComponents.Clear();
                }
            }
        }

        public void RemoveComponent<T>() where T : class, IComponent
        {
            componentCollection.Remove<T>();
        }

        public void RemoveComponent(IComponent component)
        {
            componentCollection.Remove(component);
        }

        public T GetComponent<T>() where T : class, IComponent
        {
            return componentCollection.Get<T>();
        }

        public T[] GetComponents<T>() where T : class, IComponent
        {
            return componentCollection.GetAll<T>();
        }

        public bool ContainsComponent<T>() where T : class, IComponent
        {
            return componentCollection.Contains<T>();
        }

        public bool ContainsComponent(Type type)
        {
            return componentCollection.Contains(type);
        }

        public T GetComponentInParents<T>() where T : class, IComponent
        {
            return componentCollection.GetInParents<T>();
        }

        public T GetComponentInChildren<T>() where T : class, IComponent
        {
            return componentCollection.GetInChildren<T>();
        }

        public T[] GetComponentsInParents<T>() where T : class, IComponent
        {
            return componentCollection.GetAllInParents<T>();
        }

        public T[] GetComponentsInChildren<T>() where T : class, IComponent
        {
            return componentCollection.GetAllInChildren<T>();
        }

        // Where the tree changes shape: the part's colliders weigh on this entity's body, or no more, and the bodies in
        // the part stand under another scale.
        internal void AddDependency(Entity entity)
        {
            dependencies.Add(entity);
            RigidBody.ReweighAbove(this);
            RigidBody.ReweighWithin(entity);
        }

        internal void RemoveDependency(Entity entity)
        {
            dependencies.Remove(entity);
            RigidBody.ReweighAbove(this);
            RigidBody.ReweighWithin(entity);
        }

        internal void MoveDependency(Entity entity, int index)
        {
            var from = dependencies.IndexOf(entity);
            var to = Math.Clamp(index, 0, dependencies.Count - 1);
            if (from >= 0 && from != to)
            {
                dependencies.Move(from, to);
            }
        }

        internal void OnComponentChanged(IComponent oldComponent, IComponent newComponent, ComponentChangedAction action)
        {
            // A collider or a body that came or went: the body weighs anew, the component in its list or out of it. A body
            // of its own takes this entity's colliders from the body above, or gives them back.
            if (oldComponent is Collider or RigidBody || newComponent is Collider or RigidBody)
                RigidBody.ReweighAbove(this);

            if (oldComponent is RigidBody || newComponent is RigidBody)
                RigidBody.ReweighAbove(Owner);

            // A transform taken off or put on changes the scale all under it stands at.
            if (oldComponent is Transform || newComponent is Transform)
                RigidBody.ReweighAround(this);

            // Said in its world too, for whatever finds entities by their components; made only when heard.
            var world = Scene?.World?.EntityManager;
            if (ComponentsChanged != null || world is { HearsComponentsChanged: true })
            {
                var change = new EntityComponentEventArgs(this, oldComponent, newComponent, action);
                ComponentsChanged?.Invoke(this, change);
                world?.NoteComponentsChanged(change);
            }

            NoteChanged();
        }

        public event EventHandler<EntityComponentEventArgs> ComponentsChanged;

        // Rent a scratch Stack/Queue from a shared pool instead of allocating one per traversal (that was GC churn). The
        // pool hands each caller its own instance - so reentrant AND concurrent traversals are safe - and the policy clears
        // it on Return, keeping no Entity references alive in the pool.
        internal static readonly ObjectPool<Stack<Entity>> StackPool =
            new DefaultObjectPool<Stack<Entity>>(new CollectionPoolPolicy<Stack<Entity>>(s => s.Clear()));
        internal static readonly ObjectPool<Stack<Matrix4x4F>> MatrixStackPool =
            new DefaultObjectPool<Stack<Matrix4x4F>>(new CollectionPoolPolicy<Stack<Matrix4x4F>>(s => s.Clear()));
        private static readonly ObjectPool<Queue<Entity>> QueuePool =
            new DefaultObjectPool<Queue<Entity>>(new CollectionPoolPolicy<Queue<Entity>>(q => q.Clear()));

        private sealed class CollectionPoolPolicy<T> : PooledObjectPolicy<T> where T : class, new()
        {
            private readonly Action<T> _clear;
            public CollectionPoolPolicy(Action<T> clear) => _clear = clear;
            public override T Create() => new();
            public override bool Return(T obj) { _clear(obj); return true; }
        }

        public void TraverseInDepth(Action<Entity> action, bool ignoreDisabled = false)
        {
            var stack = StackPool.Get();
            try
            {
                stack.Push(this);
                while (stack.Count > 0)
                {
                    Entity current = stack.Pop();
                    if (ignoreDisabled && !current.IsEnabled) continue;
                    action(current);

                    foreach (var t in current.Dependencies.AsSpan())
                    {
                        if (t != null) stack.Push(t);
                    }
                }
            }
            finally
            {
                StackPool.Return(stack);
            }
        }

        /// <summary>Visits the entity and what is under it, depth first: <paramref name="visit"/> says whether to go under
        /// the entity it is given, so a subtree is skipped by returning false at its root.</summary>
        public void VisitInDepth(Func<Entity, bool> visit)
        {
            var stack = StackPool.Get();
            try
            {
                stack.Push(this);
                while (stack.Count > 0)
                {
                    var current = stack.Pop();
                    if (!visit(current))
                    {
                        continue;
                    }

                    foreach (var child in current.Dependencies.AsSpan())
                    {
                        if (child != null) stack.Push(child);
                    }
                }
            }
            finally
            {
                StackPool.Return(stack);
            }
        }

        public void TraverseByLayer(Action<Entity> action, bool ignoreDisabled = false)
        {
            var queue = QueuePool.Get();
            try
            {
                queue.Enqueue(this);
                while (queue.Count > 0)
                {
                    Entity current = queue.Dequeue();
                    if (ignoreDisabled && !current.IsEnabled) continue;
                    action(current);

                    foreach (var child in current.Dependencies.AsSpan())
                    {
                        if (child != null) queue.Enqueue(child);
                    }
                }
            }
            finally
            {
                QueuePool.Return(queue);
            }
        }

        public Entity Duplicate()
        {
            var entities = new Dictionary<Entity, Entity>();
            var clones = new List<(ICloneableComponent Original, IComponent Clone)>();
            var root = CopyStructure($"{Name} (1)", entities, clones);
            ResolveReferences(clones, entities);
            return root;
        }

        /// <summary>A copy of this entity and its whole tree, named as they are, each child in its place, every entity
        /// of the tree put in <paramref name="copies"/> against its copy.</summary>
        public Entity CopyTree(Dictionary<Entity, Entity> copies) => CopyTrees([this], copies)[0];

        /// <summary>Copies of <paramref name="roots"/> and their whole trees, named as they are, each child in its place,
        /// every entity put in <paramref name="copies"/> against its copy. A component naming an entity of any of the
        /// trees names its copy - a scene played on a copy of itself refers to itself only.</summary>
        public static IReadOnlyList<Entity> CopyTrees(IReadOnlyList<Entity> roots, Dictionary<Entity, Entity> copies)
        {
            ArgumentNullException.ThrowIfNull(roots);
            ArgumentNullException.ThrowIfNull(copies);
            var clones = new List<(ICloneableComponent Original, IComponent Clone)>();
            var copied = new List<Entity>(roots.Count);
            foreach (var root in roots)
            {
                copied.Add(root.CopyStructure(root.Name, copies, clones));
            }

            ResolveReferences(clones, copies);
            return copied;
        }

        private Entity CopyStructure(string rootName, Dictionary<Entity, Entity> entities,
            List<(ICloneableComponent Original, IComponent Clone)> clones)
        {
            var root = Copy(null, this, rootName);
            entities.Add(this, root);
            CloneComponents(root, this, clones);
            TraverseByLayer(current =>
            {
                if (current == this)
                {
                    return;
                }

                if (entities.TryGetValue(current.Owner, out var currentOwner))
                {
                    var entity = Copy(currentOwner, current, current.Name);
                    entities.Add(current, entity);
                    CloneComponents(entity, current, clones);
                }
            });

            return root;
        }

        private static void ResolveReferences(List<(ICloneableComponent Original, IComponent Clone)> clones,
            Dictionary<Entity, Entity> entities)
        {
            foreach (var (original, clone) in clones)
            {
                original.CloneReferences(clone, entities);
            }
        }

        private static Entity Copy(Entity owner, Entity original, string name)
        {
            return new Entity(owner, name)
            {
                IconKey = original.IconKey,
                Source = original.Source,
                Visible = original.Visible,
                IsEnabled = original.IsEnabled,
                IsExpanded = original.IsExpanded,
                IgnoreInCollisionDetection = original.IgnoreInCollisionDetection,
                Tag = original.Tag,
                IsTransient = original.IsTransient
            };
        }

        private static void CloneComponents(Entity clonedEntity, Entity originalEntity,
            List<(ICloneableComponent Original, IComponent Clone)> clones)
        {
            foreach (var component in originalEntity.Components)
            {
                if (component is Transform transform)
                {
                    transform.CloneValues(clonedEntity.Transform);
                }
                else if (component is ICloneableComponent cloneable)
                {
                    var cloned = cloneable.Clone();
                    // One that says what this entity alone is has no copy.
                    if (cloned == null)
                        continue;

                    cloneable.CloneValues(cloned);
                    clonedEntity.AddComponent(cloned);
                    clones.Add((cloneable, cloned));
                }
            }
        }

        /// <summary>
        /// Returns a string that represents the current object.
        /// </summary>
        /// <returns>
        /// A string that represents the current object.
        /// </returns>
        /// <filterpriority>2</filterpriority>
        public override string ToString() => $"{Name}: {Uid} ";

        public void Dispose()
        {
            componentCollection.Clear();
        }
    }
}
