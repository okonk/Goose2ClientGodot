using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using MapEditor.Core;
using Xunit;

namespace MapEditor.App.Tests;

public class LightGradientTextureTests
{
    [AvaloniaFact]
    public void Texture_MatchesTheEditorFalloff()
    {
        string path = Path.Combine(RepoRoot(), "Assets", "Textures", "light_gradient.png");
        using var bitmap = new Bitmap(path);
        int size = bitmap.PixelSize.Width;
        var buffer = new byte[size * size * 4];
        GCHandle handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(0, 0, size, size), handle.AddrOfPinnedObject(), buffer.Length, size * 4);
        }
        finally
        {
            handle.Free();
        }

        double half = size / 2.0;
        for (int y = 0; y < size; y += 7)
        {
            for (int x = 0; x < size; x += 7)
            {
                double dx = x + 0.5 - half, dy = y + 0.5 - half;
                double expected = MapLightMath.Falloff(Math.Sqrt(dx * dx + dy * dy) / half * MapLightMath.Reach, Math.Atan2(dy, dx));
                double alpha = buffer[(y * size + x) * 4 + 3] / 255.0;
                Assert.True(Math.Abs(alpha - expected) < 0.01, $"({x},{y}) alpha {alpha:F3} expected {expected:F3}");
            }
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
