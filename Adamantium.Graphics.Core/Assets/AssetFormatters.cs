using System.Collections.Generic;
using Adamantium.Core.Serialization;
using Adamantium.Graphics.Core.Models;
using MessagePack;
using MessagePack.Resolvers;

namespace Adamantium.Graphics.Core.Assets;

/// <summary>Writes and reads what an <see cref="AssetFile"/> holds: a model, its edits and where the asset was imported
/// from.</summary>
// The numbered names are held by a mesh, whose formatter is written by hand and tells of nothing it holds.
[GeneratedFormatters(typeof(SceneData), typeof(ModelEdits), typeof(AssetSource), typeof(Dictionary<int, string>),
    WrittenByHand = [typeof(MeshFormatter), typeof(ColorFormatter)])]
internal sealed partial class AssetFormatters
{
    /// <summary>How every section of an asset file is written, whatever it holds.</summary>
    public static readonly MessagePackSerializerOptions Options = MessagePackSerializerOptions.Standard.WithResolver(
        CompositeResolver.Create(BuiltinResolver.Instance, new AssetFormatters()));
}
