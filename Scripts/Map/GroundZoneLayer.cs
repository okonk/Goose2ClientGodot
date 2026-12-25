using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Goose2Client.Network.Packets;

namespace Goose2Client.Map
{
    public partial class GroundZoneLayer : Node2D
    {
        private readonly ZoneBook _book = new();
        private readonly Dictionary<int, ZoneView> _views = new();
        private readonly PreviewNode _preview = new() { Name = "Preview", ZIndex = 1 };
        private readonly ZoneView _styledPreview = new() { Name = "StyledPreview", ZIndex = 1, Visible = false };

        public int ZoneCount => _views.Count;

        public Func<int, int, bool> HidesZones { get; set; } = (_, _) => false;

        private List<(int X, int Y)> Shown(IEnumerable<(int X, int Y)> tiles) =>
            tiles.Where(t => !HidesZones(t.X, t.Y)).ToList();

        public override void _Ready()
        {
            AddChild(_preview);
            AddChild(_styledPreview);
        }

        public void ShowPreview(List<(int X, int Y)> tiles, Color color, ZoneStyle? style, bool usable)
        {
            if (style is null)
            {
                _styledPreview.Visible = false;
                _preview.Set(tiles, color);
                return;
            }

            _preview.Set(new(), default);
            _styledPreview.SetPreview(Shown(tiles), style, usable);
            _styledPreview.Visible = true;
        }

        public void HidePreview()
        {
            _preview.Set(new(), default);
            _styledPreview.Visible = false;
        }

        private sealed partial class PreviewNode : Node2D
        {
            private List<(int X, int Y)> _tiles = new();
            private Color _color;

            public void Set(List<(int X, int Y)> tiles, Color color)
            {
                _tiles = tiles;
                _color = color;
                QueueRedraw();
            }

            public override void _Draw()
            {
                var size = new Vector2(MapCoords.TileSize, MapCoords.TileSize);
                foreach (var (x, y) in _tiles)
                    DrawRect(new Rect2(MapCoords.TileCenter(x, y) - size / 2f, size), _color);
            }
        }

        public void Add(ZoneAddPacket p)
        {
            if (!_book.Add(p.Id, Time.GetTicksMsec(), p.RemainingMs))
                FreeView(p.Id, fade: false);

            var view = new ZoneView { Name = $"Zone{p.Id}" };
            AddChild(view);
            view.Setup(p.Id, Shown(p.Tiles), ZoneStyles.Resolve(p.Style, p.AnimationId));
            view.FadeIn();
            _views[p.Id] = view;
        }

        public void Remove(int id)
        {
            _book.Remove(id);
            FreeView(id, fade: true);
        }

        public override void _Process(double delta)
        {
            foreach (var id in _book.TakeExpired(Time.GetTicksMsec()))
                FreeView(id, fade: true);
        }

        private void FreeView(int id, bool fade)
        {
            if (!_views.Remove(id, out var view) || !GodotObject.IsInstanceValid(view)) return;
            if (fade) view.FadeOutAndFree();
            else view.QueueFree();
        }
    }
}
