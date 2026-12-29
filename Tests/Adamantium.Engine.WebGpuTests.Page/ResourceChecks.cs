using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Buffer = Adamantium.Graphics.Buffer;
using Image = Adamantium.Imaging.Image;

namespace Adamantium.Engine.WebGpuTests.Page;

/// <summary>Buffers and textures of the engine on WebGPU: what is written into them is what is read back.</summary>
internal sealed class ResourceChecks(IMainGraphicsDevice main)
{
    private readonly IGraphicsDevice _device = main.CreateRenderDevice();

    public Task TheCard_IsNamed_WithItsLimits()
    {
        Expect(main.GraphicsAdapter.Name.Length > 0, "a name");
        Expect(main.GraphicsAdapter.MaxTextureDimension2D >= 8192, "textures of 8192");
        Expect(_device.Adapter == main.GraphicsAdapter, "the device's own adapter");
        return Task.CompletedTask;
    }

    public async Task ABufferWithAnAddress_HoldsWhatWasWritten_WhereItWasWritten()
    {
        using var first = Buffer.New(_device, new uint[] { 1, 2, 3, 4, 5 }, BufferUsageFlags.StorageBuffer);
        using var second = Buffer.New(_device, new uint[] { 6, 7 }, BufferUsageFlags.StorageBuffer);

        second.SetData(new uint[] { 8 }, offsetInBytes: 4);

        Expect(first.GetDeviceAddress() != 0 && first.GetDeviceAddress() % 16 == 0, "an address a shader aligns to");
        Expect(second.GetDeviceAddress() >= first.GetDeviceAddress() + first.TotalSize, "a place of its own");
        ExpectSame<uint>([1, 2, 3, 4, 5], await first.GetDataAsync<uint>(), "the first");
        ExpectSame<uint>([6, 8], await second.GetDataAsync<uint>(), "the second");
    }

    public async Task DeviceMemoryThatGrows_HoldsWhatWasWrittenBefore()
    {
        using var small = Buffer.New(_device, new uint[] { 11, 12 }, BufferUsageFlags.StorageBuffer);
        var address = small.GetDeviceAddress();
        var before = main.MemoryBlockBytes;
        var words = new uint[2 << 20];
        for (var i = 0; i < words.Length; i++) words[i] = (uint)i;

        using var large = Buffer.New(_device, words, BufferUsageFlags.StorageBuffer);

        Expect(main.MemoryBlockBytes > before, "more memory");
        Expect(small.GetDeviceAddress() == address, "the same address");
        ExpectSame<uint>([11, 12], await small.GetDataAsync<uint>(), "the small one");
        ExpectSame(words, await large.GetDataAsync<uint>(), "the large one");
    }

    public Task MemoryGivenBack_IsTakenAgain()
    {
        var buffers = new List<IBuffer>();
        for (var i = 0; i < 3; i++)
        {
            buffers.Add(Buffer.New(_device, 1000, BufferUsageFlags.StorageBuffer));
        }

        var first = buffers[0].GetDeviceAddress();
        buffers[0].Dispose();
        buffers[2].Dispose();
        buffers[1].Dispose();
        using var whole = Buffer.New(_device, 3000, BufferUsageFlags.StorageBuffer);

        Expect(whole.GetDeviceAddress() == first, "the ranges joined into one");
        return Task.CompletedTask;
    }

    public async Task ABufferWithoutAnAddress_OfAnOddLength_ComesBack()
    {
        using var indices = Buffer.New(_device, new ushort[] { 0, 1, 2, 2, 3 }, BufferUsageFlags.IndexBuffer);

        ExpectSame<ushort>([0, 1, 2, 2, 3], await indices.GetDataAsync<ushort>(), "the indices");
        ExpectRefused<InvalidOperationException>(() => indices.GetDeviceAddress(), "its address");
        ExpectRefused<NotSupportedException>(() => indices.SetData(new ushort[] { 9 }, offsetInBytes: 2), "a half");

        using var even = Buffer.New(_device, new ushort[] { 1, 2, 3, 4 }, BufferUsageFlags.IndexBuffer);
        ExpectRefused<NotSupportedException>(() => even.SetData(new ushort[] { 9, 9, 9 }), "three of four");
        ExpectRefused<NotSupportedException>(() => even.SetDataAside(new ushort[] { 9, 9, 9 }), "three aside");
        ExpectSame<ushort>([1, 2, 3, 4], await even.GetDataAsync<ushort>(), "the four");
    }

    public async Task DataSetAside_IsThere()
    {
        using var buffer = Buffer.New<uint>(_device, 3, BufferUsageFlags.StorageBuffer);

        buffer.SetDataAside(new uint[] { 21, 22, 23 });

        ExpectSame<uint>([21, 22, 23], await buffer.GetDataAsync<uint>(), "the data");
    }

    public async Task ATexture_ComesBack_ThoughItsRowsAreNotAsLongAsWebGpuCopies()
    {
        var pixels = Pixels(3 * 2 * 4);
        using var texture = Texture.CreateFrom(_device, Description(3, 2), pixels);

        using var image = await texture.ToImageAsync();

        ExpectSame(pixels, Bytes(image), "the pixels");
    }

    public async Task ALayerOfAnArray_ComesBack_AndARectangleOfItIsRewritten()
    {
        byte[][] layers = [Pixels(4 * 4 * 4), new byte[4 * 4 * 4]];
        using var texture = Texture.CreateArrayFrom(_device, Description(4, 4) with { ArrayLayers = 2 }, layers);
        byte[] patch = [1, 2, 3, 4, 5, 6, 7, 8];

        _device.UpdateTextureRegions(texture, [new TextureRegionUpdate(1, 0, 2, 3, 2, 1, patch)]);

        patch.CopyTo(layers[1], (3 * 4 + 2) * 4);
        using var first = await texture.ToImageAsync();
        using var second = await texture.ToImageAsync(1);
        ExpectSame(layers[0], Bytes(first), "the first layer");
        ExpectSame(layers[1], Bytes(second), "the second layer");
        ExpectRefused<ArgumentOutOfRangeException>(
            () => _device.UpdateTextureRegions(texture, [new TextureRegionUpdate(2, 0, 0, 0, 2, 1, patch)]),
            "a layer it has not");
    }

    public async Task SmallerLevels_AreMadeOfTheFirst()
    {
        var pixels = new byte[4 * 4 * 4];
        for (var i = 0; i < 16; i++)
        {
            // The left half red, the right one blue, all opaque.
            pixels[i * 4 + (i % 4 < 2 ? 0 : 2)] = 200;
            pixels[i * 4 + 3] = 255;
        }

        using var texture = Texture.CreateFrom(_device, Description(4, 4) with { MipLevels = 3 }, pixels);

        using var half = await texture.ToImageAsync(level: 1);
        using var last = await texture.ToImageAsync(level: 2);
        ExpectSame<byte>([200, 0, 0, 255, 0, 0, 200, 255, 200, 0, 0, 255, 0, 0, 200, 255], Bytes(half), "the half");
        ExpectSame<byte>([100, 0, 100, 255], Bytes(last), "the last");
    }

    public async Task ALevelAsATextureOfItsOwn_AndACopyOfTheWhole()
    {
        var pixels = Pixels(4 * 4 * 4);
        var description = Description(4, 4) with { MipLevels = 3 };
        using var texture = Texture.CreateFrom(_device, description, pixels);
        using var copy = Texture.New(_device, description with
        {
            Usage = TextureUsage.Sampled | TextureUsage.CopyDestination | TextureUsage.CopySource
        });

        texture.Implementation.CopyLayersTo(copy, 1, TextureLayout.ShaderRead);

        var level = texture.GetLevelTexture(1);
        using var whole = await copy.ToImageAsync();
        using var expected = await texture.ToImageAsync(level: 2);
        using var last = await copy.ToImageAsync(level: 2);
        using var second = await texture.ToImageAsync(level: 1);
        using var alone = await level.ToImageAsync();
        Expect(level is { Width: 2, Height: 2 }, "the level's size");
        ExpectSame(Bytes(second), Bytes(alone), "the level");
        ExpectSame(pixels, Bytes(whole), "the copy");
        ExpectSame(Bytes(expected), Bytes(last), "its last level");
        ExpectRefused<ArgumentException>(
            () => _device.UpdateTextureRegions(level, [new TextureRegionUpdate(0, 0, 0, 0, 1, 1, new byte[4])]),
            "a write through a level");
    }

    public Task WhatADrawingNeeds_IsMade()
    {
        using var target = RenderTarget.New(_device, 16, 16, MSAALevel.X4, SurfaceFormat.R8G8B8A8.UNorm);
        using var depth = DepthStencilBuffer.New(_device, 16, 16, DepthFormat.Depth32Stencil8X24, MSAALevel.X4);
        using var read = DepthStencilBuffer.NewReadable(_device, 16, 16, PixelFormat.D32_SFLOAT_S8_UINT);
        using var cube = Texture.New(_device, Description(8, 8) with
        {
            Dimension = TextureDimension.TextureCube, ArrayLayers = 6, Usage = TextureUsage.Sampled
        });

        Expect(target.ResolveTexture != target, "a texture to resolve into");
        Expect(read.DepthTexture != null, "the depth alone");
        Expect(main.ImageBytes > 16 * 16 * 4 * 4, "the bytes counted");
        ExpectRefused<NotSupportedException>(
            () => _device.CreateRenderTarget(16, 16, MSAALevel.X8, SurfaceFormat.R8G8B8A8.UNorm), "8 samples");
        return Task.CompletedTask;
    }

    public async Task WhatABrowserCannotDo_SaysWhatDoesInstead()
    {
        using var many = RenderTarget.New(_device, 4, 4, MSAALevel.X4, SurfaceFormat.R8G8B8A8.UNorm);
        using var depth = DepthStencilBuffer.New(_device, 4, 4, DepthFormat.Depth24Stencil8, MSAALevel.None);
        await ExpectRefusedAsync<NotSupportedException>(many.ToImageAsync, "reading many samples");
        await ExpectRefusedAsync<NotSupportedException>(depth.ToImageAsync, "reading depth with stencil");
        ExpectRefused<NotSupportedException>(() => Texture.New(_device, Description(8, 1) with
        {
            Dimension = TextureDimension.Texture1D, MipLevels = 2
        }), "levels of one dimension");
        ExpectRefused<NotSupportedException>(() =>
        {
            using var volume = Texture.New(_device, Description(4, 4) with
            {
                Dimension = TextureDimension.Texture3D, Depth = 4, MipLevels = 2
            });
            volume.Implementation.FillMipmaps();
        }, "levels of a volume");

        using var buffer = Buffer.New(_device, new uint[] { 1 }, BufferUsageFlags.StorageBuffer,
            BufferMemoryUsage.UploadFromCpuToGpu);
        using var texture = Texture.CreateFrom(_device, Description(1, 1), new byte[4]);

        ExpectRefused<NotSupportedException>(() => buffer.MapMemory(), "mapping");
        ExpectRefused<NotSupportedException>(() => texture.ToImage(), "reading at once");
        ExpectRefused<NotSupportedException>(
            () => _device.CreateTexture(Description(1, 1) with { Format = PixelFormat.R8G8B8_UNORM }, new byte[3]),
            "a format WebGPU lacks");
    }

    public async Task MemoryRefused_IsTold_AndTheNextIsGiven()
    {
        main.RefuseMemory(1);

        ExpectRefused<OutOfDeviceMemoryException>(() => Buffer.New(_device, 16, BufferUsageFlags.StorageBuffer),
            "the memory");

        using var buffer = Buffer.New(_device, new uint[] { 5 }, BufferUsageFlags.StorageBuffer);
        ExpectSame<uint>([5], await buffer.GetDataAsync<uint>(), "the next one");
    }

    public Task ResourcesLeft_GoWithTheirDevice()
    {
        var device = main.CreateRenderDevice();
        var buffer = Buffer.New(device, 16, BufferUsageFlags.StorageBuffer);

        main.RemoveDevice(device);

        Expect(buffer.IsDisposed, "the buffer disposed");
        Expect(!main.GraphicsDevices.Contains(device), "the device off the list");
        return Task.CompletedTask;
    }

    private static TextureDescription Description(uint width, uint height) => new()
    {
        Width = width, Height = height, Depth = 1, Dimension = TextureDimension.Texture2D, ArrayLayers = 1,
        MipLevels = 1, Format = SurfaceFormat.R8G8B8A8.UNorm, Samples = MSAALevel.None, Usage = TextureUsage.CopySource,
        ImageAspect = TextureAspects.Color, DesiredImageLayout = TextureLayout.ShaderRead
    };

    private static byte[] Pixels(int length)
    {
        var pixels = new byte[length];
        for (var i = 0; i < length; i++) pixels[i] = (byte)(i * 7 + 3);
        return pixels;
    }

    private static unsafe byte[] Bytes(Image image) =>
        new ReadOnlySpan<byte>((void*)image.DataPointer, (int)image.TotalSizeInBytes).ToArray();

    private static void Expect(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Not so: " + what);
    }

    private static void ExpectSame<T>(T[] expected, T[] actual, string what)
    {
        if (expected.AsSpan().SequenceEqual(actual)) return;

        throw new InvalidOperationException($"{what}: {Text(actual)} instead of {Text(expected)}");

        static string Text(T[] items) => string.Join(", ", items.Take(24));
    }

    private static async Task ExpectRefusedAsync<T>(Func<uint, uint, Task<Image>> read, string what) where T : Exception
    {
        try
        {
            using var image = await read(0, 0);
        }
        catch (T)
        {
            return;
        }

        throw new InvalidOperationException("Not refused: " + what);
    }

    private static void ExpectRefused<T>(Action action, string what) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }

        throw new InvalidOperationException("Not refused: " + what);
    }
}
