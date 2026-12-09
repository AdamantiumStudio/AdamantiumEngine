using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Adamantium.Core.DependencyInjection
{
    internal class DependencyInjectionDetails
    {
        // Replaced, never changed in place: a resolve reads the items while another thread registers one.
        private volatile DependencyItem[] _items = [];

        public DependencyInjectionDetails(LifeTimeVariant lifeTimeVariant)
        {
            LifeTimeVariant = lifeTimeVariant;
        }
        
        public LifeTimeVariant LifeTimeVariant { get; }

        public bool AlreadyExists(Type implementation, object instance, string name = "")
        {
            var contains = _items
                .FirstOrDefault(x => x.ImplementationType == implementation && x.Given == instance && x.RegistryName == name);

            return contains != null;
        }

        /// <summary>Adds a registration; the container's registration lock keeps two from adding at once.</summary>
        public void AddDependency(Type implementation, object instance, string name = "")
        {
            if (AlreadyExists(implementation, instance, name)) throw new ArgumentException($"{implementation.Name} already registered");

            var item = new DependencyItem(implementation, instance, name);
            //If there are no instance, we should find constructor, which we will use to create an instance
            if (instance == null)
            {
                var constructors = implementation.GetConstructors().ToList();

                if (constructors.Count > 1)
                {
                    var ctor = constructors.FirstOrDefault(x => x.GetCustomAttribute<DependencyConstructorAttribute>() != null);
                    if (ctor != null)
                    {
                        item.Ctor = ctor;
                    }
                    else
                    {
                        throw new ArgumentException($"you should mark corresponding constructor for {implementation.Name}");                        
                    }
                }
                else
                {
                    item.Ctor = constructors.FirstOrDefault();
                }
            }
            _items = [.. _items, item];
        }

        public object GetDependency(AdamantiumDependencyContainer container, Type type, string name,
            HashSet<Type> resolving)
        {
            DependencyItem item = _items.FirstOrDefault(x => x.RegistryName == name);

            if (item == null) throw new ArgumentException($"Cannot resolve {type.Name} because its not registered");

            switch (LifeTimeVariant)
            {
                case LifeTimeVariant.Transient:
                    return Create(container, item, resolving);
                case LifeTimeVariant.Singleton:
                    if (item.Instance is { } made) return made;

                    // Made once, however many threads ask at once: the rest wait for it. Chains waiting on each
                    // other's singletons in a ring are a circular dependency, reported rather than waited on.
                    container.EnterToMake(item);
                    try
                    {
                        return item.Instance ??= Create(container, item, resolving);
                    }
                    finally
                    {
                        container.LeaveMade(item);
                    }
                default:
                    throw new NotSupportedException();
            }
        }

        private static object Create(AdamantiumDependencyContainer container, DependencyItem item,
            HashSet<Type> resolving)
        {
            var parameters = new List<object>();
            ConstructionResolver given = null;
            if (item.Ctor != null)
            {
                foreach (var parameter in item.Ctor.GetParameters())
                {
                    // The container resolves the dependency, handling an alias redirect, the auto-register
                    // fallback, or a strict-mode throw - see AdamantiumDependencyContainer.Resolve.
                    var resolved = container.Resolve(parameter.ParameterType, "", resolving);
                    if (ReferenceEquals(resolved, container) && parameter.ParameterType.IsInterface)
                    {
                        resolved = given ??= new ConstructionResolver(container, resolving);
                    }

                    parameters.Add(resolved);
                }
            }

            try
            {
                return Activator.CreateInstance(item.ImplementationType, parameters.ToArray());
            }
            finally
            {
                given?.Close();
            }
        }
        
    }
}