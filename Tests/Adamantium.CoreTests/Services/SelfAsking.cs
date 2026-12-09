using Adamantium.Core.DependencyInjection;

namespace Adamantium.CoreTests.Services
{
    /// <summary>The container itself, kept where a service can reach it - not the resolver a constructor is given.</summary>
    public class KeptContainer
    {
        public IDependencyResolver Resolver { get; set; }
    }

    /// <summary>A singleton whose constructor asks the kept container for itself: a new chain on the same thread.</summary>
    public class SelfAsking
    {
        public SelfAsking(KeptContainer kept)
        {
            kept.Resolver.Resolve<SelfAsking>();
        }
    }
}
