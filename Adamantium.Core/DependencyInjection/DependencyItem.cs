using System;
using System.Reflection;

namespace Adamantium.Core.DependencyInjection
{
    internal class DependencyItem
    {
        public DependencyItem(LifeTimeVariant lifeTime, Type implementation, object instance, string name, bool automatic)
        {
            LifeTime = lifeTime;
            Automatic = automatic;
            ImplementationType = implementation;
            Given = instance;
            Instance = instance;
            RegistryName = name;
        }
        
        /// <summary>Its own: another registration of the same service keeps the lifetime it was registered with.</summary>
        public LifeTimeVariant LifeTime { get; }

        /// <summary>Registered by the container itself for a type asked for but never registered; a registration
        /// made for that type replaces it.</summary>
        public bool Automatic { get; }

        public Type ImplementationType { get; set; }
        
        public ConstructorInfo Ctor { get; set; }

        /// <summary>The instance it was registered with; null for one registered by type, made when first asked for.
        /// </summary>
        public object Given { get; }

        private volatile object _instance;

        // Read without a lock once made: see DependencyInjectionDetails.GetDependency.
        public object Instance
        {
            get => _instance;
            set => _instance = value;
        }
        
        public string RegistryName { get; set; }

        /// <summary>The managed id of the thread making this singleton now, 0 when none is (see
        /// AdamantiumDependencyContainer.EnterToMake).</summary>
        public int MadeBy { get; set; }
    }
}