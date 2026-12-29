using System.ComponentModel;
using System.Xml.Serialization;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;

namespace Adamantium.Engine.Scenes;

/// <summary>A camera of a scene, described whole: no file holds it. Its rotation is which way it faces, as for every
/// other entry; one that follows something stands in it (<see cref="ScenePlacement.Parent"/>) and has a third-person
/// <see cref="Type"/>.</summary>
public sealed class SceneCamera : ScenePlacement
{
    /// <summary>How it moves: free, first-person, third-person…</summary>
    [XmlIgnore]
    public CameraType Type { get; set; } = CameraType.Free;

    [XmlAttribute]
    public CameraProjectionType Projection { get; set; } = CameraProjectionType.Perspective;

    /// <summary>The field of view of a perspective camera, in degrees.</summary>
    [XmlAttribute]
    public float FieldOfView { get; set; } = 45;

    [XmlAttribute]
    public float Near { get; set; } = 0.1f;

    /// <summary>How far a third-person camera stands from the middle of what it follows, in meters; 0 for a camera of
    /// another kind, or one that frames what it follows itself.</summary>
    [XmlAttribute]
    public double Distance { get; set; }

    /// <summary>Whether a camera locked behind what it follows swings back behind on its own in a game.</summary>
    [XmlAttribute]
    public bool ReturnsOnItsOwn { get; set; } = true;

    [XmlAttribute]
    public bool IsGameCamera { get; set; }

    /// <summary>How far a perspective camera sees; infinitely far (<c>INF</c> in the file) unless told otherwise.
    /// </summary>
    [XmlAttribute]
    public float Far { get; set; } = float.PositiveInfinity;

    /// <summary>How much of the world an orthographic camera takes in, along each axis.</summary>
    [XmlIgnore]
    public Vector2F OrthoScale { get; set; } = Vector2F.One;

    [XmlAttribute("Type"), EditorBrowsable(EditorBrowsableState.Never)]
    public string TypeText
    {
        get => Type.ToString();
        set => Type = CameraType.Parse(value);
    }

    [XmlAttribute("OrthoScale"), EditorBrowsable(EditorBrowsableState.Never)]
    public string OrthoScaleText
    {
        get => SceneText.Format(OrthoScale);
        set => OrthoScale = Vector2F.Parse(value);
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeOrthoScaleText() => Projection == CameraProjectionType.Ortho;

    public bool ShouldSerializeDistance() => Distance > 0;

    public bool ShouldSerializeReturnsOnItsOwn() => !ReturnsOnItsOwn;

    public bool ShouldSerializeIsGameCamera() => IsGameCamera;
}
