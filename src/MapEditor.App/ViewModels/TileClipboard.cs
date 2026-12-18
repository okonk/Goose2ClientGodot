using System.Collections.Generic;
using MapEditor.Core;

namespace MapEditor.App.ViewModels;

internal sealed class TileClipboard
{
    private TileClipboard(int width, int height, MapTileLayer[]?[] layers, IReadOnlyList<MapLight>? lights)
    {
        Width = width;
        Height = height;
        Layers = layers;
        Lights = lights;
    }

    public int Width { get; }

    public int Height { get; }

    public MapTileLayer[]?[] Layers { get; }

    public IReadOnlyList<MapLight>? Lights { get; }

    public static TileClipboard Capture(MapDocument document, byte selectedLayers, MapTileRectangle rect, bool includeLights = false)
    {
        if (rect.Width <= 0 || rect.Height <= 0 || rect.X < 0 || rect.Y < 0 ||
            rect.X + rect.Width > document.Width || rect.Y + rect.Height > document.Height)
        {
            throw new ArgumentOutOfRangeException(nameof(rect));
        }

        var layers = new MapTileLayer[MapDocument.LayerCount][];
        for (int layer = 0; layer < MapDocument.LayerCount; layer++)
        {
            if ((selectedLayers & (1 << layer)) == 0)
            {
                continue;
            }

            var data = new MapTileLayer[rect.Width * rect.Height];
            for (int row = 0; row < rect.Height; row++)
            {
                for (int col = 0; col < rect.Width; col++)
                {
                    data[row * rect.Width + col] = document[rect.X + col, rect.Y + row].GetLayer(layer);
                }
            }

            layers[layer] = data;
        }

        List<MapLight>? lights = null;
        if (includeLights)
        {
            int originX = rect.X * MapDocument.TilePixels;
            int originY = rect.Y * MapDocument.TilePixels;
            lights = new List<MapLight>();
            foreach (MapLight light in document.Lights)
            {
                if (LightInRect(light, rect))
                {
                    lights.Add(light with { X = light.X - originX, Y = light.Y - originY });
                }
            }
        }

        return new TileClipboard(rect.Width, rect.Height, layers, lights);
    }

    public static bool LightInRect(MapLight light, MapTileRectangle rect)
    {
        int tileX = Math.DivRem(light.X, MapDocument.TilePixels).Quotient;
        int tileY = Math.DivRem(light.Y, MapDocument.TilePixels).Quotient;
        return light.X >= 0 && light.Y >= 0 &&
            tileX >= rect.X && tileX < rect.X + rect.Width && tileY >= rect.Y && tileY < rect.Y + rect.Height;
    }
}
