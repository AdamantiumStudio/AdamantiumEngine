namespace Adamantium.ECS.Components;

// What is on the camera's lens: water drops, which the scene's drawing shows over what the camera sees.
public partial class Camera
{
    /// <summary>How many times the lens has been wet (<see cref="WetLens"/>): the scene's drawing starts fresh drops,
    /// running down and drying, each time it grows.</summary>
    public int LensWettings { get; private set; }

    /// <summary>Wets the lens: fresh drops on it, running down and drying over a few seconds. What makes them - water
    /// the camera comes up out of, rain - asks the project's graphics first (<see cref="ProjectGraphics"/>).</summary>
    public void WetLens() => LensWettings++;
}
