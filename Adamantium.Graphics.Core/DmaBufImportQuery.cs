using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Core;

/// <summary>What <see cref="GraphicsAdapter.ImportsDmaBuf"/> asks the device of once: an image of a format, used one
/// way, laid out by a DRM format modifier.</summary>
internal readonly record struct DmaBufImportQuery(Format Format, ImageUsageFlagBits Usage, ulong Modifier);
