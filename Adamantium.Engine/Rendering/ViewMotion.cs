using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>How a view saw the frame being drawn and the one before it, for what moves by itself to tell how far it
/// went on the screen. Places are taken from the eye of the frame being drawn.</summary>
/// <param name="ViewProjection">How the frame is seen, with no shift of a part of a pixel.</param>
/// <param name="PreviousViewProjection">How the one before was seen from its own eye, with no shift either.</param>
/// <param name="EyeMoved">What is added to a place that did not move to take it from the eye of the frame
/// before.</param>
public readonly record struct ViewMotion(
    Matrix4x4F ViewProjection, Matrix4x4F PreviousViewProjection, Vector3F EyeMoved);
