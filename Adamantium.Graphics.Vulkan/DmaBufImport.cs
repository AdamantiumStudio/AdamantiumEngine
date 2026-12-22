namespace Adamantium.Graphics.Vulkan;

/// <summary>The device's answer to a <see cref="DmaBufImportQuery"/>: whether it imports such an image from a DMA-BUF, in
/// how many planes, and up to what size.</summary>
internal readonly record struct DmaBufImport(bool Importable, int PlaneCount, uint MaxWidth, uint MaxHeight);
