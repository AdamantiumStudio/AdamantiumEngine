namespace Adamantium.ECS.Components;

/// <summary>A <see cref="ComponentSettingsList{T}"/> of whatever settings.</summary>
internal interface IComponentSettingsList
{
    /// <summary>Takes on the values of the items of <paramref name="other"/>, a list of the same settings, one by one,
    /// with as many items as it has.</summary>
    void CopyFrom(IComponentSettingsList other);
}
