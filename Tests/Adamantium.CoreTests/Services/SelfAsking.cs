using Adamantium.Core.DependencyInjection;

namespace Adamantium.CoreTests.Services
{
    /// <summary>A singleton whose constructor asks the held container for itself: a new chain on the same thread.</summary>
    public class SelfAsking
    {
        public SelfAsking(ContainerHolder holder)
        {
            holder.Resolver.Resolve<SelfAsking>();
        }
    }
}
