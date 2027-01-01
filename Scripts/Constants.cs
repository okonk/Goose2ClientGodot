using System;

namespace Goose2Client
{
    public static class Constants
    {
        public const int SpellbookSlotsPerPage = 30;

        public const string Walking = "Walking";
        public const string Direction = "Direction";
        public const string BodyState = "Body State";
        public const string Equipped = "Equipped";
        public const string Cast = "DoCast";
        public const string Attack = "DoAttack";
        public const string Mounted = "Mounted";

        public const string NamesLayer = "Names";
        public const string HealthBarsLayer = "HealthBars";
        public const string TooltipsLayer = "Tooltips";

        /// <summary>Absolute z for overhead name labels. Above all map TileMapLayers
        /// (ground 0–30, roofs 40) and Y-sorted objects/characters (15), matching Unity's
        /// dedicated Names sorting layer. The label lives on the WorldTextBridge CanvasLayer and is
        /// hidden instead while a visible roof band covers the character's tile (roof draws above names).</summary>
        public const int NamesZIndex = 100;
    }

    public enum ItemUseType
    {
        NoUse = 0,
        OneTime,
        Armor,
        Weapon,
        Scroll,
        HairDye,
        Letter,
        Money,
        Recipe,
    }

    public enum ItemSlots
    {
        Helmet = 0,
        Shield,
        OneHanded,
        TwoHanded,
        Ring,
        Necklace,
        Pauldrons,
        Cloak,
        Belt,
        Gloves,
        Chest,
        Pants,
        Shoes,
        Mount,
        Misc = 20,
    }

    public enum ItemMaterial
    {
        None = 0,
        Plate = 10,
        Leather,
        Cloth,
        Mail,
        OneHandedSword,
        TwoHandedSword,
        OneHandedBlunt,
        TwoHandedBlunt,
        OneHandedPierce,
        TwoHandedPierce,
        Fist,
    }

    public enum ItemSlotType
    {
        None = 0,
        Helmet,
        Chestpiece,
        Pauldrons,
        Gloves,
        Pants,
        Shoes,
        Cloak,
        Belt,
        Necklace,
        Bracelet,
        Weapon,
        Shield,
        Mount
    }

    [Flags]
    public enum ItemFlags
    {
        Lore = 1,
        BindOnPickup = 2,
        ShortTerm = 4,
        Unique = 8,
        Event = 16,
        Costume = 32,
        Donation = 64,
        BindOnEquip = 128,
        BreakOnDeath = 256,
    }

    public enum ChatType
    {
        Chat = 1,
        Guild,
        Group,
        Melee,
        Spells,
        Tell,
        Server,
        Client = 8,
    }

    public enum NoticeType
    {
        Info = 0,
        Quest = 1,
        BuffOn = 2,
        BuffOff = 3,
    }

    public enum SpellTargetType
    {
        None = 0,
        NPC = 1,
        NPCPlayer = 2,
        Player = 3,
    }

    public enum CharacterType
    {
        Player = 1,
        Monster = 2,
        Vendor = 10,
        Banker = 11,
        Quest = 12,
        Pet = 13,
        Ambient = 14
    }

    public static class Options
    {
        public const string TargetFiltering = "TargetFiltering";
        public const string ShowSpiritBar = "ShowSpiritBar";
        public const string SpiritBarShown = "SpiritBarShown";
        /// <summary>World render scale (1–3, default 2): minimum integer display scale; 1 = native 1:1 fill.</summary>
        public const string RenderScale = "RenderScale";
        /// <summary>Legacy bool setting (true = Native1x), migrated to <see cref="RenderScale"/> on load.</summary>
        public const string RenderMode = "RenderMode";
        public const string UiScaleMode = "UiScaleMode";
        public const string UiScaleValue = "UiScaleValue";
        public const string Minimap = "Minimap";
        public const string MinimapOpacity = "MinimapOpacity";
        public const string LockHudWindows = "LockHudWindows";
        /// <summary>Target reticle outline as "#rrggbb" hex; unset means white.</summary>
        public const string TargetBoxColor = "TargetBoxColor";
        /// <summary>Overhead name display: see <see cref="Goose2Client.Character.NameDisplayMode"/>. Default PlayersOnly.</summary>
        public const string NameDisplay = "NameDisplay";
        public const string CombineBattleText = "CombineBattleText";
        public const string CharacterShadows = "CharacterShadows";
        public const string MapShadows = "MapShadows";
        public const string ShowChatTimestamps = "ShowChatTimestamps";
        public const string ChatUse24HourTime = "ChatUse24HourTime";
    }
}
