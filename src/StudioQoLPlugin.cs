using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StudioQoL
{
    /// <summary>
    /// CharaStudio quality of life: Random button, scene durations, Favorite / History / Most Used folders
    /// in BrowserFolders' card lists, and hotkeys for selecting female characters, freeing stuck hair and removing mosaic.
    /// </summary>
    [BepInPlugin(Guid, "Studio QoL", Version)]
    [BepInDependency(BrowserFoldersGuid)]
    // The old DLL left in plugins would patch everything twice, BepInEx skips this plugin and logs why instead
    [BepInIncompatibility(OldGuid)]
    [BepInProcess("CharaStudio")]
    public class StudioQoLPlugin : BaseUnityPlugin
    {
        public const string Guid = "vaz1306011.KK_StudioQoL";
        public const string Version = "1.5.0";
        private const string BrowserFoldersGuid = "marco.FolderBrowser";

        internal static new ManualLogSource Logger { get; private set; }
        internal static StudioQoLPlugin Instance { get; private set; }
        internal static ConfigEntry<float> RandomMinDuration { get; private set; }
        internal static ConfigEntry<float> ListMinDuration { get; private set; }
        internal static ConfigEntry<int> HistoryLimit { get; private set; }
        internal static ConfigEntry<int> MostUsedLimit { get; private set; }
        internal static ConfigEntry<KeyboardShortcut> SelectFemaleKey { get; private set; }
        internal static ConfigEntry<bool> DisableIme { get; private set; }
        internal static ConfigEntry<int> UiScalePercent { get; private set; }
        internal static ConfigEntry<bool> ShowSceneLoad { get; private set; }
        internal static ConfigEntry<bool> ShowSceneImport { get; private set; }
        internal static ConfigEntry<bool> ShowSceneCancel { get; private set; }
        internal static ConfigEntry<bool> ShowSceneDelete { get; private set; }
        internal static ConfigEntry<bool> ShowOriginal { get; private set; }

        internal static ConfigEntry<KeyboardShortcut> HairColliderKey { get; private set; }
        internal static ConfigEntry<KeyboardShortcut> DumpHairKey { get; private set; }
        internal static ConfigEntry<string> HairColliderKeywords { get; private set; }
        internal static ConfigEntry<bool> ColliderPromptEnabled { get; private set; }
        internal static ConfigEntry<bool> UncensorPromptEnabled { get; private set; }
        internal static ConfigEntry<bool> WhiteBallPromptEnabled { get; private set; }
        internal static ConfigEntry<Vector2> PromptPosition { get; private set; }

        internal static ConfigEntry<KeyboardShortcut> DecensorKey { get; private set; }
        internal static ConfigEntry<KeyboardShortcut> DumpMaterialsKey { get; private set; }
        internal static ConfigEntry<bool> RemoveFrame { get; private set; }
        internal static ConfigEntry<string> HiddenNames { get; private set; }

        // Categories are listed alphabetically, in the config file and in ConfigurationManager alike
        private const string DebugSection = "Troubleshooting";
        private const int HotkeyOrder = 100;

        /// <summary>
        /// Binds a setting that used to be under another section or key, taking over the value set there. The old entry is left
        /// as an orphan by BepInEx when nothing binds it, it is dropped so the next save doesn't write it again.
        /// </summary>
        private ConfigEntry<T> BindMoved<T>(string section, string key, string oldSection, string oldKey, T defaultValue, string description)
        {
            // A hotkey is listed first in its category, ahead of the settings for what it does
            var tags = typeof(T) == typeof(KeyboardShortcut) ? new object[] { new ConfigurationManagerAttributes { Order = HotkeyOrder } } : new object[0];
            var entry = Config.Bind(section, key, defaultValue, new ConfigDescription(description, null, tags));
            var orphans = Traverse.Create(Config).Property("OrphanedEntries").GetValue<System.Collections.Generic.Dictionary<ConfigDefinition, string>>();
            var old = new ConfigDefinition(oldSection, oldKey);
            if (orphans != null && orphans.TryGetValue(old, out var value))
            {
                entry.SetSerializedValue(value);
                orphans.Remove(old);
                Config.Save();
            }
            return entry;
        }

        private void Awake()
        {
            Logger = base.Logger;
            Instance = this;

            MigrateFromOldName();

            HistoryLimit = Config.Bind("History", "Maximum cards per type", 50,
                new ConfigDescription("How many recently used scene / female / male cards the History folder keeps, the oldest are deleted. Set to 0 to keep all.",
                                      new AcceptableValueRange<int>(0, 1000)));

            MostUsedLimit = Config.Bind("History", "Maximum most used cards per type", 50,
                new ConfigDescription("How many of the most used scene / female / male cards the Most Used folder keeps. Set to 0 to keep all.",
                                      new AcceptableValueRange<int>(0, 1000)));

            RandomMinDuration = Config.Bind("Scene", "Random minimum duration (seconds)", 0f,
                new ConfigDescription("Random only picks scene cards whose Timeline lasts at least this long. Cards without Timeline count as 0. Set to 0 to pick any scene.",
                                      new AcceptableValueRange<float>(0f, 3600f)));

            ListMinDuration = Config.Bind("Scene", "List minimum duration (seconds)", 0f,
                new ConfigDescription("Scene cards whose Timeline is shorter than this are left out of the scene load list. Cards without Timeline count as 0. Set to 0 to list every scene. Applies when the list is refreshed (reopen the list or press Refresh thumbnails).",
                                      new AcceptableValueRange<float>(0f, 3600f)));

            UiScalePercent = Config.Bind("General", "UI scale (%)", 100,
                new ConfigDescription("Size of the plugins' UI: the windows of BrowserFolders, this settings window and other plugins drawn the same way (IMGUI), and the prompts of this plugin. They are scaled with the screen height like the game's own UI, 100 is the size they have at 1080p. Sizes a plugin fixes itself (some widths, check boxes, scroll bars) stay as they are.",
                                      new AcceptableValueRange<int>(50, 300)));

            const string buttonsNote = " Delete stays at the right edge, the remaining buttons line up from the left.";
            // Listed in the order the buttons are in the row
            System.Func<int, ConfigurationManagerAttributes> order = n => new ConfigurationManagerAttributes { Order = n };
            ShowSceneLoad = Config.Bind("Buttons", "Scene panel Load", true, new ConfigDescription("Show the Load button of the scene load panel." + buttonsNote, null, order(5)));
            ShowSceneImport = Config.Bind("Buttons", "Scene panel Import", true, new ConfigDescription("Show the Import button of the scene load panel." + buttonsNote, null, order(4)));
            ShowOriginal = Config.Bind("Buttons", "Original", true, new ConfigDescription("Show the Original button (scene load panel and character list) for cards in Favorite / History / Most Used, which goes to the card they were copied from." + buttonsNote, null, order(3)));
            ShowSceneCancel = Config.Bind("Buttons", "Scene panel Cancel", true, new ConfigDescription("Show the Cancel button of the scene load panel (Esc or clicking outside the panel also closes it)." + buttonsNote, null, order(2)));
            ShowSceneDelete = Config.Bind("Buttons", "Scene panel Delete", true, new ConfigDescription("Show the Delete button of the scene load panel." + buttonsNote, null, order(1)));
            foreach (var entry in new[] { ShowSceneLoad, ShowSceneImport, ShowSceneCancel, ShowSceneDelete, ShowOriginal })
                entry.SettingChanged += (sender, args) => OriginalLocator.Refresh();

            SelectFemaleKey = BindMoved("Character", "Select female characters", "Hotkeys", "Select female characters", new KeyboardShortcut(KeyCode.F, KeyCode.LeftControl, KeyCode.LeftShift),
                "Selects the female characters in the scene that share a name. Press again to move on to the next name.");

            DisableIme = BindMoved("General", "Turn off IME outside text fields", "Hotkeys", "Turn off IME outside text fields", true,
                "A Chinese / Japanese input method takes Shift for itself, so hotkeys with Shift don't work while it is on. This turns the input method off for the studio while no text field has focus; clicking into a text field turns it back on.");

            HairColliderKey = BindMoved("Hair", "Free hair from colliders", "Hotkeys", "Free hair from colliders", new KeyboardShortcut(KeyCode.J, KeyCode.LeftControl),
                "Switches the hair collider block on and off (off by default). While on, the scene's colliders (see Collider name keywords) don't affect the hair of any character, including hair made from accessories. Fixes hair stuck to a j694 collider. Loading or resetting the scene switches it off.");

            HairColliderKeywords = Config.Bind("Hair", "Collider name keywords", "j694,DynamicBoneCollider",
                "Comma separated. Colliders on scene items whose name contains any of these (case insensitive) are removed from the hair. Characters' own colliders are never touched.");

            ColliderPromptEnabled = Config.Bind("Hair", "Prompt after changing character", true,
                "While the hair collider block is off, changing a character in a scene with such a collider asks next to the workspace whether to switch it on. Asked only once per scene, and not after the hotkey was used in it.");

            UncensorPromptEnabled = Config.Bind("Character", "Prompt to keep uncensor after changing character", true,
                "When a replaced character has another Uncensor Selector choice (body, penis, balls) than the character originally in its place, asks next to the workspace whether to use the original's. Asked only once per scene; once confirmed, later replacements follow without asking until another scene is loaded.");

            WhiteBallPromptEnabled = Config.Bind("Scene", "Prompt to hide white balls", true,
                "When a loaded scene has items from mods that aren't installed, which the studio shows as white balls, asks next to the workspace whether to hide them. Only the balls are hidden, what is attached to them stays; loading the scene again shows them.");

            PromptPosition = Config.Bind("Prompts", "Position", new Vector2(-1f, -1f),
                "Where the questions shown after changing a character appear: their top right corner as fractions of the screen from the bottom left, set by dragging them. -1, -1 places them next to the workspace.");

            WorkspaceTreeButton.Init();

            DecensorKey = BindMoved("Mosaic", "Remove mosaic", "Hotkeys", "Remove mosaic", new KeyboardShortcut(KeyCode.Z, KeyCode.LeftControl, KeyCode.LeftShift),
                "Hides the mosaic of the scene items (Custom/Pixelate shader, CensorEffectMat* / blur_* materials) without hiding the items themselves. Load the scene again to undo.");

            RemoveFrame = Config.Bind("Mosaic", "Remove frame", true,
                "Remove mosaic also removes the scene's frame image.");

            HiddenNames = Config.Bind("Mosaic", "Hidden object names", "watermark",
                "Comma separated. Remove mosaic also hides the folders and items whose name in the workspace contains any of these (case insensitive), together with everything under them. Leave empty to hide none.");

            // Debug hotkeys go in a category of their own, named to come last in the list
            DumpHairKey = BindMoved(DebugSection, "Dump hair colliders", "Hotkeys", "Dump hair colliders (debug)",
                new KeyboardShortcut(KeyCode.J, KeyCode.LeftControl, KeyCode.LeftAlt),
                "Writes the selected characters' colliders and hair bone settings to the BepInEx log, for debugging hair clipping.");

            DumpMaterialsKey = BindMoved(DebugSection, "Dump item materials", "Hotkeys", "Dump item materials (debug)",
                new KeyboardShortcut(KeyCode.Z, KeyCode.LeftControl, KeyCode.LeftAlt),
                "Writes the renderers, materials, shaders and textures of the selected items (all items when none is selected) to the BepInEx log, for finding mosaic that Remove mosaic misses.");

            SceneDurations.Load(System.IO.Path.Combine(Paths.CachePath, "KK_StudioQoL.durations.tsv"));

            var target = AccessTools.Method("BrowserFolders.BaseFolderBrowser:DrawBaseControlButtons");
            if (target == null)
            {
                Logger.LogError("BrowserFolders.BaseFolderBrowser.DrawBaseControlButtons not found, is the installed BrowserFolders version supported?");
                return;
            }

            var harmony = new Harmony(Guid);
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(Hooks), nameof(Hooks.DrawButtonsPrefix)));

            // Called by the Refresh thumbnails button and when BrowserFolders notices folder changes
            harmony.PatchAll(typeof(SceneHooks));
            harmony.PatchAll(typeof(SceneThumbnails));
            harmony.PatchAll(typeof(CharaHooks));
            harmony.PatchAll(typeof(SceneUseHooks));
            harmony.PatchAll(typeof(CharaUseHooks));
            harmony.PatchAll(typeof(ColliderPrompt));
            harmony.PatchAll(typeof(UncensorKeeper));
            harmony.PatchAll(typeof(WhiteBalls));

            harmony.Patch(target, prefix: new HarmonyMethod(typeof(FolderTreeButtons), nameof(FolderTreeButtons.DrawButtonsPrefix)) { priority = Priority.Low });

            var window = AccessTools.Method("BrowserFolders.BaseFolderBrowser:DrawFolderWindow");
            if (window != null)
                harmony.Patch(window, prefix: new HarmonyMethod(typeof(UiScale), nameof(UiScale.DrawFolderWindowPrefix)));
            else
                Logger.LogWarning("BrowserFolders.BaseFolderBrowser.DrawFolderWindow not found, its rows may be cut off after changing UI scale");

            var configWindow = AccessTools.Method("ConfigurationManager.ConfigurationManager:CalculateWindowRect");
            if (configWindow != null)
                harmony.Patch(configWindow, postfix: new HarmonyMethod(typeof(UiScale), nameof(UiScale.ConfigWindowRectPostfix)));

            var row = AccessTools.Method("BrowserFolders.FolderTreeView:DisplayObjectTreeHelper");
            if (row != null)
                harmony.Patch(row, prefix: new HarmonyMethod(typeof(Favorites), nameof(Favorites.DrawTreeRowPrefix)));
            else
                Logger.LogWarning("BrowserFolders.FolderTreeView.DisplayObjectTreeHelper not found, the Favorite folder will not show in the tree");

            var refresh = AccessTools.Method("BrowserFolders.FolderTreeView:ResetTreeCache");
            if (refresh != null)
                harmony.Patch(refresh, postfix: new HarmonyMethod(typeof(Hooks), nameof(Hooks.RefreshPostfix)));
            else
                Logger.LogWarning("BrowserFolders.FolderTreeView.ResetTreeCache not found, the card list will not refresh with BrowserFolders");
        }

        private const string OldGuid = "vaz1306011.KK_RandomCardPicker";
        private const string OldCachePrefix = "KK_RandomCardPicker.";
        private const string CachePrefix = "KK_StudioQoL.";

        /// <summary>
        /// The plugin used to be KK_RandomCardPicker: moves its config and cache files to the new names once,
        /// so settings, scene durations, usage counts and copy links carry over.
        /// </summary>
        private void MigrateFromOldName()
        {
            try
            {
                // The config file isn't written until the first Bind, so it can still be replaced and reloaded here
                var oldConfig = System.IO.Path.Combine(Paths.ConfigPath, OldGuid + ".cfg");
                if (System.IO.File.Exists(oldConfig) && !System.IO.File.Exists(Config.ConfigFilePath))
                {
                    System.IO.File.Move(oldConfig, Config.ConfigFilePath);
                    Config.Reload();
                    Logger.LogInfo("Moved settings from " + oldConfig);
                }

                foreach (var name in new[] { "durations.tsv", "usage.tsv", "links.tsv" })
                {
                    var oldPath = System.IO.Path.Combine(Paths.CachePath, OldCachePrefix + name);
                    var newPath = System.IO.Path.Combine(Paths.CachePath, CachePrefix + name);
                    if (System.IO.File.Exists(oldPath) && !System.IO.File.Exists(newPath))
                        System.IO.File.Move(oldPath, newPath);
                }
            }
            catch (System.Exception ex)
            {
                Logger.LogError("Failed to move files from KK_RandomCardPicker: " + ex);
            }
        }

        private void LateUpdate()
        {
            try
            {
                ScenePicker.ApplyRestoredPage();
            }
            catch (System.Exception ex)
            {
                Logger.LogError(ex);
                ScenePicker.CancelRestoredPage();
            }

            try
            {
                ScenePageWheel.LateUpdate();
            }
            catch (System.Exception ex)
            {
                Logger.LogError(ex);
            }

            try
            {
                SceneLoadPanel.LateUpdate();
            }
            catch (System.Exception ex)
            {
                Logger.LogError(ex);
            }

            try
            {
                SelectionFlash.LateUpdate();
            }
            catch (System.Exception ex)
            {
                Logger.LogError(ex);
            }
        }

        private void OnGUI()
        {
            try
            {
                UiScale.OnGUI();
            }
            catch (System.Exception ex)
            {
                Logger.LogError(ex);
            }
        }

        private void Update()
        {
            try
            {
                ImeGuard.Update();
            }
            catch (System.Exception ex)
            {
                Logger.LogError(ex);
            }

            try
            {
                FemaleSelector.Update();
            }
            catch (System.Exception ex)
            {
                Logger.LogError(ex);
            }

            try
            {
                ScenePageWheel.Update();
            }
            catch (System.Exception ex)
            {
                Logger.LogError(ex);
            }

            try
            {
                SceneLoadPanel.Update();
            }
            catch (System.Exception ex)
            {
                Logger.LogError(ex);
            }

            try
            {
                SceneThumbnails.Update();
            }
            catch (System.Exception ex)
            {
                Logger.LogError(ex);
            }

            try
            {
                HairColliders.Update();
                ColliderPrompt.Update();
            }
            catch (System.Exception ex)
            {
                Logger.LogError(ex);
            }

            try
            {
                UncensorKeeper.Update();
                WhiteBalls.Update();
                SidePrompt.Update();
            }
            catch (System.Exception ex)
            {
                Logger.LogError(ex);
            }

            if (SelectFemaleKey.Value.IsDown())
            {
                try
                {
                    FemaleSelector.SelectNext();
                }
                catch (System.Exception ex)
                {
                    Logger.LogError(ex);
                }
            }

            if (DumpHairKey.Value.IsDown())
            {
                try
                {
                    HairColliders.Dump();
                }
                catch (System.Exception ex)
                {
                    Logger.LogError(ex);
                }
            }

            if (HairColliderKey.Value.IsDown())
            {
                try
                {
                    HairColliders.Toggle();
                }
                catch (System.Exception ex)
                {
                    Logger.LogError(ex);
                }
            }

            if (DumpMaterialsKey.Value.IsDown())
            {
                try
                {
                    Decensor.Dump();
                }
                catch (System.Exception ex)
                {
                    Logger.LogError(ex);
                }
            }

            if (DecensorKey.Value.IsDown())
            {
                try
                {
                    Decensor.Apply();
                }
                catch (System.Exception ex)
                {
                    Logger.LogError(ex);
                }
            }
        }

        /// <summary>True while an input field has focus, hotkeys are ignored so typing doesn't trigger them.</summary>
        internal static bool IsTyping()
        {
            var selected = EventSystem.current?.currentSelectedGameObject;
            return selected != null && selected.GetComponent<InputField>() != null;
        }

        private void OnApplicationQuit()
        {
            SceneDurations.Save();
        }

        private static class SceneHooks
        {
            // Before the list reads the cards, so Favorite / History / Most Used show the current version
            [HarmonyPrefix]
            [HarmonyPatch(typeof(Studio.SceneLoadScene), "InitInfo")]
            internal static void InitInfoPrefix()
            {
                SyncLinks();
            }

            // Before other plugins' postfixes: Studio Scene Navigation copies the list here to work out the page of the
            // last loaded scene, with the unfiltered list it would move to the wrong page a frame later
            [HarmonyPostfix]
            [HarmonyPriority(Priority.First)]
            [HarmonyPatch(typeof(Studio.SceneLoadScene), "InitInfo")]
            internal static void InitInfoPostfix(Studio.SceneLoadScene __instance)
            {
                try
                {
                    ScenePicker.FilterList(__instance);
                    ScenePicker.RestoreLeftPage(__instance);
                }
                catch (System.Exception ex)
                {
                    Logger.LogError(ex);
                }
            }

            [HarmonyPrefix]
            [HarmonyPatch(typeof(Studio.SceneLoadScene), "OnSelectDeleteYes")]
            internal static void OnSelectDeleteYesPrefix()
            {
                ScenePicker.KeepPageOnDelete();
            }

            [HarmonyPrefix]
            [HarmonyPriority(Priority.First)]
            [HarmonyPatch(typeof(Studio.SceneLoadScene), "SetPage")]
            internal static void SetPagePrefix(Studio.SceneLoadScene __instance, ref int _page)
            {
                try
                {
                    ScenePageWheel.KeepHeldPage(__instance, ref _page);
                    SceneThumbnails.BeforeSetPage(__instance, _page);
                }
                catch (System.Exception ex)
                {
                    Logger.LogError(ex);
                }
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(Studio.SceneLoadScene), "SetPage")]
            internal static void SetPagePostfix(Studio.SceneLoadScene __instance)
            {
                try
                {
                    SceneThumbnails.AfterSetPage(__instance, Traverse.Create(__instance).Field("listPath").GetValue<System.Collections.Generic.List<string>>());
                    ScenePicker.UpdateThumbnailLabels(__instance);
                    ScenePageWheel.Attach(__instance);
                    ScenePageWheel.PrefetchNeighbour(__instance);
                }
                catch (System.Exception ex)
                {
                    Logger.LogError(ex);
                }
            }

            // Runs for both a normal click and the Random button, as it calls the same method
            [HarmonyPostfix]
            [HarmonyPatch(typeof(Studio.SceneLoadScene), nameof(Studio.SceneLoadScene.OnClickThumbnail))]
            internal static void OnClickThumbnailPostfix(Studio.SceneLoadScene __instance)
            {
                try
                {
                    ScenePicker.UpdateDurationLabel(__instance);
                    ScenePicker.UpdateStar(__instance);
                    OriginalLocator.UpdateScene(__instance);
                    SceneLoadPanel.Watch(__instance);
                }
                catch (System.Exception ex)
                {
                    Logger.LogError(ex);
                }
            }
        }

        private static class SceneUseHooks
        {
            // Prefix: the selection is still there, the game may clear it once the scene is loaded
            [HarmonyPrefix]
            [HarmonyPatch(typeof(Studio.SceneLoadScene), "LoadScene")]
            internal static void LoadScenePrefix(string _path)
            {
                History.Record("scene", _path);
            }

            [HarmonyPrefix]
            [HarmonyPatch(typeof(Studio.SceneLoadScene), "OnClickImport")]
            internal static void OnClickImportPrefix(Studio.SceneLoadScene __instance)
            {
                Record("scene", () => ScenePicker.GetSelectedPath(Traverse.Create(__instance)));
            }

            // Runs after BrowserFolders moved the save into the folder picked in the tree. Favorite / History /
            // Most Used hold copies that get deleted (unstarring, or past the card limit), a scene saved there would
            // be lost, so save it to the default scene folder instead.
            [HarmonyPrefix]
            [HarmonyPriority(Priority.Last)]
            [HarmonyPatch(typeof(Studio.SceneInfo), nameof(Studio.SceneInfo.Save), typeof(string))]
            internal static void SaveScenePrefix(ref string _path)
            {
                try
                {
                    if (string.IsNullOrEmpty(_path)) return;
                    var folder = SubfolderPicker.Normalize(System.IO.Path.GetDirectoryName(_path));
                    if (folder != SubfolderPicker.Normalize(Favorites.GetFolder("scene"))
                        && folder != SubfolderPicker.Normalize(History.GetFolder("scene"))
                        && folder != SubfolderPicker.Normalize(MostUsed.GetFolder("scene"))) return;

                    var target = System.IO.Path.Combine(System.IO.Path.Combine(System.IO.Path.Combine(Paths.GameRootPath, "UserData"), "studio"), "scene");
                    System.IO.Directory.CreateDirectory(target);
                    _path = System.IO.Path.Combine(target, System.IO.Path.GetFileName(_path));
                }
                catch (System.Exception ex)
                {
                    Logger.LogError(ex);
                }
            }
        }

        private static class CharaUseHooks
        {
            [HarmonyPrefix]
            [HarmonyPatch(typeof(Studio.CharaList), "LoadCharaFemale")]
            [HarmonyPatch(typeof(Studio.CharaList), "ChangeCharaFemale")]
            internal static void FemalePrefix(Studio.CharaList __instance)
            {
                Record("female", () => CharaPicker.GetSelectedPath(__instance));
            }

            [HarmonyPrefix]
            [HarmonyPatch(typeof(Studio.CharaList), "LoadCharaMale")]
            [HarmonyPatch(typeof(Studio.CharaList), "ChangeCharaMale")]
            internal static void MalePrefix(Studio.CharaList __instance)
            {
                Record("male", () => CharaPicker.GetSelectedPath(__instance));
            }
        }

        // An exception thrown from a prefix would stop the game's own load, so reading the selection is guarded too
        private static void Record(string kind, System.Func<string> getFile)
        {
            try
            {
                History.Record(kind, getFile());
            }
            catch (System.Exception ex)
            {
                Logger.LogError(ex);
            }
        }

        private static void SyncLinks()
        {
            try
            {
                CardLinks.SyncAll();
            }
            catch (System.Exception ex)
            {
                Logger.LogError(ex);
            }
        }

        private static class CharaHooks
        {
            [HarmonyPrefix]
            [HarmonyPatch(typeof(Studio.CharaList), "InitCharaList")]
            internal static void InitCharaListPrefix()
            {
                SyncLinks();
            }

            // Hovering a name previews that card without selecting it; the game calls this again for the selected card when the mouse leaves
            [HarmonyPostfix]
            [HarmonyPatch(typeof(Studio.CharaList), "LoadCharaImage")]
            internal static void LoadCharaImagePostfix(Studio.CharaList __instance, int _idx)
            {
                try
                {
                    CharaPicker.UpdateStar(__instance, _idx);
                }
                catch (System.Exception ex)
                {
                    Logger.LogError(ex);
                }
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(Studio.CharaList), "InitCharaList")]
            internal static void InitCharaListPostfix(Studio.CharaList __instance)
            {
                try
                {
                    CharaPicker.SortUsageByTime(__instance);
                    // The game clears the preview when the list is rebuilt
                    CharaPicker.UpdateStar(__instance);
                    OriginalLocator.UpdateChara(__instance);
                }
                catch (System.Exception ex)
                {
                    Logger.LogError(ex);
                }
            }

            // Runs for both a normal click and the Random button, as it calls the same method
            [HarmonyPostfix]
            [HarmonyPatch(typeof(Studio.CharaList), "OnSelectChara")]
            internal static void OnSelectCharaPostfix(Studio.CharaList __instance)
            {
                try
                {
                    CharaPicker.UpdateStar(__instance);
                    OriginalLocator.UpdateChara(__instance);
                }
                catch (System.Exception ex)
                {
                    Logger.LogError(ex);
                }
            }
        }

        private static class Hooks
        {
            // Prefix so Random is the first button. Parameter name must match the original method's parameter
            internal static void DrawButtonsPrefix(object instance)
            {
                var picker = GetPicker(instance);
                if (picker == null) return;
                OriginalLocator.SetBrowser(instance, instance.GetType().FullName == SceneFoldersType);

                var count = instance.GetType().FullName == SceneFoldersType ? GetCountText(instance) : null;
                if (GUILayout.Button(string.IsNullOrEmpty(count) ? "Random" : "Random  " + count))
                {
                    try
                    {
                        // Right click goes back to the previous Random pick
                        picker(instance, Event.current.button == 1);
                    }
                    catch (System.Exception ex)
                    {
                        Logger.LogError(ex);
                    }
                }
                GUILayout.Space(1);
            }

            internal static void RefreshPostfix()
            {
                SubfolderPicker.InvalidateCache();
                SceneScan.Cancel();
            }

            private const string SceneFoldersType = "BrowserFolders.Studio.SceneFolders";

            private static string GetCountText(object instance)
            {
                try
                {
                    return ScenePicker.GetCountText(instance);
                }
                catch (System.Exception ex)
                {
                    Logger.LogError(ex);
                    return string.Empty;
                }
            }

            private static System.Action<object, bool> GetPicker(object instance)
            {
                switch (instance?.GetType().FullName)
                {
                    case "BrowserFolders.Studio.StudioCharaFolders": return CharaPicker.PickRandom;
                    case SceneFoldersType: return ScenePicker.PickRandom;
                    default: return null;
                }
            }
        }
    }
}
