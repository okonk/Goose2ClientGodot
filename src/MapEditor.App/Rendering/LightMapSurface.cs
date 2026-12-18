using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace MapEditor.App.Rendering;

internal sealed class LightMapSurface
{
    private WriteableBitmap? _bitmap;

    public WriteableBitmap Update(int width, int height, uint[] pixels)
    {
        if (pixels.Length != width * height)
        {
            throw new ArgumentException("Pixel count does not match the size.", nameof(pixels));
        }

        if (_bitmap is not { } bitmap || bitmap.PixelSize.Width != width || bitmap.PixelSize.Height != height)
        {
            bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            _bitmap = bitmap;
        }

        int[] data = Unsafe.As<int[]>(pixels);
        using ILockedFramebuffer frame = bitmap.Lock();
        for (int row = 0; row < height; row++)
        {
            Marshal.Copy(data, row * width, frame.Address + row * frame.RowBytes, width);
        }

        return bitmap;
    }
}
