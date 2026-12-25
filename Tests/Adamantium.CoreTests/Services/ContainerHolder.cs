using Adamantium.Core.DependencyInjection;

namespace Adamantium.CoreTests.Services;

/// <summary>Holds the container itself where a service can reach it - not the resolver a constructor is given.</summary>
public class ContainerHolder
{
    public IDependencyResolver Resolver { get; set; }
}
