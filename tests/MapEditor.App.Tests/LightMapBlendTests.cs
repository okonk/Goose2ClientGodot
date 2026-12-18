using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using MapEditor.App.Rendering;
using Xunit;

namespace MapEditor.App.Tests;

public class LightMapBlendTests
{
    private sealed class MultiplyProbe : Control
    {
        private readonly WriteableBitmap _lightMap = new LightMapSurface().Update(2, 1, new[] { 0xFF8040FFu, 0xFFFFFFFFu });

        public override void Render(DrawingContext context)
        {
            context.DrawRectangle(new SolidColorBrush(Color.FromRgb(200, 100, 50)), null, new Rect(0, 0, 40, 20));
            new DrawingContextMapDrawTarget(context).DrawMultiplied(_lightMap, new Rect(0, 0, 40, 20));
        }
    }

    [AvaloniaFact]
    public void DrawMultiplied_MultipliesTheLightMapOverTheScene()
    {
        var window = new Window { Width = 40, Height = 20, Content = new MultiplyProbe { Width = 40, Height = 20 } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        using WriteableBitmap frame = window.CaptureRenderedFrame()!;
        using ILockedFramebuffer buffer = frame.Lock();

        Assert.Equal((100, 25, 50), Pixel(buffer, 2, 10));
        Assert.Equal((200, 100, 50), Pixel(buffer, 37, 10));
        window.Close();
    }

    private static (int R, int G, int B) Pixel(ILockedFramebuffer buffer, int x, int y)
    {
        nint p = buffer.Address + y * buffer.RowBytes + x * 4;
        byte b0 = Marshal.ReadByte(p);
        byte b1 = Marshal.ReadByte(p + 1);
        byte b2 = Marshal.ReadByte(p + 2);
        return buffer.Format == PixelFormat.Rgba8888 ? (b0, b1, b2) : (b2, b1, b0);
    }
}
