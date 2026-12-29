using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using MessagePack;
using MessagePack.Formatters;
using MessagePack.Resolvers;
using NUnit.Framework;

namespace Adamantium.Engine.CompilerTests;

/// <summary>Holds the generated formatters of an asset file to the bytes MessagePack writes of the same types when it
/// makes their formatters itself at run time - the way every asset file was written before them.</summary>
[TestFixture]
public class AssetFormattersTests
{
    private const int NestedModels = 2;

    private static readonly MessagePackSerializerOptions MadeAtRunTime = MessagePackSerializerOptions.Standard
        .WithResolver(CompositeResolver.Create(
            [
                new MeshFormatter(),
                new ColorFormatter(),
                new WorldPositionFormatter(),
                new GenericDictionaryFormatter<string, SceneData.Image, SceneData.ImageCollection>(),
                new GenericDictionaryFormatter<string, SceneData.Controller, SceneData.ControllerCollection>(),
                new GenericDictionaryFormatter<string, SceneData.Material, SceneData.MaterialCollection>(),
                new GenericDictionaryFormatter<string, SceneData.Camera, SceneData.CameraCollection>(),
                new GenericDictionaryFormatter<string, SceneData.Light, SceneData.LightCollection>(),
                new GenericDictionaryFormatter<string, SceneData.Sampler, SceneData.SamplerCollection>(),
                new GenericDictionaryFormatter<string, SceneData.Texture, SceneData.TextureCollection>(),
                new GenericDictionaryFormatter<string, SceneData.FrameCollection, SceneData.AnimationCollection>(),
                new GenericDictionaryFormatter<string, SceneData.AnimationCollection,
                    SceneData.AnimationSetCollection>(),
                new GenericCollectionFormatter<SceneData.KeyFrame, SceneData.FrameCollection>()
            ],
            [ContractlessStandardResolver.Instance]));

    private int _number;

    [SetUp]
    public void StartNumbersAnew() => _number = 0;

    // Compressed, the same bytes may be cut into blocks at other places: they are compared unpacked.
    [Test]
    public void AModel_IsWrittenAsBefore()
    {
        var scene = (SceneData)Filled(typeof(SceneData), 0);
        var compressed = MadeAtRunTime.WithCompression(MessagePackCompression.Lz4BlockArray);
        var before = MessagePackSerializer.Serialize(scene, compressed);

        var written = SceneDataSerializer.Serialize(scene);

        Assert.That(written, Has.Length.EqualTo(before.Length));
        Assert.That(MessagePackSerializer.ConvertToJson(written, compressed),
            Is.EqualTo(MessagePackSerializer.ConvertToJson(before, compressed)));
        var read = MessagePackSerializer.Deserialize<SceneData>(written, compressed);
        Assert.That(MessagePackSerializer.Serialize(read, MadeAtRunTime),
            Is.EqualTo(MessagePackSerializer.Serialize(scene, MadeAtRunTime)));
    }

    [Test]
    public void AModelWrittenBefore_IsReadWhole()
    {
        var scene = (SceneData)Filled(typeof(SceneData), 0);
        var written = MessagePackSerializer.Serialize(scene, MadeAtRunTime);

        var read = SceneDataSerializer.Deserialize(written);

        Assert.That(MessagePackSerializer.Serialize(read, MadeAtRunTime), Is.EqualTo(written));
    }

    [Test]
    public void AModelOfNothing_IsWrittenAsBefore()
    {
        var scene = new SceneData { Models = null, Units = null, Images = null, Clips = null, Scenes = null };
        var before = MadeAtRunTime.WithCompression(MessagePackCompression.Lz4BlockArray);

        Assert.That(SceneDataSerializer.Serialize(scene), Is.EqualTo(MessagePackSerializer.Serialize(scene, before)));
    }

    [Test]
    public void EditsOfAModel_AreWrittenAsBefore_AndReadWhole()
    {
        var edits = (ModelEdits)Filled(typeof(ModelEdits), 0);
        var written = MessagePackSerializer.Serialize(edits, MadeAtRunTime);

        Assert.That(ModelEditsSerializer.Serialize(edits), Is.EqualTo(written));
        Assert.That(ModelEditsSerializer.Serialize(ModelEditsSerializer.Deserialize(written)), Is.EqualTo(written));
    }

    [Test]
    public void TheImportSourceOfAnAsset_IsWrittenAsBefore()
    {
        var source = (AssetSource)Filled(typeof(AssetSource), 0);
        var written = MessagePackSerializer.Serialize(source, MadeAtRunTime);
        using var file = new MemoryStream();
        new AssetFile { Source = source, Body = [1] }.WriteTo(file);

        Assert.That(file.ToArray().AsSpan().IndexOf(written), Is.GreaterThan(0));
    }

    [Test]
    public void AMemberThisEngineDoesNotKnow_IsPassedOver()
    {
        var written = MessagePackSerializer.Serialize(
            new Dictionary<string, object> { ["FromTheFuture"] = new[] { 1, 2, 3 }, ["Name"] = "Known" },
            ContractlessStandardResolver.Options);

        Assert.That(SceneDataSerializer.Deserialize(written).Name, Is.EqualTo("Known"));
    }

    // One of the type with something of its own in everything it holds, told apart by a running number.
    private object Filled(Type type, int models)
    {
        _number++;
        if (Nullable.GetUnderlyingType(type) is { } value)
        {
            return Filled(value, models);
        }

        if (type == typeof(string))
        {
            return $"text {_number}";
        }

        if (type == typeof(bool))
        {
            return true;
        }

        if (type == typeof(DateTime))
        {
            return new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(_number);
        }

        if (type.IsEnum)
        {
            return Enum.GetValues(type).Cast<object>().Last();
        }

        if (type.IsPrimitive)
        {
            return Convert.ChangeType(_number % 100, type);
        }

        if (type == typeof(Mesh))
        {
            return FilledMesh();
        }

        if (type == typeof(WorldPosition))
        {
            return new WorldPosition(_number + 0.25, -_number, _number * 1e12);
        }

        if (type.IsArray)
        {
            var array = Array.CreateInstance(type.GetElementType(), 2);
            array.SetValue(Filled(type.GetElementType(), models), 0);
            array.SetValue(Filled(type.GetElementType(), models), 1);
            return array;
        }

        var result = Activator.CreateInstance(type);
        if (result is IDictionary dictionary)
        {
            var held = ArgumentsOf(type, typeof(Dictionary<,>));
            dictionary[Filled(held[0], models)] = Filled(held[1], models);
            dictionary[Filled(held[0], models)] = Filled(held[1], models);
            return result;
        }

        if (result is IList list)
        {
            list.Clear();
            var held = ArgumentsOf(type, typeof(List<>))[0];
            // A model holds models: they end somewhere.
            if (held != typeof(SceneData.Model) || models < NestedModels)
            {
                list.Add(Filled(held, models + 1));
                list.Add(Filled(held, models + 1));
            }

            return result;
        }

        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            field.SetValue(result, Filled(field.FieldType, models));
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.SetMethod is { IsPublic: true } && property.GetIndexParameters().Length == 0
                && !property.IsDefined(typeof(IgnoreMemberAttribute)))
            {
                property.SetValue(result, Filled(property.PropertyType, models));
            }
        }

        return result;
    }

    private static Type[] ArgumentsOf(Type type, Type collection)
    {
        var current = type;
        while (!current.IsGenericType || current.GetGenericTypeDefinition() != collection)
        {
            current = current.BaseType;
        }

        return current.GetGenericArguments();
    }

    private Mesh FilledMesh()
    {
        var mesh = new Mesh(PrimitiveType.TriangleList) { MaterialID = "material" };
        mesh.SetPoints([new Vector3<double>(0, 0, 0), new Vector3<double>(1, 0, 0), new Vector3<double>(0, 1, 0)]);
        mesh.SetIndices([0, 1, 2]);
        mesh.SetColors([Colors.White, Colors.Red, Colors.Blue]);
        mesh.Extra = (ExtraData)Filled(typeof(ExtraData), 0);
        mesh.SetAttribute("extra", new VertexAttribute { Components = 1, Values = [1, 2, 3] });
        mesh.VariantMaterials = new Dictionary<int, string> { [3] = "variant" };
        return mesh;
    }
}
