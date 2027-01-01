using System.Collections.Generic;
using Godot;
using Goose2Client.Network.Packets;
using Goose2Client.Particles;

namespace Goose2Client.Character
{
    public partial class Character : Node2D
    {
        public int LoginId { get; private set; }
        public string CharacterName { get; private set; } = null!;
        public string Title { get; private set; } = "";
        public string Surname { get; private set; } = "";
        public string FullName => NameFormatting.FullName(Title, CharacterName, Surname);
        public int X { get; private set; }
        public int Y { get; private set; }
        public Direction Facing { get; private set; } = Direction.Down;
        public int MoveSpeed { get; private set; } = 250;
        public bool IsMounted { get; private set; }
        public bool IsLocalPlayer { get; set; }
        public bool IsGM { get; private set; }
        public bool IsInvisible { get; private set; }
        public bool IsHiddenFromViewer { get; private set; }
        public bool NameHiddenByServer { get; private set; }
        public bool IsDead { get; private set; }
        private ulong _respawnDeadlineMsec;
        private int _shownCountdown = -1;
        public int RespawnSecondsLeft => IsDead ? RespawnCountdown.SecondsLeft(_respawnDeadlineMsec, Time.GetTicksMsec()) : 0;
        public ulong RespawnDeadlineMsec => _respawnDeadlineMsec;
        public bool ShouldShowNameOverhead => NameDisplayRule.ShouldRenderNameOverhead(
            GameManager.Instance?.NameDisplay ?? NameDisplayMode.PlayersOnly, CharacterType, NameHiddenByServer);
        public bool ShouldShowVitalsOverhead => _barsVisible;
        private bool _hiddenBeforeApply;

        public bool IsRoofOccluded
        {
            get
            {
                var mm = GameManager.Instance?.CurrentMapManager;
                return mm != null && mm.IsRoofOccluding(X, Y);
            }
        }
        public float HPPercent { get; private set; } = 1f;
        public float MPPercent { get; private set; } = 1f;
        public CharacterType CharacterType { get; private set; }
        public bool IsAmbient => CharacterType == CharacterType.Ambient;
        // Server body state: 3 = unarmed (no-equip), 4=1hand, 5=staff, 6=2hand, 7=bow. Drives whether
        // slots play their -equip vs -no-equip idle/walk and which attack-<type> clip they swing.
        public int BodyState { get; private set; } = 3;

        // Per-slot live sprite + the graphic id it was built from (needed for the height lookup).
        private sealed class Slot { public AnimatedSprite2D Sprite = null!; public int GraphicId; public int AnchorHeight; }
        private readonly Dictionary<CharacterSlot, Slot> _slots = new();
        // Slot sprites and spells live under _visual; _sortAnchor carries the Y-sort key, and _visual
        // cancels its offset so the art stays at the character's position.
        private readonly Node2D _sortAnchor = new() { Name = "SortAnchor" };
        private readonly Node2D _visual = new() { Name = "Visual" };
        // z 13 puts ground particles above ground zones (12) but below the character/object band (15).
        private readonly Node2D _particleGround = new() { Name = "ParticleGround", ZIndex = 13, ZAsRelative = false };
        // Behind/front are _sortAnchor siblings of _visual, not its children — ApplyDrawOrder would push
        // them above the body, and a negative z would hide them behind trees and walls.
        private readonly Node2D _particleBehind = new() { Name = "ParticleBehind" };
        private readonly Node2D _particleFront = new() { Name = "ParticleFront" };
        private CharacterParticleHost? _particleHost;
        private float _moveFromY;
        private static AnimationHeights _heights = null!;
        private AppearanceData _appearance;

        private Overlays.BridgedNameLabel? _nameLabel;
        private Sprite2D? _icon;
        private const float IconGap = 2f;
        private Overlays.BridgedVitalsBars? _vitalsBars;
        private Goose2Client.Overlays.BattleText? _battleText;
        private Overlays.BattleTextManager<Overlays.BattleTextLine>? _battleTextManager;
        private Overlays.ChatBubble? _chatBubble;
        private Overlays.EmoteAnimation? _emote;
        private readonly HealthBarAutoHide _healthBarAutoHide = new();
        private bool _barsVisible = true;

        private void EnsureBars()
        {
            if (_vitalsBars != null && GodotObject.IsInstanceValid(_vitalsBars) && _vitalsBars.GetParent() != null) return;
            if (GameManager.Instance?.WorldTextBridge is not { } bridge) return;   // defensive; can't happen pre-map
            // On the bridge (not in-world) so battle text cannot cover the bars; names-z keeps
            // them above it, below chat bubbles.
            _vitalsBars = new Overlays.BridgedVitalsBars
            {
                ZIndex = Constants.NamesZIndex,
                ZAsRelative = false,
            };
            bridge.Register(_vitalsBars, this);
            _vitalsBars.Layout(this);
        }

        /// <summary>Update the overhead HP and MP bars. hpPercent/mpPercent are 0..1.</summary>
        public void SetVitals(float hpPercent, float mpPercent)
        {
            HPPercent = hpPercent;
            MPPercent = mpPercent;
            EnsureBars();
            var hpColor = hpPercent > 0.66f ? GameColors.HpGreen : hpPercent > 0.33f ? GameColors.HpOrange : GameColors.HpRed;
            _vitalsBars?.SetVitals(hpPercent, mpPercent, hpColor);

            _healthBarAutoHide.OnVitalsChanged(hpPercent, mpPercent, Time.GetTicksMsec() / 1000.0);
            ApplyBarVisibility();
        }

        private void ApplyBarVisibility()
        {
            double now = Time.GetTicksMsec() / 1000.0;
            _healthBarAutoHide.Tick(now);
            _barsVisible = _healthBarAutoHide.Visible;
        }

        /// <summary>Distance from the head (resting-pose body height) to the top edge of the name
        /// label. Shared by name layout and chat-bubble placement so the two stay in sync.</summary>
        internal const float NameTopOffset = 26f;

        private bool EnsureNameLabel()
        {
            if (_nameLabel != null) return true;
            if (GameManager.Instance?.WorldTextBridge is not { } bridge) return false;   // defensive; can't happen pre-map
            _nameLabel = new Overlays.BridgedNameLabel
            {
                Text = FullName,
                HorizontalAlignment = HorizontalAlignment.Center,
                // Absolute z so Y-sorted map objects / taller TileMap layers cannot cover the name.
                ZIndex = Constants.NamesZIndex,
                ZAsRelative = false,
                ClipText = false,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _nameLabel.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.9f));
            bridge.Register(_nameLabel, this);
            RepositionOverlays();
            return true;
        }

        /// <summary>Position name label and HP/MP bars from the resting-pose <see cref="Height"/>
        /// (idle / mounted-idle), so attack/cast/walk frame heights never bob the overlays.</summary>
        private void RepositionOverlays()
        {
            int h = Height <= 0 ? 48 : Height;
            if (_particleHost != null) _particleHost.SetAnchorHeight(h);
            if (_vitalsBars != null && GodotObject.IsInstanceValid(_vitalsBars)) _vitalsBars.Layout(this);
            if (_icon is { Texture: not null } icon)
                icon.Position = CharacterAnchor.IconPosition(h, icon.Texture.GetSize(), NameTopOffset, IconGap);
            LayoutNameLabel();
            if (_chatBubble != null && GodotObject.IsInstanceValid(_chatBubble))
                _chatBubble.UpdateAnchor();   // appearance/mount changes moved the nameplate — a live
                                              // bubble must re-derive its height-based anchor
        }

        private void LayoutNameLabel()
        {
            if (_nameLabel == null) return;
            _nameLabel.Layout(this);
        }

        // The converter's height-prefix uses its AnimationType name, which differs from the
        // asset folder for Mount/Shield/Weapon (those reuse Body/Hand art). Map slot -> prefix.
        private static string HeightPrefix(CharacterSlot slot) => slot switch
        {
            CharacterSlot.Mount or CharacterSlot.Body => "Body",
            CharacterSlot.Eyes => "Eyes",
            CharacterSlot.Feet => "Feet",
            CharacterSlot.Legs => "Legs",
            CharacterSlot.Chest => "Chest",
            CharacterSlot.Hair => "Hair",
            CharacterSlot.Helm => "Helm",
            CharacterSlot.Shield or CharacterSlot.Weapon => "Hand",
            _ => "Body",
        };

        public Character()
        {
            YSortEnabled = true;
            AddChild(_particleGround);
            _sortAnchor.AddChild(_particleBehind);
            _sortAnchor.AddChild(_visual);
            _sortAnchor.AddChild(_particleFront);
            AddChild(_sortAnchor);
        }

        public override void _Ready()
        {
            EnsureHeights();
            _particleHost = new CharacterParticleHost(_particleGround, _particleBehind, _particleFront, Time.GetTicksMsec());
        }

        public override void _ExitTree() => _particleHost?.Free();

        public void AddParticle(string name, long remainingMs) => _particleHost?.AddParticle(name, remainingMs);

        public void RemoveParticle(string name) => _particleHost?.RemoveParticle(name);

        public void CullParticles(Rect2 visible) => _particleHost?.Cull(_exactPosition, visible);

        private static void EnsureHeights() =>
            _heights ??= AnimationHeights.Parse(
                ResourceText.ReadAll("res://Assets/Resources/AnimationHeights.txt"));

        /// <summary>(Re)build every slot from an MKC spawn packet (position + appearance).</summary>
        public void SetAppearance(MakeCharacterPacket p)
        {
            LoginId = p.LoginId;
            CharacterName = p.Name;
            Title = p.Title ?? "";
            Surname = p.Surname ?? "";
            BodyState = p.BodyState;
            MoveSpeed = p.MoveSpeed <= 0 ? 250 : p.MoveSpeed;
            X = p.MapX; Y = p.MapY; Facing = p.Facing;

            CharacterType = p.CharacterType;
            ApplyDeadState(p.RespawnSeconds);

            ApplyAppearance(p.BodyId, p.BodyR, p.BodyG, p.BodyB, p.BodyA,
                            p.HairId, p.HairR, p.HairG, p.HairB, p.HairA,
                            p.FaceId, p.DisplayedEquipment);

            TeleportTo(p.MapX, p.MapY);   // no walk anim
            ApplyDrawOrder();
            PlayState();
            RepositionOverlays();

            IsGM = p.IsGM;
            IsInvisible = p.Invisible != 0;
            NameHiddenByServer = p.HideName;
            if (EnsureNameLabel()) RefreshNameText();
            UpdateNameColor();
            SetVitals(p.HPPercent, 1f);
            ApplyInvisibility();
        }

        public void SetIcon(Texture2D? texture)
        {
            if (_icon == null && texture != null)
            {
                _icon = new Sprite2D
                {
                    Name = "Icon",
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                    // Absolute z: above the character/object band (15), below foreground/roof (30/40).
                    ZIndex = 20,
                    ZAsRelative = false,
                };
                AddChild(_icon);
            }
            if (_icon != null)
                _icon.Texture = texture;
            RepositionOverlays();
        }

        /// <summary>Set GM state from an AMA (AdminModeActivate) packet and recolor the name.</summary>
        public void SetGm(bool gm)
        {
            IsGM = gm;
            UpdateNameColor();
        }

        private void UpdateNameColor()
        {
            if (_nameLabel == null) return;
            if (IsGM) _nameLabel.AddThemeColorOverride("font_color", GameColors.Blue);
            else _nameLabel.RemoveThemeColorOverride("font_color");
        }

        /// <summary>Appearance-only rebuild from a CHP packet. Keeps current position/facing/name;
        /// does NOT teleport (CHP carries no coordinates).</summary>
        public void SetAppearance(UpdateCharacterPacket p)
        {
            if (p.MoveSpeed > 0) MoveSpeed = p.MoveSpeed;   // keep existing speed if CHP omits it
            BodyState = p.BodyState;

            IsInvisible = p.Invisible != 0;
            ApplyDeadState(p.RespawnSeconds);
            ApplyAppearance(p.BodyId, p.BodyR, p.BodyG, p.BodyB, p.BodyA,
                            p.HairId, p.HairR, p.HairG, p.HairB, p.HairA,
                            p.FaceId, p.DisplayedEquipment);

            ApplyDrawOrder();
            PlayState();
            RepositionOverlays();
            ApplyInvisibility();
        }

        private void ApplyDeadState(int respawnSeconds)
        {
            bool dead = respawnSeconds > 0;
            if (dead)
            {
                _respawnDeadlineMsec = RespawnCountdown.Deadline(Time.GetTicksMsec(), respawnSeconds);
                _lockedMotion = null;
                if (_moving) TeleportTo(X, Y);
            }
            IsDead = dead;
            RefreshNameText();
            RefreshParticlePresentation();
        }

        private void RefreshNameText()
        {
            if (_nameLabel == null) return;
            int secs = RespawnSecondsLeft;
            _nameLabel.Text = IsDead ? RespawnCountdown.NameLabel(FullName, secs) : FullName;
            _shownCountdown = secs;
            _nameLabel.Layout(this);
        }

        public void ApplyInvisibility()
        {
            var rule = InvisibilityRule.Evaluate(
                IsInvisible, GameManager.Instance?.CanSeeInvisible ?? false, IsLocalPlayer,
                GameManager.Instance?.IsInParty(LoginId) ?? false);
            bool hidden = rule == InvisibilityState.Hidden;
            IsHiddenFromViewer = hidden;
            Visible = !hidden;
            float a = rule == InvisibilityState.Translucent ? 0.5f : 1f;
            foreach (var s in _slots.Values) s.Sprite.Modulate = new Color(1f, 1f, 1f, a);
            if (hidden && !_hiddenBeforeApply)
                GameManager.Instance?.SpellTargetManager?.OnCharacterBecameHidden(this);
            _hiddenBeforeApply = hidden;
            RefreshParticlePresentation();
        }

        private void RefreshParticlePresentation()
        {
            if (_particleHost == null) return;
            var rule = InvisibilityRule.Evaluate(
                IsInvisible, GameManager.Instance?.CanSeeInvisible ?? false, IsLocalPlayer,
                GameManager.Instance?.IsInParty(LoginId) ?? false);
            _particleHost.SetPresentation(!IsDead && !IsHiddenFromViewer, rule == InvisibilityState.Translucent ? 0.5f : 1f);
        }

        private void ApplyAppearance(int bodyId, int bodyR, int bodyG, int bodyB, int bodyA,
                                     int hairId, int hairR, int hairG, int hairB, int hairA,
                                     int faceId, int[][] eq)
        {
            int chestId = Equip(eq, 0, out var ec);
            int helmId  = Equip(eq, 1, out var eh);
            int legsId  = Equip(eq, 2, out var el);
            int feetId  = Equip(eq, 3, out var ef);
            int shieldId = Equip(eq, 4, out var es);
            int weaponId = Equip(eq, 5, out var ew);
            int mountId  = Equip(eq, 6, out var em);
            IsMounted = mountId != 0;

            // Unity renders only the Body slot for non-layered bodies (monsters/morphs): create-path
            // Character.cs:70-84 skips the rest, update-path :147-158 destroys them. Zeroed ids
            // flow into ApplySlot below, which RemoveSlot()s each — covering the CHP update case.
            if (!BodyClassification.IsLayered(bodyId))
            {
                hairId = 0; faceId = 0; chestId = 0; helmId = 0; legsId = 0;
                feetId = 0; shieldId = 0; weaponId = 0; mountId = 0;
                IsMounted = false;
            }

            // Underwear defaults when slots are empty (Unity SetUnderwear).
            int uwLegs = CharacterLayout.UnderwearLegs(bodyId, legsId);
            if (uwLegs != 0) { legsId = uwLegs; el = NoTint; }
            int uwChest = CharacterLayout.UnderwearChest(bodyId, chestId);
            if (uwChest != 0) { chestId = uwChest; ec = NoTint; }

            ApplySlot(CharacterSlot.Body, bodyId, RgbaColor(bodyR, bodyG, bodyB, bodyA));
            ApplySlot(CharacterSlot.Hair, hairId, RgbaColor(hairR, hairG, hairB, hairA));
            ApplySlot(CharacterSlot.Eyes, faceId, NoTint);
            ApplySlot(CharacterSlot.Chest, chestId, ec);
            ApplySlot(CharacterSlot.Helm, helmId, eh);
            ApplySlot(CharacterSlot.Legs, legsId, el);
            ApplySlot(CharacterSlot.Feet, feetId, ef);
            ApplySlot(CharacterSlot.Shield, shieldId, es);
            ApplySlot(CharacterSlot.Weapon, weaponId, ew);
            ApplySlot(CharacterSlot.Mount, mountId, em);

            _appearance = new AppearanceData(bodyId, RgbaColor(bodyR, bodyG, bodyB, bodyA),
                hairId, RgbaColor(hairR, hairG, hairB, hairA), faceId,
                chestId, ec, helmId, eh);
        }

        // The slot tint shader reads the alpha as a BLEND FACTOR (lerp texture->tint), NOT opacity
        // (faithful to Unity's CharacterAnimation shader). So "no tint" is alpha 0, never white.
        private static Color NoTint => new Color(0f, 0f, 0f, 0f);

        private static Color RgbaColor(int r, int g, int b, int a)
            => a > 0 ? new Color(r / 255f, g / 255f, b / 255f, a / 255f) : NoTint;

        private static int Equip(int[][] eq, int i, out Color color)
        {
            color = NoTint;
            if (eq == null || i >= eq.Length || eq[i] == null || eq[i].Length < 5) return 0;
            if (eq[i][4] > 0) color = new Color(eq[i][1] / 255f, eq[i][2] / 255f, eq[i][3] / 255f, eq[i][4] / 255f);
            return eq[i][0];
        }

        private void ApplySlot(CharacterSlot slot, int graphicId, Color tint)
        {
            if (graphicId <= 0) { RemoveSlot(slot); return; }
            var path = $"res://Assets/Sprites/{CharacterLayout.TypeFolder(slot)}/{graphicId}/animations.tres";
            if (!ResourceLoader.Exists(path)) { RemoveSlot(slot); return; }

            if (!_slots.TryGetValue(slot, out var s))
            {
                s = new Slot { Sprite = new AnimatedSprite2D
                {
                    Name = slot.ToString(),
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                } };
                _visual.AddChild(s.Sprite);
                s.Sprite.FrameChanged += () => AlignSlotSprite(slot, s);
                _slots[slot] = s;
            }
            s.GraphicId = graphicId;
            s.Sprite.SpriteFrames = GD.Load<SpriteFrames>(path);
            // Anchor immediately from the idle-equip height (or the 64px Unity default) so a slot
            // that fails clip resolve later is not left at Offset (0,0) — that puts tall weapon
            // frames' centers on the feet and the art floats mid-body / into the ground.
            EnsureHeights();
            int h = _heights.GetHeight($"{HeightPrefix(slot)}-{graphicId}-idle-equip-down");
            s.AnchorHeight = h;
            AlignSlotSprite(slot, s);
            // Only dyed slots get the tint shader; untinted slots use the default canvas path so they
            // render byte-identically to pre-shader behaviour (no global color-management shift).
            TintMaterial.Apply(s.Sprite, TintMaterial.RestingFrame(s.Sprite.SpriteFrames), tint);
        }

        private void RemoveSlot(CharacterSlot slot)
        {
            _shadowFrames = null;
            if (_slots.Remove(slot, out var s)) s.Sprite.QueueFree();
        }

        // Tall bodies are centred on the tile, so their art touches the ground below this node.
        public (float GroundY, float Height, bool Broad, IReadOnlyList<(Texture2D Texture, Vector2 Offset)> Frames) Shadow(float lift)
        {
            if (_shadowFrames != null) return (_shadowGround, _shadowHeight, _shadowBroad, _shadowFrames);
            var (_, _, overhang, wide) = RestingBody();
            _shadowBroad = wide || overhang > BroadOverhang;
            _shadowGround = overhang - lift;
            _shadowHeight = Height + overhang;
            _shadowFrames = new List<(Texture2D, Vector2)>();
            foreach (var slot in _slots.Values)
            {
                var sprite = slot.Sprite;
                if (!sprite.Visible || sprite.SpriteFrames is not { } frames || !frames.HasAnimation(sprite.Animation)
                    || sprite.Frame >= frames.GetFrameCount(sprite.Animation))
                    continue;
                if (FrameTextureCache.Get(frames, sprite.Animation, sprite.Frame) is { } texture)
                    _shadowFrames.Add((texture, sprite.Offset - new Vector2(0, _shadowGround)));
            }
            return (_shadowGround, _shadowHeight, _shadowBroad, _shadowFrames);
        }

        private List<(Texture2D Texture, Vector2 Offset)>? _shadowFrames;
        private float _shadowGround;
        private float _shadowHeight;
        private bool _shadowBroad;
        private const int BroadOverhang = 16;

        private void AlignSlotSprite(CharacterSlot kind, Slot slot)
        {
            _shadowFrames = null;
            var sprite = slot.Sprite;
            var frames = sprite.SpriteFrames;
            if (frames == null || !frames.HasAnimation(sprite.Animation) || sprite.Frame >= frames.GetFrameCount(sprite.Animation))
                return;
            var texture = FrameTextureCache.Get(frames, sprite.Animation, sprite.Frame);
            if (texture != null)
            {
                var offset = CharacterAnchor.SpriteOffset(slot.AnchorHeight, texture.GetSize());
                if (kind == CharacterSlot.Hair)
                    offset.Y += CharacterAnchor.MountedHairYOffset(slot.GraphicId, sprite.Animation, sprite.Frame);
                sprite.Offset = offset;
            }
        }

        public AppearanceData GetAppearance() => _appearance;

        public bool TryGetSlotGraphic(CharacterSlot slot, out int graphicId, out Color tint)
        {
            graphicId = 0;
            tint = NoTint;
            if (!_slots.TryGetValue(slot, out var s)) return false;
            graphicId = s.GraphicId;
            tint = s.Sprite.Material is ShaderMaterial mat ? (Color)mat.GetShaderParameter("tint") : NoTint;
            return true;
        }

        private const int ContentHeightBuffer = 4;

        /// <summary>
        /// Body height used for name, HP/MP bars, chat bubbles, and emotes.
        /// Always taken from the resting pose (idle, or mounted-idle when mounted) so taller
        /// attack/cast/walk frames do not push overlays up. Per-slot sprite anchors still use
        /// the active clip height in <see cref="PlayCurrent"/>.
        /// </summary>
        public int Height
        {
            get
            {
                var (h, content, _, _) = RestingBody();
                return content > 0 ? System.Math.Min(h, content + ContentHeightBuffer) : h;
            }
        }

        private (int Anchor, int Content, int Overhang, bool Wide) RestingBody()
        {
            if (!_slots.TryGetValue(CharacterSlot.Body, out var b)) return default;
            EnsureHeights();
            // Resting pose only — ignore IsMoving / attack-lock so overlays stay fixed.
            string motion = CharacterMotion.State(isMoving: false, lockedMotion: null, isMounted: IsMounted);
            string clip = ResolveClip(b, motion, BodyState) ?? "idle-down";
            int h = _heights.GetHeight($"Body-{b.GraphicId}-{clip}");
            var (content, overhang, wide) = BodyContentHeight.Get(b.Sprite.SpriteFrames, clip, h);
            return (h, content, IsMounted ? 0 : overhang, wide && !IsMounted);
        }

        /// <summary>Hit-test: does a world-space point lie inside the Body slot's sprite rect?
        /// Body sprites are Centered, so the rect is center ± size/2.</summary>
        public bool ContainsPoint(Vector2 worldPoint)
        {
            if (!_slots.TryGetValue(CharacterSlot.Body, out var b) || b.Sprite.SpriteFrames == null) return false;
            var tex = FrameTextureCache.Get(b.Sprite.SpriteFrames, b.Sprite.Animation, b.Sprite.Frame);
            if (tex == null) return false;
            var size = tex.GetSize();
            var center = GlobalPosition + b.Sprite.Offset;   // Centered sprite: Offset is the sprite center relative to origin
            var rect = new Rect2(center - size / 2f, size);
            return rect.HasPoint(worldPoint);
        }

        /// <summary>Play the caster's spell-cast pose. Locked like an attack so walk/idle don't clobber it.</summary>
        public void Cast()
        {
            BeginLock("cast");
        }

        /// <summary>Order the slot sprites back-to-front by SortOrder(slot, Facing) via child order
        /// (Unity used per-direction sortingOrder; we use sibling order to stay inside the z-band).</summary>
        private void ApplyDrawOrder()
        {
            var ordered = new List<KeyValuePair<CharacterSlot, Slot>>(_slots);
            ordered.Sort((a, b) =>
                CharacterLayout.SortOrder(a.Key, Facing).CompareTo(CharacterLayout.SortOrder(b.Key, Facing)));
            for (int i = 0; i < ordered.Count; i++)
                _visual.MoveChild(ordered[i].Value.Sprite, i);   // lower SortOrder drawn first (behind)
        }

        public void SetFacing(Direction d) { Facing = d; ApplyDrawOrder(); PlayState(); }

        protected void PlayState()
        {
            if (AttackLocked) return;   // don't clobber a mid-attack animation (Task 8)
            PlayCurrent();
        }

        /// <summary>Exact (fractional) world position. <see cref="Node2D.Position"/> carries the
        /// pixel-snapped version of this for rendering; all motion math must read and write
        /// <c>_exactPosition</c>, never <c>Position</c> — see <see cref="SetWorldPosition"/>.</summary>
        private Vector2 _exactPosition;
        private Vector2 _targetPosition;
        private bool _moving;
        protected bool IsMoving => _moving;   // replaces the Task 6 stub
        private string? _lockedMotion;
        private double _attackTimer;
        protected bool AttackLocked => _lockedMotion != null;   // true iff a motion is locked
        private readonly AttackGate _attackGate = new();

        public void TriggerAttack()
        {
            BeginLock("attack");
        }

        private void BeginLock(string motion)
        {
            if (IsDead) return;
            if (_slots.TryGetValue(CharacterSlot.Body, out var body) && body.Sprite.SpriteFrames != null &&
                ResolveClip(body, motion, BodyState) == null)
                return;
            _lockedMotion = motion;
            _attackTimer = LockDuration(motion);
            PlayCurrent();
        }

        private double LockDuration(string motion)
        {
            // Time the lock to the Body's actual clip for the requested motion; fallback 0.5s.
            if (_slots.TryGetValue(CharacterSlot.Body, out var body) &&
                ResolveClip(body, motion, BodyState) is { } clip &&
                body.Sprite.SpriteFrames is { } frames)
            {
                int n = frames.GetFrameCount(clip);
                float fps = (float)frames.GetAnimationSpeed(clip);
                if (fps > 0) return n / fps;
            }
            return 0.5;
        }

        /// <summary>Deltas beyond this (per axis, in tiles) mean the server teleported the
        /// character (summon/follow/recall), not a walk. Walking tile-by-tile across the map is
        /// the bug this guards against. Local prediction only ever sends single-tile steps, so
        /// this never affects the local player.</summary>
        private const int TeleportSnapDistance = 2;

        /// <summary>Server (or local prediction) says this character stepped to (x,y).</summary>
        public void MoveTo(int x, int y)
        {
            // Large delta = server-side teleport: snap instead of walking the path.
            int sdx = x - X, sdy = y - Y;
            if (System.Math.Abs(sdx) > TeleportSnapDistance || System.Math.Abs(sdy) > TeleportSnapDistance)
            {
                ApplyDeltaFacing(sdx, sdy);
                TeleportTo(x, y);
                return;
            }

            // Snap to previous target if a chained packet arrives mid-move
            if (_moving) SetWorldPosition(_targetPosition);
            _moveFromY = _exactPosition.Y;

            ApplyDeltaFacing(x - X, y - Y);

            X = x; Y = y;
            _targetPosition = Goose2Client.Map.MapCoords.TileBottomCenter(x, y);
            _moving = true;
            UpdateSortAnchor();
            ApplyDrawOrder();   // facing may have changed -> reorder shield/weapon
            PlayState();
        }

        /// <summary>Facing priority: Down > Right > Up > Left; zero delta preserves facing.</summary>
        private void ApplyDeltaFacing(int dx, int dy)
        {
            if (dy > 0) Facing = Direction.Down;
            else if (dx > 0) Facing = Direction.Right;
            else if (dy < 0) Facing = Direction.Up;
            else if (dx < 0) Facing = Direction.Left;
        }

        /// <summary>Instant placement (spawn / SUP teleport) — no walk animation.</summary>
        public void TeleportTo(int x, int y)
        {
            X = x; Y = y;
            SetWorldPosition(Goose2Client.Map.MapCoords.TileBottomCenter(x, y));
            _targetPosition = _exactPosition;
            _moving = false;
            UpdateSortAnchor();
            PlayState();   // walk -> idle, matching Unity SetMoving(false)
        }

        public override void _Process(double delta)
        {
            ProcessLocalInput(delta);
            UpdateTileMovement(delta);
            UpdateSortAnchor();
            _particleHost?.Tick();
            TickAttackLock(delta);   // defined in Task 8
            ApplyBarVisibility();
            if (IsDead && RespawnSecondsLeft != _shownCountdown) RefreshNameText();
            if (_battleTextManager != null)
                foreach (var (_, line) in _battleTextManager.Tick(delta))
                    if (GodotObject.IsInstanceValid(line)) line.BeginRise();
        }

        /// <summary>Sole writer of the character's world position. Keeps the exact fractional
        /// position for the motion math and renders on whole pixels: the world is drawn 1:1 into
        /// the sub-viewport and upscaled at an integer scale, so a sprite at a fractional
        /// position rasterizes inconsistently frame to frame (visible jitter/shimmer). Rounding
        /// must not feed back into the accumulator — see <see cref="CharacterMotion.SnapToPixel"/>.
        /// </summary>
        private void SetWorldPosition(Vector2 exact)
        {
            _exactPosition = exact;
            Position = CharacterMotion.SnapToPixel(exact);
        }

        private void UpdateSortAnchor()
        {
            float dy = CharacterMotion.SortOffsetY(_moving, _moveFromY, _targetPosition.Y, Position.Y);
            _sortAnchor.Position = new Vector2(0, dy);
            Vector2 vp = new(0, -dy);
            _visual.Position = vp;
            _particleBehind.Position = vp;
            _particleFront.Position = vp;
        }

        /// <summary>Lerp toward the current tile target. On arrival, local players may chain the
        /// next held step in the same frame (no idle flash) and spend leftover step distance so
        /// high MoveSpeed doesn't stutter between tiles.</summary>
        private void UpdateTileMovement(double delta)
        {
            if (!_moving) return;

            float remaining = CharacterMotion.PixelsPerSecond(MoveSpeed) * (float)delta;
            // Cap tiles advanced per frame so a bogus MoveSpeed can't infinite-loop.
            const int maxTilesPerFrame = 8;
            for (int n = 0; n < maxTilesPerFrame; n++)
            {
                float dist = _exactPosition.DistanceTo(_targetPosition);
                SetWorldPosition(_exactPosition.MoveToward(_targetPosition, remaining));
                remaining = CharacterMotion.RemainingStepBudget(remaining, dist);

                if (!_exactPosition.IsEqualApprox(_targetPosition))
                    return;   // still mid-tile

                // Snap exactly onto the tile anchor (avoids float drift on IsEqualApprox).
                SetWorldPosition(_targetPosition);
                _moving = false;

                // Same-frame chain: keep walking if a held key can start the next step.
                // Only fall back to idle when nothing is chained (key released / blocked / remote).
                bool chained = TryChainLocalStep();
                if (CharacterMotion.ShouldPlayIdleAfterStep(chained))
                {
                    PlayState();   // idle / mounted-idle
                    return;
                }

                // Chained — MoveTo set _moving and walk; spend any leftover distance this frame.
                if (remaining <= 0.0001f)
                    return;
            }
        }

        private const double MoveStartDelay = 0.1;   // Unity hold threshold: short release → turn in place
        private double _heldTime;
        private int _heldMask;
        private bool _wasMovingVertical;
        private Direction? _heldDir;
        // Static: the local Character is recreated on every map load, and Godot's exact flag for a
        // held key stays stale after a modifier until that key's next event, so a fresh latch would stop the walk.
        private static readonly HashSet<string> LatchedHolds = new();

        // Exact-match to start a hold so modifier chords stay exclusive, but keep it held once
        // started so pressing Ctrl/Shift mid-walk (e.g. Ctrl-click to split a stack) doesn't stop it.
        private bool IsHeld(string action)
        {
            bool held = MovementInput.LatchHold(
                LatchedHolds.Contains(action),
                Input.IsActionPressed(action, exactMatch: true),
                Input.IsActionPressed(action, exactMatch: false));
            if (held) LatchedHolds.Add(action);
            else LatchedHolds.Remove(action);
            return held;
        }

        private void ProcessLocalInput(double delta)
        {
            if (!IsLocalPlayer) return;
            if (IsDead) return;
            if (GameManager.Instance.IsLoadingMap) return;
            if (GameManager.Instance.IsTargeting) return;   // spell targeting consumes movement/attack input
            // Root viewport explicitly: world nodes' own viewport is the map sub-viewport, whose
            // GUI focus owner is always null — the chat LineEdit focus lives on the root.
            if (GetTree().Root.GuiGetFocusOwner() is LineEdit) return;   // ignore movement/attack while typing in chat

            // Unity suppresses attacks entirely while mounted; gate input before AttackGate.
            if (!IsMounted && IsHeld("Attack"))
            {
                int ws = GameManager.Instance.CurrentMapManager?.WeaponSpeed ?? 0;
                if (_attackGate.TryAttack(Time.GetTicksMsec() / 1000.0, ws))
                {
                    TriggerAttack();
                    GameManager.Instance.NetworkClient.Attack();
                }
            }

            bool up = IsHeld("MoveUp");
            bool down = IsHeld("MoveDown");
            bool left = IsHeld("MoveLeft");
            bool right = IsHeld("MoveRight");

            // Resolve currently held movement actions through MovementInput.
            // Use a local copy so diagonal direction stays stable while waiting for the hold
            // delay, while moving, and across blocked attempts; commit the alternation state
            // only when movement succeeds.
            bool nextWasMovingVertical = _wasMovingVertical;
            Direction? dir = MovementInput.Resolve(up, down, left, right, ref nextWasMovingVertical);

            // No direction — tap-to-turn: if we were holding a key but released within delay, turn in place
            if (dir == null)
            {
                if (_heldDir.HasValue && _heldTime < MoveStartDelay)
                {
                    SetFacing(_heldDir.Value);
                    GameManager.Instance.NetworkClient.Face(_heldDir.Value);
                }
                _heldDir = null;
                _heldTime = 0;
                _heldMask = 0;
                return;
            }

            _heldDir = dir;

            // Aged even while moving: the delay belongs to the key combination, not to the current
            // direction, so a key pressed mid-step has to be held before it can take the next step.
            int mask = MovementInput.KeyMask(up, down, left, right);
            _heldTime = MovementInput.HeldTime(mask, _heldMask, _heldTime, delta);
            _heldMask = mask;

            // Already moving — the step in progress chains from TryChainLocalStep on arrival
            if (_moving) return;

            if (_heldTime < MoveStartDelay) return;

            TryCommitStep(dir.Value, nextWasMovingVertical);
        }

        /// <summary>Start the next tile step from currently held keys if input allows.
        /// Used on tile arrival so continuous walking never flashes idle between tiles.
        /// A combination held since before this step started chains with no extra wait; one pressed
        /// during the step must still earn its delay, so a tap released inside the delay turns in
        /// place instead of walking.</summary>
        private bool TryChainLocalStep()
        {
            if (!IsLocalPlayer) return false;
            if (IsDead) return false;
            if (GameManager.Instance.IsLoadingMap) return false;
            if (GameManager.Instance.IsTargeting) return false;
            if (GetTree().Root.GuiGetFocusOwner() is LineEdit) return false;   // root viewport — see ProcessLocalInput

            bool nextWasMovingVertical = _wasMovingVertical;
            Direction? dir = MovementInput.Resolve(
                IsHeld("MoveUp"),
                IsHeld("MoveDown"),
                IsHeld("MoveLeft"),
                IsHeld("MoveRight"),
                ref nextWasMovingVertical);

            if (dir == null)
            {
                _heldDir = null;
                return false;
            }

            if (_heldTime < MoveStartDelay) return false;

            _heldDir = dir;
            return TryCommitStep(dir.Value, nextWasMovingVertical);
        }

        /// <summary>Validate and start one predicted step in <paramref name="dir"/>. Returns true if MoveTo ran.</summary>
        private bool TryCommitStep(Direction dir, bool nextWasMovingVertical)
        {
            var (dx, dy) = Delta(dir);
            int nx = X + dx, ny = Y + dy;
            var map = GetParent()?.GetParent() as Goose2Client.MapManager;   // Characters -> Map(MapManager)
            bool isValidMove = map != null && map.IsValidMove(nx, ny);
            if (MovementInput.TryCommitMoveAxis(isValidMove, nextWasMovingVertical,
                                                ref _wasMovingVertical))
            {
                MoveTo(nx, ny);
                GameManager.Instance.NetworkClient.Move(dir);
                return true;
            }

            if (Facing != dir)
            {
                SetFacing(dir);
                GameManager.Instance.NetworkClient.Face(dir);
            }
            return false;
        }

        private static (int dx, int dy) Delta(Direction d) => d switch
        {
            Direction.Up => (0, -1),
            Direction.Down => (0, 1),
            Direction.Left => (-1, 0),
            Direction.Right => (1, 0),
            _ => (0, 0),
        };

        protected void TickAttackLock(double delta)
        {
            if (_lockedMotion == null) return;
            _attackTimer -= delta;
            if (_attackTimer <= 0)
            {
                _lockedMotion = null;
                PlayCurrent();   // resume walk/idle/mounted-*
            }
        }

        /// <summary>Fan the current state out to every slot. The Mount slot itself always plays its
        /// own non-mounted pose (Unity forces the mount to BodyState 3); rider slots use mounted-*.
        /// Slots with no matching clip (notably Shield/Weapon while mounted — Hands never ship
        /// mounted art) are hidden, matching Unity's Blank override.</summary>
        protected void PlayCurrent()
        {
            _shadowFrames = null;
            foreach (var (slot, s) in _slots)
            {
                bool slotMounted = IsMounted && slot != CharacterSlot.Mount;
                string motion = CharacterMotion.State(IsMoving, _lockedMotion, slotMounted, IsDead);
                // The mount itself always animates as an unmounted walking body (Unity forces state 3).
                int state = slot == CharacterSlot.Mount ? 3 : BodyState;
                if (ResolveClip(s, motion, state) is not { } clip)
                {
                    s.Sprite.Visible = false;
                    continue;
                }

                s.Sprite.Visible = true;
                int h = _heights.GetHeight($"{HeightPrefix(slot)}-{s.GraphicId}-{clip}");
                s.AnchorHeight = h;
                // Keep an already-playing walk cycle running across chained tiles; restarting
                // every step is what made high move-speed look jittery.
                // Single-frame clips (every idle) are shown stopped: a playing one still loops at the
                // clip fps, firing FrameChanged into managed code per slot, which dominates crowded maps.
                if (IsDead)
                {
                    if (s.Sprite.IsPlaying()) s.Sprite.Stop();
                    s.Sprite.Animation = clip;
                    s.Sprite.Frame = s.Sprite.SpriteFrames.GetFrameCount(clip) - 1;
                }
                else if (s.Sprite.SpriteFrames.GetFrameCount(clip) <= 1)
                {
                    if (s.Sprite.IsPlaying()) s.Sprite.Stop();
                    s.Sprite.Animation = clip;
                    s.Sprite.Frame = 0;
                }
                else if (s.Sprite.Animation != clip || !s.Sprite.IsPlaying())
                    s.Sprite.Play(clip);
                AlignSlotSprite(slot, s);
            }

            // Overlays use resting-pose Height; still refresh after mount/appearance-driven PlayCurrent.
            RepositionOverlays();
        }

        /// <summary>First candidate clip (per BodyState/equip/weapon-type) that this slot's
        /// SpriteFrames actually contains. Missing art returns null (Unity Blank / invisible) —
        /// never substitutes a different motion (e.g. idle during attack) or an arbitrary first
        /// animation on the sheet.</summary>
        private string? ResolveClip(Slot s, string motion, int state)
        {
            var frames = s.Sprite.SpriteFrames;
            if (frames == null) return null;
            foreach (var cand in AnimationNames.Candidates(motion, state, Facing))
                if (frames.HasAnimation(cand)) return cand;

            // Unity CharacterAnimation.SetGraphic: missing clip → Animations/Blank (invisible).
            return null;
        }

        /// <summary>Spawn a battle line above this character; re-registers if the bridge sweep freed the container.</summary>
        public void AddBattleText(BattleTextType type, string text)
        {
            if (GameManager.Instance?.WorldTextBridge is not { } bridge) return;
            if (_battleText == null || !GodotObject.IsInstanceValid(_battleText) || _battleText.GetParent() == null)
            {
                _battleText = new Overlays.BattleText { Name = "BattleText", ZIndex = 20 };
                _battleText.LocalOffsetWorld = new Vector2(0, -40);
                bridge.Register(_battleText, this);
            }
            _battleTextManager ??= new();
            if (GameManager.Instance.CombineBattleText && Overlays.BattleTextMergeRule.TryGet(type, text, out var key, out var value))
            {
                void SpawnStart(string displayText)
                {
                    var line = _battleText!.AddText(type, displayText, Height, bridge.DisplayScale, bridge.WorldScale, accumulating: true);
                    if (line != null) _battleTextManager!.Attach(key, line);
                    else _battleTextManager!.Cancel(key);
                }

                var result = _battleTextManager.OnPacket(key, value);
                if (result.Action == Overlays.BattleTextMergeAction.Start)
                {
                    SpawnStart(result.DisplayText);
                    return;
                }
                if (_battleTextManager.TryGetHandle(key, out var handle)
                    && GodotObject.IsInstanceValid(handle) && handle.GetParent() == _battleText)
                {
                    handle.SetAccumulatedText(result.DisplayText);
                    return;
                }
                // The handle may point into a previously freed container; the parent check verifies the line still belongs to the current one.
                _battleTextManager.Cancel(key);
                SpawnStart(_battleTextManager.OnPacket(key, value).DisplayText);
                return;
            }
            _battleText.AddText(type, text, Height, bridge.DisplayScale, bridge.WorldScale);
        }

        /// <summary>Show a speech chat bubble above this character's head. Replaces any existing bubble.</summary>
        public void ShowChatBubble(string message)
        {
            // Destroy previous bubble if still alive (one bubble per character)
            if (_chatBubble != null && GodotObject.IsInstanceValid(_chatBubble))
                _chatBubble.QueueFree();

            if (GameManager.Instance?.WorldTextBridge is not { } bridge) return;

            _chatBubble = new Overlays.ChatBubble { Name = "ChatBubble" };
            // Register before SetText: AnchorOwner must be set for the bubble's self-anchoring, and the
            // bubble must be in the tree before measurement — the wrap branch reads an in-tree label's min size.
            bridge.Register(_chatBubble, this);
            _chatBubble.SetText(message, bridge.DisplayScale, bridge.WorldScale);
        }

        /// <summary>Show a spell impact animation at this character's origin. Spells stack (no replacement).</summary>
        public void ShowSpell(int animationId)
        {
            var s = new Overlays.SpellAnimation { Name = "Spell" };
            _visual.AddChild(s);
            if (!s.Setup(animationId)) { s.QueueFree(); return; }   // discard orphan on missing asset
            // Node origin is the feet (tile bottom edge); lift to the tile-cell center so the
            // effect is centered on the character's tile.
            s.Position = new Vector2(0, -Goose2Client.Map.MapCoords.TileSize / 2f);
        }

        /// <summary>Show an emote animation above this character. Replaces any existing emote.</summary>
        public void ShowEmote(int animationId)
        {
            if (_emote != null && GodotObject.IsInstanceValid(_emote))
                _emote.QueueFree();

            var e = new Overlays.EmoteAnimation
            {
                Name = "Emote",
                ZIndex = 20,
            };
            AddChild(e);

            if (!e.Setup(animationId))
            {
                e.QueueFree();
                _emote = null;
                return;
            }

            // Position above the body. Unity's (0.5, Height/32 - 0.75) offset was anchored at its
            // tile-center character origin, but this port's Character node origin is the feet (tile
            // bottom edge), so lift by half a tile to reach the tile cell — the same feet->center
            // correction ShowSpell already applies. Without it the emote lands a half-tile too low.
            e.Position = new Vector2(0.5f * 32f, -(Height - 0.75f * 32f) - Goose2Client.Map.MapCoords.TileSize / 2f);
            _emote = e;
        }
    }
}
