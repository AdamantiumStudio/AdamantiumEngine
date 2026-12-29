using System;
using System.Threading.Tasks;
using Adamantium.Imaging;

namespace Adamantium.Graphics;

public partial class Texture
{
    public Image ToImage(uint layer = 0, uint level = 0)
    {
        var image = NewImageOf(level);
        CopyTo(image, layer, level);
        Implementation.ReleaseReadBackBuffer();
        return image;
    }

    public async Task<Image> ToImageAsync(uint layer = 0, uint level = 0)
    {
        var image = NewImageOf(level);
        try
        {
            RefusePlanes("read back");
            await Implementation.CopyToAsync(image, layer, level);
        }
        catch
        {
            image.Dispose();
            throw;
        }

        Implementation.ReleaseReadBackBuffer();
        return image;
    }

    public void CopyTo(Image destination, uint layer = 0, uint level = 0)
    {
        RefusePlanes("read back");
        Implementation.CopyTo(destination, layer, level);
    }

    private Image NewImageOf(uint level)
    {
        if (level >= _description.MipLevels)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level,
                $"The texture has {_description.MipLevels} mip levels.");
        }

        return Image.New2D(Math.Max(1, Width >> (int)level), Math.Max(1, Height >> (int)level), 1, _description.Format);
    }
}
