using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;

namespace Goose2Client
{
    public class HotkeySetting
    {
        public enum SlotType
        {
            Spell = 0,
            Item = 1
        }

        public int SlotNumber;
        public SlotType Type;

        public HotkeySetting() { }

        public HotkeySetting(int slotNumber, SlotType type)
        {
            this.SlotNumber = slotNumber;
            this.Type = type;
        }
    }

    public class WindowSettings
    {
        public Vector2 Position;
        public bool Visible;
        /// <summary>Canvas the window was saved on (native root window size). Legacy files lack
        /// the field → (0,0), which BaseWindow maps to <c>WindowPlacement.LegacyCanvas</c>.</summary>
        public Vector2I CanvasSize;
        // Saved-quad fields (pre-feature files lack all three → zero/false); the quad is written
        // only by the drag-end SetWindowSetting call, Placed is the placement-valid marker.
        public Vector2 Size;
        public float Factor;
        public bool Placed;
    }

    public class CharacterSettings
    {
        public static readonly JsonSerializerOptions JsonOptions = new()
        {
            IncludeFields = true
        };

        public HotkeySetting[] Hotkeys = Array.Empty<HotkeySetting>();

        public Dictionary<string, WindowSettings> WindowSettings = new();

        public Dictionary<string, object> Options = new();

        public string? MountName;

        public List<string> ChatTabs = new() { "Guild", "Group" };

        public List<EquipmentSet> EquipmentSets = new();

        private readonly string? characterName;

        public CharacterSettings() { }

        public CharacterSettings(string characterName)
        {
            this.characterName = characterName.ToLowerInvariant();

            if (!Load())
                LoadDefaultSettings();

            ApplyDefaults();
        }

        // Virtual: ProjectSettings.GlobalizePath aborts the process outside the engine, so the
        // xUnit suite redirects the path via a subclass.
        protected virtual string GetFilePath()
        {
            return Path.Combine(ProjectSettings.GlobalizePath("user://"), $"{characterName}-settings.json");
        }

        public bool Load()
        {
            var filePath = GetFilePath();
            if (!File.Exists(filePath))
                return false;

            var fileContents = File.ReadAllText(filePath);

            CharacterSettings? deserialized;
            try
            {
                deserialized = JsonSerializer.Deserialize<CharacterSettings>(fileContents, JsonOptions);
            }
            catch (Exception e)
            {
                // Corrupt/partial settings file (e.g. a truncated write) must never crash login;
                // fall back to defaults. (FromJson covers the non-file path with the same guarantee.)
                GD.PushWarning($"Settings load failed for {filePath}, using defaults: {e.Message}");
                return false;
            }

            if (deserialized == null) return false;

            this.Hotkeys = deserialized.Hotkeys;
            this.WindowSettings = deserialized.WindowSettings;
            this.Options = deserialized.Options;
            this.MountName = deserialized.MountName;
            this.ChatTabs = deserialized.ChatTabs;
            this.EquipmentSets = deserialized.EquipmentSets ?? new();

            return true;
        }

        public void ApplyDefaults()
        {
            Hotkeys ??= GetDefaultHotkeys();
            if (Hotkeys.Length < 30)
            {
                var newHotkeys = GetDefaultHotkeys();
                Array.Copy(Hotkeys, newHotkeys, Hotkeys.Length);
                Hotkeys = newHotkeys;
            }
            WindowSettings ??= new();
            Options ??= new();
            MigrateLegacyRenderMode();
            ChatTabs ??= new List<string> { "Guild", "Group" };
            if (EquipmentSets == null) EquipmentSets = new();
        }

        // Pre-slider setting: the bool "RenderMode" (true = Native1x) becomes the int
        // "RenderScale" (1 = native, 2 = the old default). Values may be in-memory bools or
        // JsonElements depending on how the dictionary was populated.
        private void MigrateLegacyRenderMode()
        {
            if (!Options.Remove(Goose2Client.Options.RenderMode, out var old))
                return;
            if (Options.ContainsKey(Goose2Client.Options.RenderScale))
                return;
            bool native = old is bool b ? b : old is JsonElement je && je.ValueKind == JsonValueKind.True;
            Options[Goose2Client.Options.RenderScale] = native ? 1 : 2;
        }

        /// <summary>Deserialize settings JSON with null-guards; never throws on partial/corrupt input.</summary>
        public static CharacterSettings FromJson(string? json)
        {
            CharacterSettings? result = null;
            if (json != null)
            {
                try { result = JsonSerializer.Deserialize<CharacterSettings>(json, JsonOptions); }
                catch (System.Exception) { result = null; }
            }
            result ??= new CharacterSettings();
            result.ApplyDefaults();
            return result;
        }

        private HotkeySetting[] GetDefaultHotkeys()
        {
            var hotkeys = new HotkeySetting[30];
            for (int i = 0; i < hotkeys.Length; i++)
                hotkeys[i] = new HotkeySetting(-1, HotkeySetting.SlotType.Item);

            return hotkeys;
        }

        public void LoadDefaultSettings()
        {
            Hotkeys = GetDefaultHotkeys();

            WindowSettings = new();
            Options = new();
        }

        public void Save()
        {
            var filePath = GetFilePath();
            var fileContents = JsonSerializer.Serialize(this, JsonOptions);

            File.WriteAllText(filePath, fileContents);
        }

        public WindowSettings? GetWindowSettings(string windowName)
        {
            if (WindowSettings.TryGetValue(windowName, out var settings))
                return settings;

            return null;
        }

        private WindowSettings GetOrCreateWindowSettings(string windowName)
        {
            var settings = GetWindowSettings(windowName);
            if (settings == null)
            {
                settings = new WindowSettings();
                WindowSettings[windowName] = settings;
            }
            return settings;
        }

        public void SetWindowSetting(string windowName, Vector2? position = null)
        {
            var settings = GetOrCreateWindowSettings(windowName);
            if (position.HasValue)
                settings.Position = position.Value;
            Save();
        }

        // Visibility-only: the toggle/close path must not touch the saved quad (Size/Factor are
        // not live at close time — writing Position/CanvasSize without them would corrupt it).
        public void SetWindowVisible(string windowName, bool visible)
        {
            var settings = GetOrCreateWindowSettings(windowName);
            settings.Visible = visible;
            Save();
        }

        public void ResetWindowSettings()
        {
            WindowSettings = new();
            Save();
        }

        public void SetChatTabs(IEnumerable<string> tabs)
        {
            ChatTabs = new List<string>(tabs);
            Save();
        }

        // Drag-end save: the ONLY writer of the full quad (all four fields atomically; Placed
        // must never be set with an incomplete quad — Part 1B trusts a Placed quad wholesale).
        public void SetWindowSetting(string windowName, Vector2 position, Vector2 size, float factor, bool? visible, Vector2I canvas)
        {
            var settings = GetOrCreateWindowSettings(windowName);
            settings.Position = position;
            settings.Size = size;
            settings.Factor = factor;
            if (visible.HasValue)
                settings.Visible = visible.Value;
            settings.CanvasSize = canvas;
            settings.Placed = true;
            Save();
        }

        public T? GetOption<T>(string key, T? defaultValue = default)
        {
            if (Options.TryGetValue(key, out var value))
            {
                if (value is T t) return t;
                if (value is JsonElement je) return je.Deserialize<T>(JsonOptions)!;
                return (T)Convert.ChangeType(value, typeof(T))!;
            }
            return defaultValue;
        }
    }
}
