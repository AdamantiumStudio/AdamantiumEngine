using System;
using System.IO;
using Adamantium.Graphics.Core.Assets;
using MessagePack;
using Serilog;

namespace Adamantium.Graphics.Core.Models;

/// <summary>
/// (De)serializes a <see cref="SceneData"/> graph - the body of a baked model (.aemf, an <see cref="AssetFile"/>) -
/// by the formatters <see cref="AssetFormatters"/> has, a <see cref="Mesh"/> by its own. Back-references skipped
/// during serialization (Model.Parent) and the mesh lookup tables are restored via
/// <see cref="SceneData.RebuildHierarchy"/> after deserialization.
/// </summary>
public static class SceneDataSerializer
{
    private static readonly MessagePackSerializerOptions Options =
        AssetFormatters.Options.WithCompression(MessagePackCompression.Lz4BlockArray);

    public static byte[] Serialize(SceneData scene) => MessagePackSerializer.Serialize(scene, Options);

    public static void Serialize(Stream stream, SceneData scene) =>
        MessagePackSerializer.Serialize(stream, scene, Options);

    public static SceneData Deserialize(byte[] data)
    {
        var scene = MessagePackSerializer.Deserialize<SceneData>(data, Options);
        scene?.RebuildHierarchy();
        return scene;
    }

    public static SceneData Deserialize(Stream stream)
    {
        var scene = MessagePackSerializer.Deserialize<SceneData>(stream, Options);
        scene?.RebuildHierarchy();
        return scene;
    }

    /// <summary>Reads the model of the baked model file at <paramref name="path"/>. Throws
    /// <see cref="AssetFormatException"/> when this engine does not read the file or the model in it. Edits that cannot be
    /// read are left out, logged.</summary>
    public static SceneData ReadAssetFile(string path)
    {
        var file = AssetFile.Read(path, AssetFileSection.Body);
        var body = file.Body ?? throw new AssetFormatException($"{path}: the file holds no model; import its source again");
        SceneData scene;
        try
        {
            scene = Deserialize(body);
        }
        catch (MessagePackSerializationException exception)
        {
            throw new AssetFormatException($"{path}: its model cannot be read; import its source again", exception);
        }

        if (scene != null && (file.Sections & AssetFileSection.Edits) != 0)
        {
            try
            {
                var edits = AssetFile.Read(path, AssetFileSection.Edits).Edits;
                scene.Edits = edits == null ? null : ModelEditsSerializer.Deserialize(edits);
            }
            catch (Exception exception) when (exception is AssetFormatException or IOException)
            {
                Log.Logger.Warning(exception, "The edits made to {Model} cannot be read; it is built without them", path);
            }
        }

        return scene;
    }
}
