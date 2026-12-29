namespace Adamantium.ECS.Components;

/// <summary>Copies settings of whatever type.</summary>
public static class ComponentSettingsCopy
{
    /// <summary>A copy of <paramref name="settings"/> and of the parts they have, to change apart from them.</summary>
    public static T Copy<T>(this T settings) where T : ComponentSettings => (T)settings.MakeCopy();
}
