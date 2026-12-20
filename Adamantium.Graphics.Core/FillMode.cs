namespace Adamantium.Graphics.Core;

/// <summary>How a triangle is rasterized: filled, as its edges or as its corners; values match VkPolygonMode.</summary>
public enum FillMode
{
    Solid = 0,
    Wireframe = 1,
    Points = 2
}
