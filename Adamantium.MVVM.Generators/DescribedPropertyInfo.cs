namespace Adamantium.MVVM.Generators;

/// <summary>A property the generator describes. <paramref name="ReflectedType"/> is its type where a path that goes on
/// into the value needs that type's members told of by name, empty elsewhere.</summary>
internal sealed record DescribedPropertyInfo(string Name, string Type, string ReflectedType, bool CanGet, bool CanSet,
    bool IsInit);
