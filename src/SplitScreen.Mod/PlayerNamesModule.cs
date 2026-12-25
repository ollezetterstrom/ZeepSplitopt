using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SplitScreenTimeAttack;

/// <summary>
/// Multi-player, device-isolated Name &amp; Preset system for Zeepkist's Character Select screen.
/// - Popup Preset Menu per player: browse all saved profiles (with Color/Kart/Hat), create new,
///   load, reset to default, and delete with confirmation — while protecting profiles in use by others.
/// - Popup 10x5 Keyboard per player: up to 4 independent keyboards open at once.
/// - Full Rewired device isolation so KBM typing never interferes with controller players.
/// - Procedural colored button icons (PlayStation Circle/Cross/Square/Triangle, Xbox A/B/X/Y, pills).
/// </summary>
internal static class PlayerNamesModule
{
    internal const int MaxPlayers = 4;
    internal const int MaxNameLength = 14;
    private const int VisiblePresetRows = 6;

    private enum PopupMode
    {
        None,
        PresetMenu,
        Keyboard
    }

    // --- Cached CreateCharacter reflection ---
    private static readonly FieldInfo CcMenuUpField = AccessTools.Field(typeof(CreateCharacter), "MenuUp");
    private static readonly FieldInfo CcMenuDownField = AccessTools.Field(typeof(CreateCharacter), "MenuDown");
    private static readonly FieldInfo CcMenuLeftField = AccessTools.Field(typeof(CreateCharacter), "MenuLeft");
    private static readonly FieldInfo CcMenuRightField = AccessTools.Field(typeof(CreateCharacter), "MenuRight");
    private static readonly FieldInfo CcMenuAcceptField = AccessTools.Field(typeof(CreateCharacter), "MenuAccept");
    private static readonly FieldInfo CcMenuCancelField = AccessTools.Field(typeof(CreateCharacter), "MenuCancel");
    private static readonly FieldInfo CcSelectionField = AccessTools.Field(typeof(CreateCharacter), "currentSelection");
    private static readonly FieldInfo CcBackgroundsField = AccessTools.Field(typeof(CreateCharacter), "backgrounds");
    private static readonly FieldInfo CcHighLightedField = AccessTools.Field(typeof(CreateCharacter), "highLighted");
    private static readonly FieldInfo CcNotHighLightedField = AccessTools.Field(typeof(CreateCharacter), "notHighLighted");
    private static readonly FieldInfo CcPlayerTextField = AccessTools.Field(typeof(CreateCharacter), "playerText");
    private static readonly FieldInfo CcPlayerSelectorField = AccessTools.Field(typeof(CreateCharacter), "playerSelector");
    private static readonly FieldInfo CcWardrobeField = AccessTools.Field(typeof(CreateCharacter), "wardrobe");
    private static readonly FieldInfo CcPlayerColorField = AccessTools.Field(typeof(CreateCharacter), "playerColor");
    private static readonly FieldInfo CcPlayerSoapboxField = AccessTools.Field(typeof(CreateCharacter), "playerSoapbox");
    private static readonly FieldInfo CcPlayerSoapboxPageField = AccessTools.Field(typeof(CreateCharacter), "playerSoapboxPage");
    private static readonly FieldInfo CcPlayerSoapboxBoxField = AccessTools.Field(typeof(CreateCharacter), "playerSoapboxBox");
    private static readonly FieldInfo CcPreviousSoapboxField = AccessTools.Field(typeof(CreateCharacter), "previousSoapbox");
    private static readonly FieldInfo CcPlayerHatField = AccessTools.Field(typeof(CreateCharacter), "playerHat");
    private static readonly FieldInfo CcPlayerHatPageField = AccessTools.Field(typeof(CreateCharacter), "playerHatPage");
    private static readonly FieldInfo CcPlayerHatBoxField = AccessTools.Field(typeof(CreateCharacter), "playerHatBox");
    private static readonly FieldInfo CcPreviousHatField = AccessTools.Field(typeof(CreateCharacter), "previousHat");
    private static readonly FieldInfo CcUpdateModelField = AccessTools.Field(typeof(CreateCharacter), "shouldWeUpdateTheModel");
    private static readonly FieldInfo CcChangedSoapPageField = AccessTools.Field(typeof(CreateCharacter), "didWeChangeSoapboxPage");
    private static readonly FieldInfo CcChangedHatPageField = AccessTools.Field(typeof(CreateCharacter), "didWeChangeHatPage");
    private static readonly MethodInfo CcPublishResultsMethod = AccessTools.Method(typeof(CreateCharacter), "PublishResults");
    private static readonly MethodInfo CcDoGraphicsMethod = AccessTools.Method(typeof(CreateCharacter), "DoGraphics");
    private static readonly FieldInfo CibItemIdField = AccessTools.Field(typeof(CosmeticItemBase), "itemID");
    private static readonly FieldInfo CibParentShelfField = AccessTools.Field(typeof(CosmeticItemBase), "parentShelf");

    // --- Cached PlayerSelect reflection ---
    private static readonly FieldInfo PsPlayersActiveField = AccessTools.Field(typeof(PlayerSelect), "PlayersActive");
    private static readonly FieldInfo PsPlayerManagerField = AccessTools.Field(typeof(PlayerSelect), "PlayerManager");
    private static readonly FieldInfo PsInputsField = AccessTools.Field(typeof(PlayerSelect), "Inputs");
    private static readonly FieldInfo PsPlayersField = AccessTools.Field(typeof(PlayerSelect), "Players");
    private static readonly FieldInfo PsPlayerObjectsField = AccessTools.Field(typeof(PlayerSelect), "PlayerObjects");

    private static InputActionScriptableObject GetMenuUp(CreateCharacter cc) => CcMenuUpField?.GetValue(cc) as InputActionScriptableObject;
    private static InputActionScriptableObject GetMenuDown(CreateCharacter cc) => CcMenuDownField?.GetValue(cc) as InputActionScriptableObject;
    private static InputActionScriptableObject GetMenuLeft(CreateCharacter cc) => CcMenuLeftField?.GetValue(cc) as InputActionScriptableObject;
    private static InputActionScriptableObject GetMenuRight(CreateCharacter cc) => CcMenuRightField?.GetValue(cc) as InputActionScriptableObject;
    private static InputActionScriptableObject GetMenuAccept(CreateCharacter cc) => CcMenuAcceptField?.GetValue(cc) as InputActionScriptableObject;
    private static InputActionScriptableObject GetMenuCancel(CreateCharacter cc) => CcMenuCancelField?.GetValue(cc) as InputActionScriptableObject;
    private static int GetSelection(CreateCharacter cc) => CcSelectionField != null ? (int)CcSelectionField.GetValue(cc) : 0;
    private static void SetSelection(CreateCharacter cc, int val) => CcSelectionField?.SetValue(cc, val);
    private static List<MeshRenderer> GetBackgrounds(CreateCharacter cc) => CcBackgroundsField?.GetValue(cc) as List<MeshRenderer>;
    private static Material GetHighLighted(CreateCharacter cc) => CcHighLightedField?.GetValue(cc) as Material;
    private static Material GetNotHighLighted(CreateCharacter cc) => CcNotHighLightedField?.GetValue(cc) as Material;
    private static TextMeshPro GetPlayerText(CreateCharacter cc) => CcPlayerTextField?.GetValue(cc) as TextMeshPro;
    private static PlayerSelect GetPlayerSelector(CreateCharacter cc) => CcPlayerSelectorField?.GetValue(cc) as PlayerSelect;
    private static CosmeticWardrobe GetWardrobe(CreateCharacter cc) => CcWardrobeField?.GetValue(cc) as CosmeticWardrobe;
    private static void CallPublishResults(CreateCharacter cc) => CcPublishResultsMethod?.Invoke(cc, null);

    // --- Rewired reflection bridge (zero extra assembly reference) ---
    private static class RewiredBridge
    {
        private static bool _initialized;
        private static PropertyInfo _playersProp;
        private static PropertyInfo _controllersProp;
        private static MethodInfo _getPlayerById;
        private static FieldInfo _playerControllersField;
        private static PropertyInfo _hasKeyboardProp;
        private static PropertyInfo _joystickCountProp;
        private static MethodInfo _addControllerMethod;
        private static MethodInfo _removeControllerMethod;
        private static PropertyInfo _joysticksProp;
        private static PropertyInfo _keyboardProp;
        private static MethodInfo _isJoystickAssignedMethod;
        private static MethodInfo _getAnyButtonDownMethod;
        private static PropertyInfo _userDataStoreProp;
        private static MethodInfo _loadPlayerDataMethod;

        private static void EnsureInit()
        {
            if (_initialized) return;
            _initialized = true;
            try
            {
                Type reInput = AccessTools.TypeByName("Rewired.ReInput");
                if (reInput == null) return;

                _playersProp = reInput.GetProperty("players", BindingFlags.Public | BindingFlags.Static);
                _controllersProp = reInput.GetProperty("controllers", BindingFlags.Public | BindingFlags.Static);
                _userDataStoreProp = reInput.GetProperty("userDataStore", BindingFlags.Public | BindingFlags.Static);

                Type playerHelper = reInput.GetNestedType("PlayerHelper", BindingFlags.Public);
                _getPlayerById = playerHelper?.GetMethod("GetPlayer", new[] { typeof(int) });

                Type playerType = AccessTools.TypeByName("Rewired.Player");
                _playerControllersField = playerType?.GetField("controllers", BindingFlags.Public | BindingFlags.Instance);

                Type playerCtrlHelper = playerType?.GetNestedType("ControllerHelper", BindingFlags.Public);
                _hasKeyboardProp = playerCtrlHelper?.GetProperty("hasKeyboard", BindingFlags.Public | BindingFlags.Instance);
                _joystickCountProp = playerCtrlHelper?.GetProperty("joystickCount", BindingFlags.Public | BindingFlags.Instance);

                Type controllerType = AccessTools.TypeByName("Rewired.Controller");
                Type joystickType = AccessTools.TypeByName("Rewired.Joystick");
                if (controllerType != null)
                {
                    _addControllerMethod = playerCtrlHelper?.GetMethod("AddController", new[] { controllerType, typeof(bool) });
                    _removeControllerMethod = playerCtrlHelper?.GetMethod("RemoveController", new[] { controllerType });
                    _getAnyButtonDownMethod = controllerType.GetMethod("GetAnyButtonDown", Type.EmptyTypes);
                }

                Type reCtrlHelper = reInput.GetNestedType("ControllerHelper", BindingFlags.Public);
                _joysticksProp = reCtrlHelper?.GetProperty("Joysticks", BindingFlags.Public | BindingFlags.Instance);
                _keyboardProp = reCtrlHelper?.GetProperty("Keyboard", BindingFlags.Public | BindingFlags.Instance);
                if (joystickType != null)
                    _isJoystickAssignedMethod = reCtrlHelper?.GetMethod("IsJoystickAssigned", new[] { joystickType });

                Type userDataStore = AccessTools.TypeByName("Rewired.Interfaces.IUserDataStore");
                _loadPlayerDataMethod = userDataStore?.GetMethod("LoadPlayerData", new[] { typeof(int) });
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[Names] Rewired reflection init fallback: {ex.Message}");
            }
        }

        private static object GetPlayerControllers(int rewiredPlayerId)
        {
            EnsureInit();
            if (_playersProp == null || _getPlayerById == null || _playerControllersField == null)
                return null;
            object players = _playersProp.GetValue(null);
            if (players == null) return null;
            object player = _getPlayerById.Invoke(players, new object[] { rewiredPlayerId });
            if (player == null) return null;
            return _playerControllersField.GetValue(player);
        }

        public static bool GetDeviceFlags(int seatIndex, out bool hasKeyboard, out bool hasJoystick)
        {
            hasKeyboard = seatIndex == 0;
            hasJoystick = false;
            try
            {
                object ch = GetPlayerControllers(seatIndex + 1);
                if (ch == null) return false;
                if (_hasKeyboardProp != null)
                    hasKeyboard = (bool)_hasKeyboardProp.GetValue(ch);
                if (_joystickCountProp != null)
                    hasJoystick = (int)_joystickCountProp.GetValue(ch) > 0;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void TryJoinUnassignedJoysticks(PlayerSelect ps)
        {
            EnsureInit();
            if (ps == null || _controllersProp == null || _joysticksProp == null || _isJoystickAssignedMethod == null || _getAnyButtonDownMethod == null)
                return;

            var playersActive = PsPlayersActiveField?.GetValue(ps) as bool[];
            var pm = PsPlayerManagerField?.GetValue(ps) as PlayerManager;
            var inputs = PsInputsField?.GetValue(ps) as IList;
            var players = PsPlayersField?.GetValue(ps) as List<CreateCharacter>;
            var playerObjects = PsPlayerObjectsField?.GetValue(ps) as List<GameObject>;
            if (playersActive == null || pm == null || inputs == null || players == null || playerObjects == null)
                return;

            object reControllers = _controllersProp.GetValue(null);
            if (reControllers == null) return;
            var joysticks = _joysticksProp.GetValue(reControllers) as IEnumerable;
            if (joysticks == null) return;
            object keyboard = _keyboardProp?.GetValue(reControllers);
            object dataStore = _userDataStoreProp?.GetValue(null);

            int count = Math.Min(playersActive.Length, inputs.Count);
            for (int i = 0; i < count; i++)
            {
                if (playersActive[i])
                {
                    if (i < players.Count && players[i] != null && !players[i].gameObject.activeSelf)
                        players[i].gameObject.SetActive(true);
                    if (i < playerObjects.Count && playerObjects[i] != null && playerObjects[i].activeSelf)
                        playerObjects[i].SetActive(false);
                    continue;
                }

                foreach (object joy in joysticks)
                {
                    if (joy == null) continue;
                    bool assigned = (bool)_isJoystickAssignedMethod.Invoke(reControllers, new[] { joy });
                    if (assigned) continue;
                    bool pressed = (bool)_getAnyButtonDownMethod.Invoke(joy, null);
                    if (!pressed) continue;

                    playersActive[i] = true;
                    if (pm.playersActive != null && i < pm.playersActive.Count)
                        pm.playersActive[i] = true;

                    object ch = GetPlayerControllers(i + 1);
                    if (ch != null)
                    {
                        _addControllerMethod?.Invoke(ch, new[] { joy, true });
                        if (keyboard != null)
                            _removeControllerMethod?.Invoke(ch, new[] { keyboard });
                    }
                    if (dataStore != null && _loadPlayerDataMethod != null)
                    {
                        try { _loadPlayerDataMethod.Invoke(dataStore, new object[] { i + 1 }); } catch { }
                    }
                    Plugin.Log?.LogInfo($"[Names] Controller joined slot P{i + 1} while keyboard editing");
                    break;
                }
            }
        }
    }

    // --- Config & per-seat state ---
    private static readonly ConfigEntry<string>[] NameConfigs = new ConfigEntry<string>[MaxPlayers];
    private static ConfigEntry<string> _presetNamesConfig;

    private static readonly string[] SavedNames = new string[MaxPlayers];
    private static readonly bool[] IsOnNameRow = new bool[MaxPlayers];
    private static readonly PopupMode[] Modes = new PopupMode[MaxPlayers];
    private static readonly bool[] OwnsKeyboardMode = new bool[MaxPlayers];

    // Keyboard state
    private static readonly string[] DraftNames = new string[MaxPlayers];
    private static readonly int[] CursorRow = new int[MaxPlayers];
    private static readonly int[] CursorCol = new int[MaxPlayers];

    // Preset Menu state (100% independent per seat!)
    private static readonly int[] MenuCursor = new int[MaxPlayers];
    private static readonly int[] MenuScroll = new int[MaxPlayers];
    // 0 = USE, 1 = SAVE (overwrite with current car/color/hat), 2 = DEL
    private static readonly int[] MenuAction = new int[MaxPlayers];
    private static readonly string[] MenuConfirmDeleteName = new string[MaxPlayers];
    private static readonly string[] MenuSavedFlashName = new string[MaxPlayers];
    private static readonly float[] MenuSavedFlashUntil = new float[MaxPlayers];

    // Cosmetics sync tracking
    private static readonly int[] LastSyncedColorIdx = { -1, -1, -1, -1 };
    private static readonly int[] LastSyncedSoapboxIdx = { -1, -1, -1, -1 };
    private static readonly int[] LastSyncedHatIdx = { -1, -1, -1, -1 };
    private static bool _applyingProfile;
    private static bool _flushingGraphics;

    // Shared timing / references per seat
    private static readonly float[] InputCooldownUntil = new float[MaxPlayers];
    private static readonly CreateCharacter[] ActiveCards = new CreateCharacter[MaxPlayers];
    private static readonly MeshRenderer[] HeaderBgRenderers = new MeshRenderer[MaxPlayers];
    private static readonly bool[] HeaderBgSearched = new bool[MaxPlayers];

    // Smooth per-seat held-direction repeat
    private static readonly int[] HeldDirX = new int[MaxPlayers];
    private static readonly int[] HeldDirY = new int[MaxPlayers];
    private static readonly float[] NextRepeatAt = new float[MaxPlayers];
    private const float RepeatInitialDelay = 0.30f;
    private const float RepeatInterval = 0.10f;

    // Single unambiguous physical keyboard owner (-1 when none)
    private static int _activeKeyboardOwner = -1;
    private static float _suppressEscapeUntil = -1f;
    private static readonly List<string> CustomPresets = new();

    private static readonly string[][] KeyRows =
    {
        new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0" },
        new[] { "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P" },
        new[] { "A", "S", "D", "F", "G", "H", "J", "K", "L", "Å" },
        new[] { "Z", "X", "C", "V", "B", "N", "M", "Ä", "Ö", "-" },
        new[] { "SPACE", "DEL", "CLR", "OK" }
    };
    private const int KeyRowCount = 5;

    // --- UI overlay objects ---
    private static GameObject _overlayRoot;
    private static TMP_FontAsset _cachedFont;
    private static Material _cachedFontMat;
    private static readonly EditorView[] EditorViews = new EditorView[MaxPlayers];
    private static readonly PresetMenuView[] PresetViews = new PresetMenuView[MaxPlayers];
    private static readonly HintView[] HintViews = new HintView[MaxPlayers];

    private sealed class IconSlot
    {
        public GameObject Root;
        public Image Img;
        public RectTransform ImgRt;
        public TextMeshProUGUI BadgeText;
        public TextMeshProUGUI LabelText;
        public string LastKey;
    }

    private sealed class IconBar
    {
        public GameObject Root;
        public readonly List<IconSlot> Slots = new();
    }

    private sealed class EditorView
    {
        public GameObject Root;
        public RectTransform Rect;
        public TextMeshProUGUI TitleText;
        public TextMeshProUGUI NameText;
        public IconBar FooterBar;
        public readonly List<KeyCell> Keys = new();
    }

    private sealed class KeyCell
    {
        public int Row;
        public int Col;
        public Image Bg;
        public TextMeshProUGUI Label;
    }

    private sealed class PresetRowCell
    {
        public GameObject Root;
        public Image Bg;
        public TextMeshProUGUI NameText;
        public TextMeshProUGUI StatusText;
        public GameObject ActionPill;
        public Image ActionBg;
        public TextMeshProUGUI ActionText;
    }

    private sealed class PresetMenuView
    {
        public GameObject Root;
        public RectTransform Rect;
        public TextMeshProUGUI TitleText;
        public TextMeshProUGUI ScrollInfoText;
        public IconBar FooterBar;
        public readonly List<PresetRowCell> Rows = new();
    }

    private sealed class HintView
    {
        public GameObject Root;
        public RectTransform Rect;
        public IconBar Bar;
    }

    // --- Color palette (matches Zeepkist's warm dark/gold Character Select style) ---
    private static readonly Color PanelBorderColor = new(1f, 0.80f, 0.18f, 0.92f);
    private static readonly Color PanelBgColor = new(0.08f, 0.10f, 0.16f, 0.96f);
    private static readonly Color NameBoxBgColor = new(0.02f, 0.04f, 0.07f, 0.98f);
    private static readonly Color KeyBgNormal = new(0.18f, 0.22f, 0.32f, 0.98f);
    private static readonly Color KeyBgAction = new(0.24f, 0.29f, 0.42f, 0.98f);
    private static readonly Color KeyBgDanger = new(0.58f, 0.18f, 0.20f, 0.98f);
    private static readonly Color KeyBgDangerConfirm = new(0.92f, 0.20f, 0.20f, 1f);
    private static readonly Color KeyBgOk = new(0.16f, 0.54f, 0.28f, 0.98f);
    private static readonly Color KeyBgSelected = new(1f, 0.82f, 0.18f, 1f);
    private static readonly Color KeyBgLocked = new(0.22f, 0.24f, 0.29f, 0.85f);
    private static readonly Color RowBgNormal = new(0.14f, 0.18f, 0.26f, 0.95f);
    private static readonly Color RowBgSelected = new(0.26f, 0.31f, 0.44f, 0.99f);
    private static readonly Color RowBgNew = new(0.14f, 0.32f, 0.22f, 0.96f);
    private static readonly Color AccentGold = new(1f, 0.85f, 0.22f, 1f);
    private static readonly Color AccentGreen = new(0.45f, 0.96f, 0.58f, 1f);
    private static readonly Color AccentAmber = new(1f, 0.68f, 0.28f, 1f);
    private static readonly Color HintBgColor = new(0.06f, 0.08f, 0.14f, 0.94f);

    public static void Init(ConfigFile config)
    {
        for (int i = 0; i < MaxPlayers; i++)
        {
            NameConfigs[i] = config.Bind(
                "Players",
                $"Name_P{i + 1}",
                "",
                $"Saved custom display name for Player {i + 1} (blank = default 'Player {i + 1}').");
            SavedNames[i] = SanitizeName(NameConfigs[i].Value);
            if (PlayerProfiles.IsDefaultName(SavedNames[i]))
                SavedNames[i] = "";
        }

        _presetNamesConfig = config.Bind(
            "Players",
            "PresetNames",
            "",
            "Comma-separated list of preset/recent player names (migrated into SplitScreenProfiles.txt).");

        PlayerProfiles.EnsureLoaded(_presetNamesConfig.Value);
        RefreshPresetList();
    }

    private static void RefreshPresetList()
    {
        PlayerProfiles.GetCustomNames(CustomPresets);
    }

    private static void PersistLegacyPresetCsv()
    {
        if (_presetNamesConfig == null) return;
        RefreshPresetList();
        _presetNamesConfig.Value = string.Join(",", CustomPresets);
    }

    public static string SanitizeName(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        var chars = new char[Math.Min(raw.Length, MaxNameLength * 2)];
        int n = 0;
        bool lastWasSpace = true;
        for (int i = 0; i < raw.Length && n < MaxNameLength; i++)
        {
            char c = raw[i];
            if (c == ' ')
            {
                if (lastWasSpace) continue;
                chars[n++] = ' ';
                lastWasSpace = true;
            }
            else if (IsAllowedChar(c))
            {
                chars[n++] = c;
                lastWasSpace = false;
            }
        }
        while (n > 0 && chars[n - 1] == ' ') n--;
        return new string(chars, 0, n);
    }

    private static bool IsAllowedChar(char c)
    {
        if (char.IsLetterOrDigit(c)) return true;
        return c == '-' || c == '_' || c == '\'' || c == '.';
    }

    public static string GetEffectiveName(int seatIndex)
    {
        if (seatIndex < 0 || seatIndex >= MaxPlayers) return "Player";
        string s = SavedNames[seatIndex];
        return string.IsNullOrEmpty(s) ? $"Player {seatIndex + 1}" : s;
    }

    private static bool IsSeatCurrentlyActive(int seat)
    {
        if (seat < 0 || seat >= MaxPlayers) return false;
        CreateCharacter cc = ActiveCards[seat];
        return cc != null && cc.gameObject.activeInHierarchy;
    }

    private static bool IsProfileUsedByOtherSeat(int selfSeat, string profileName, out int otherSeat)
    {
        otherSeat = -1;
        if (string.IsNullOrEmpty(profileName)) return false;
        for (int i = 0; i < MaxPlayers; i++)
        {
            if (i == selfSeat) continue;
            if (!IsSeatCurrentlyActive(i)) continue;
            if (!string.IsNullOrEmpty(SavedNames[i]) &&
                string.Equals(SavedNames[i], profileName, StringComparison.OrdinalIgnoreCase))
            {
                otherSeat = i;
                return true;
            }
        }
        return false;
    }

    private static string GetCosmeticKey(CosmeticItemBase item)
    {
        if (item == null) return "";
        int id = CibItemIdField != null ? (int)CibItemIdField.GetValue(item) : -1;
        object shelf = CibParentShelfField?.GetValue(item);
        string shelfName = shelf is UnityEngine.Object uo && uo != null ? uo.name : "";
        string goName = item.gameObject != null ? item.gameObject.name : "";
        return $"{shelfName}#{id}#{goName}";
    }

    private static string GetKeyAt(List<CosmeticItemBase> list, int index)
    {
        if (list == null || index < 0 || index >= list.Count || list[index] == null)
            return "";
        return GetCosmeticKey(list[index]);
    }

    private static int FindIndexByKeyOrIdx(List<CosmeticItemBase> list, string key, int fallbackIdx)
    {
        if (list == null || list.Count == 0) return -1;
        if (!string.IsNullOrEmpty(key))
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && string.Equals(GetCosmeticKey(list[i]), key, StringComparison.Ordinal))
                    return i;
            }
        }
        if (fallbackIdx >= 0 && fallbackIdx < list.Count)
            return fallbackIdx;
        return -1;
    }

    private static void CaptureCurrentCosmetics(CreateCharacter cc,
        out int colorIdx, out int soapIdx, out int hatIdx,
        out string colorKey, out string soapKey, out string hatKey)
    {
        colorIdx = -1; soapIdx = -1; hatIdx = -1;
        colorKey = ""; soapKey = ""; hatKey = "";
        CosmeticWardrobe w = GetWardrobe(cc);
        if (w == null) return;
        if (CcPlayerColorField != null)
        {
            colorIdx = (int)CcPlayerColorField.GetValue(cc);
            colorKey = GetKeyAt(w.colorList, colorIdx);
        }
        if (CcPlayerSoapboxField != null)
        {
            soapIdx = (int)CcPlayerSoapboxField.GetValue(cc);
            soapKey = GetKeyAt(w.zeepkistList, soapIdx);
        }
        if (CcPlayerHatField != null)
        {
            hatIdx = (int)CcPlayerHatField.GetValue(cc);
            hatKey = GetKeyAt(w.hatList, hatIdx);
        }
    }

    private static void ApplyProfileIfExists(CreateCharacter cc, int seat)
    {
        if (cc == null || seat < 0 || seat >= MaxPlayers) return;
        string name = SavedNames[seat];
        PlayerProfile profile = !string.IsNullOrEmpty(name) ? PlayerProfiles.Find(name) : null;
        if (profile == null)
        {
            CaptureCurrentCosmetics(cc, out LastSyncedColorIdx[seat], out LastSyncedSoapboxIdx[seat], out LastSyncedHatIdx[seat], out _, out _, out _);
            return;
        }

        CosmeticWardrobe w = GetWardrobe(cc);
        if (w == null) return;

        bool changed = false;
        int colorIdx = FindIndexByKeyOrIdx(w.colorList, profile.ColorKey, profile.ColorIdx);
        if (colorIdx >= 0 && CcPlayerColorField != null)
        {
            CcPlayerColorField.SetValue(cc, colorIdx);
            changed = true;
        }

        int soapIdx = FindIndexByKeyOrIdx(w.zeepkistList, profile.SoapboxKey, profile.SoapboxIdx);
        if (soapIdx >= 0 && CcPlayerSoapboxField != null)
        {
            CcPlayerSoapboxField.SetValue(cc, soapIdx);
            CcPreviousSoapboxField?.SetValue(cc, soapIdx);
            CcPlayerSoapboxPageField?.SetValue(cc, soapIdx / 6);
            CcPlayerSoapboxBoxField?.SetValue(cc, soapIdx % 6);
            CcChangedSoapPageField?.SetValue(cc, true);
            changed = true;
        }

        int hatIdx = FindIndexByKeyOrIdx(w.hatList, profile.HatKey, profile.HatIdx);
        if (hatIdx >= 0 && CcPlayerHatField != null)
        {
            CcPlayerHatField.SetValue(cc, hatIdx);
            CcPreviousHatField?.SetValue(cc, hatIdx);
            CcPlayerHatPageField?.SetValue(cc, hatIdx / 6);
            CcPlayerHatBoxField?.SetValue(cc, hatIdx % 6);
            CcChangedHatPageField?.SetValue(cc, true);
            changed = true;
        }

        if (changed)
        {
            _applyingProfile = true;
            _flushingGraphics = true;
            try
            {
                CcUpdateModelField?.SetValue(cc, true);
                CallPublishResults(cc);
                CcDoGraphicsMethod?.Invoke(cc, null);
            }
            finally
            {
                _flushingGraphics = false;
                _applyingProfile = false;
            }
        }
        CaptureCurrentCosmetics(cc, out LastSyncedColorIdx[seat], out LastSyncedSoapboxIdx[seat], out LastSyncedHatIdx[seat], out _, out _, out _);
        Plugin.Log?.LogInfo($"[Profiles] Apply '{name}' -> idx=({colorIdx},{soapIdx},{hatIdx}) keys=({profile.ColorKey} | {profile.SoapboxKey} | {profile.HatKey})");
    }

    private static void SyncCosmeticsToProfile(CreateCharacter cc, int seat)
    {
        if (_applyingProfile || cc == null || seat < 0 || seat >= MaxPlayers) return;
        string name = SavedNames[seat];
        if (string.IsNullOrEmpty(name) || PlayerProfiles.IsDefaultName(name)) return;

        if (IsProfileUsedByOtherSeat(seat, name, out int otherSeat) && otherSeat < seat)
            return;

        CaptureCurrentCosmetics(cc, out int colorIdx, out int soapIdx, out int hatIdx, out string colorKey, out string soapKey, out string hatKey);
        if (colorIdx < 0 && soapIdx < 0 && hatIdx < 0) return;

        if (colorIdx != LastSyncedColorIdx[seat] || soapIdx != LastSyncedSoapboxIdx[seat] || hatIdx != LastSyncedHatIdx[seat])
        {
            LastSyncedColorIdx[seat] = colorIdx;
            LastSyncedSoapboxIdx[seat] = soapIdx;
            LastSyncedHatIdx[seat] = hatIdx;
            PlayerProfiles.SaveProfile(name, colorIdx, soapIdx, hatIdx, colorKey, soapKey, hatKey, flushImmediately: true);
            Plugin.Log?.LogInfo($"[Profiles] AutoSave '{name}' idx=({colorIdx},{soapIdx},{hatIdx}) keys=({colorKey} | {soapKey} | {hatKey})");
        }
    }

    private static void ForceSaveCurrentCosmeticsToProfile(CreateCharacter cc, int seat, string profileName)
    {
        if (cc == null || string.IsNullOrEmpty(profileName) || PlayerProfiles.IsDefaultName(profileName)) return;
        CaptureCurrentCosmetics(cc, out int colorIdx, out int soapIdx, out int hatIdx, out string colorKey, out string soapKey, out string hatKey);
        PlayerProfiles.SaveProfile(profileName, colorIdx, soapIdx, hatIdx, colorKey, soapKey, hatKey, flushImmediately: true);
        if (string.Equals(SavedNames[seat], profileName, StringComparison.OrdinalIgnoreCase))
        {
            LastSyncedColorIdx[seat] = colorIdx;
            LastSyncedSoapboxIdx[seat] = soapIdx;
            LastSyncedHatIdx[seat] = hatIdx;
        }
        MenuSavedFlashName[seat] = profileName;
        MenuSavedFlashUntil[seat] = Time.unscaledTime + 1.1f;
        Plugin.Log?.LogInfo($"[Profiles] Manual SAVE '{profileName}' idx=({colorIdx},{soapIdx},{hatIdx}) keys=({colorKey} | {soapKey} | {hatKey})");
    }

    public static void SetPlayerName(int seatIndex, string rawName, bool saveProfile = true, CreateCharacter card = null)
    {
        if (seatIndex < 0 || seatIndex >= MaxPlayers) return;
        string cleaned = SanitizeName(rawName);
        if (PlayerProfiles.IsDefaultName(cleaned))
            cleaned = "";

        SavedNames[seatIndex] = cleaned;
        if (NameConfigs[seatIndex] != null)
            NameConfigs[seatIndex].Value = cleaned;

        if (!string.IsNullOrEmpty(cleaned) && saveProfile)
        {
            CreateCharacter cc = card ?? ActiveCards[seatIndex];
            if (cc != null)
            {
                CaptureCurrentCosmetics(cc, out int colorIdx, out int soapIdx, out int hatIdx, out string colorKey, out string soapKey, out string hatKey);
                PlayerProfiles.SaveProfile(cleaned, colorIdx, soapIdx, hatIdx, colorKey, soapKey, hatKey, flushImmediately: true);
                LastSyncedColorIdx[seatIndex] = colorIdx;
                LastSyncedSoapboxIdx[seatIndex] = soapIdx;
                LastSyncedHatIdx[seatIndex] = hatIdx;
            }
            PersistLegacyPresetCsv();
        }

        if (PlayerManager.Instance?.playersNames != null && seatIndex < PlayerManager.Instance.playersNames.Count)
            PlayerManager.Instance.playersNames[seatIndex] = GetEffectiveName(seatIndex);
    }

    public static void ApplyAllNamesToManager(PlayerManager pm)
    {
        if (pm?.playersNames == null) return;
        int n = Math.Min(MaxPlayers, pm.playersNames.Count);
        for (int i = 0; i < n; i++)
            pm.playersNames[i] = GetEffectiveName(i);
    }

    public static void ApplyCompactedNamesToManager(PlayerManager pm)
    {
        if (pm?.playersNames == null || pm.playersIndex == null) return;
        int n = Math.Min(MaxPlayers, pm.playersNames.Count);
        for (int i = 0; i < n; i++)
        {
            if (i < pm.amountOfPlayers && i < pm.playersIndex.Count)
            {
                int origSeat = pm.playersIndex[i] - 1;
                if (origSeat >= 0 && origSeat < MaxPlayers)
                {
                    pm.playersNames[i] = GetEffectiveName(origSeat);
                    continue;
                }
            }
            pm.playersNames[i] = $"Player {i + 1}";
        }
    }

    public static bool AnyPopupOpen()
    {
        for (int i = 0; i < MaxPlayers; i++)
            if (Modes[i] != PopupMode.None) return true;
        return false;
    }

    public static bool AnyKeyboardEditing()
    {
        return _activeKeyboardOwner >= 0
            && _activeKeyboardOwner < MaxPlayers
            && Modes[_activeKeyboardOwner] != PopupMode.None
            && OwnsKeyboardMode[_activeKeyboardOwner];
    }

    public static bool ShouldBlockEscape()
    {
        return AnyPopupOpen() || Time.unscaledTime < _suppressEscapeUntil;
    }

    public static bool HandlePlayerSelectUpdatePrefix(PlayerSelect ps)
    {
        if (!AnyKeyboardEditing())
            return true;

        RewiredBridge.TryJoinUnassignedJoysticks(ps);
        return false;
    }

    public static void ClearOverlay()
    {
        PlayerProfiles.FlushNow();
        for (int i = 0; i < MaxPlayers; i++)
        {
            IsOnNameRow[i] = false;
            Modes[i] = PopupMode.None;
            OwnsKeyboardMode[i] = false;
            HeldDirX[i] = 0;
            HeldDirY[i] = 0;
            MenuAction[i] = 0;
            MenuConfirmDeleteName[i] = null;
            ActiveCards[i] = null;
            HeaderBgRenderers[i] = null;
            HeaderBgSearched[i] = false;
            if (EditorViews[i]?.Root != null) EditorViews[i].Root.SetActive(false);
            if (PresetViews[i]?.Root != null) PresetViews[i].Root.SetActive(false);
            if (HintViews[i]?.Root != null) HintViews[i].Root.SetActive(false);
        }
        _activeKeyboardOwner = -1;
    }

    public static void OnCardEnabled(CreateCharacter cc)
    {
        if (cc == null) return;
        int seat = cc.playerNum - 1;
        if (seat < 0 || seat >= MaxPlayers) return;

        ActiveCards[seat] = cc;
        IsOnNameRow[seat] = false;
        if (Modes[seat] != PopupMode.None) ClosePopup(seat);
        HeaderBgRenderers[seat] = null;
        HeaderBgSearched[seat] = false;
        ConfigurePlayerText(cc);
        EnsureHeaderBg(cc, seat);
        ApplyProfileIfExists(cc, seat);
        UpdatePlayerTextDisplay(cc, seat);
    }

    private static void ConfigurePlayerText(CreateCharacter cc)
    {
        TextMeshPro pt = GetPlayerText(cc);
        if (pt == null) return;
        pt.enableWordWrapping = false;
        pt.overflowMode = TextOverflowModes.Ellipsis;
        pt.enableAutoSizing = true;
        pt.fontSizeMin = 1.6f;
        pt.fontSizeMax = pt.fontSize > 0.1f ? pt.fontSize : 4.2f;
    }

    private static MeshRenderer EnsureHeaderBg(CreateCharacter cc, int seat)
    {
        if (HeaderBgSearched[seat]) return HeaderBgRenderers[seat];
        HeaderBgSearched[seat] = true;
        Transform t = cc.transform.Find("GUI/BG/BG_Header");
        if (t != null)
            HeaderBgRenderers[seat] = t.GetComponent<MeshRenderer>();
        return HeaderBgRenderers[seat];
    }

    private static PlayerSelect.PlayerInputs GetPlayerInputs(CreateCharacter cc)
    {
        PlayerSelect ps = GetPlayerSelector(cc);
        return ps != null ? ps.GetInput(cc.playerNum - 1) : null;
    }

    private static bool IsSeatKeyboardCapable(int seat, out bool hasJoystick)
    {
        RewiredBridge.GetDeviceFlags(seat, out bool hasKeyboard, out hasJoystick);
        return hasKeyboard;
    }

    private static bool IsConfirmPressed(CreateCharacter cc, PlayerSelect.PlayerInputs inputs)
    {
        InputActionScriptableObject accept = GetMenuAccept(cc);
        if (accept != null && accept.buttonDown) return true;
        if (inputs?.ArmsUpAction != null && inputs.ArmsUpAction.buttonDown) return true;
        return false;
    }

    private static bool IsBackPressed(CreateCharacter cc, PlayerSelect.PlayerInputs inputs)
    {
        InputActionScriptableObject cancel = GetMenuCancel(cc);
        if (cancel != null && cancel.buttonDown) return true;
        if (inputs?.BreakAction != null && inputs.BreakAction.buttonDown) return true;
        return false;
    }

    private static bool IsResetPressed(PlayerSelect.PlayerInputs inputs)
    {
        return inputs?.ResetAction != null && inputs.ResetAction.buttonDown;
    }

    // Quick-cycle on the Name row itself: strictly [own default] + saved custom profiles!
    // Never puts "Player 3" on P1's card, never snaps back!
    private static void CycleQuickPreset(int seat, int delta, CreateCharacter cc)
    {
        SyncCosmeticsToProfile(cc, seat);
        PlayerProfiles.FlushNow();
        RefreshPresetList();

        int total = 1 + CustomPresets.Count; // 0 = own default, 1..N = custom profiles
        if (total <= 1) return;

        int curIdx = 0;
        if (!string.IsNullOrEmpty(SavedNames[seat]))
        {
            for (int i = 0; i < CustomPresets.Count; i++)
            {
                if (string.Equals(CustomPresets[i], SavedNames[seat], StringComparison.OrdinalIgnoreCase))
                {
                    curIdx = i + 1;
                    break;
                }
            }
        }

        int nextIdx = (curIdx + delta + total) % total;
        if (nextIdx == 0)
        {
            SetPlayerName(seat, "", saveProfile: false, card: cc);
        }
        else
        {
            string nextName = CustomPresets[nextIdx - 1];
            SetPlayerName(seat, nextName, saveProfile: false, card: cc);
            ApplyProfileIfExists(cc, seat);
        }
    }

    private static void OpenPresetMenu(int seat, CreateCharacter cc, bool openedWithKeyboard)
    {
        SyncCosmeticsToProfile(cc, seat);
        PlayerProfiles.FlushNow();
        RefreshPresetList();
        bool useKb = openedWithKeyboard && !AnyKeyboardEditing();
        if (!useKb && !AnyKeyboardEditing() && IsSeatKeyboardCapable(seat, out bool hasJoy) && !hasJoy)
            useKb = true;

        if (useKb) _activeKeyboardOwner = seat;

        Modes[seat] = PopupMode.PresetMenu;
        OwnsKeyboardMode[seat] = useKb;
        IsOnNameRow[seat] = true;
        ActiveCards[seat] = cc;
        MenuAction[seat] = 0;
        MenuConfirmDeleteName[seat] = null;
        HeldDirX[seat] = 0;
        HeldDirY[seat] = 0;
        InputCooldownUntil[seat] = Time.unscaledTime + 0.14f;

        // Pre-highlight the seat's currently active profile if present.
        int startCursor = 0;
        if (!string.IsNullOrEmpty(SavedNames[seat]))
        {
            for (int i = 0; i < CustomPresets.Count; i++)
            {
                if (string.Equals(CustomPresets[i], SavedNames[seat], StringComparison.OrdinalIgnoreCase))
                {
                    startCursor = i + 1;
                    break;
                }
            }
        }
        MenuCursor[seat] = startCursor;
        EnsureMenuScroll(seat, GetTotalMenuItems());

        Plugin.Log?.LogInfo($"[Names] Opened preset menu for P{seat + 1} (mode={(useKb ? "KBM" : "PAD")}, count={CustomPresets.Count})");
    }

    private static void OpenKeyboard(int seat, CreateCharacter cc, bool openedWithKeyboard, string initialDraft = "")
    {
        bool useKb = false;
        if (openedWithKeyboard && (!AnyKeyboardEditing() || _activeKeyboardOwner == seat))
        {
            useKb = true;
            _activeKeyboardOwner = seat;
        }
        else if (!AnyKeyboardEditing() && IsSeatKeyboardCapable(seat, out bool hasJoy) && !hasJoy)
        {
            useKb = true;
            _activeKeyboardOwner = seat;
        }
        else if (_activeKeyboardOwner == seat && OwnsKeyboardMode[seat])
        {
            useKb = true;
        }

        Modes[seat] = PopupMode.Keyboard;
        OwnsKeyboardMode[seat] = useKb;
        IsOnNameRow[seat] = true;
        ActiveCards[seat] = cc;
        DraftNames[seat] = initialDraft ?? "";
        CursorRow[seat] = 1; // 'Q'
        CursorCol[seat] = 0;
        HeldDirX[seat] = 0;
        HeldDirY[seat] = 0;
        MenuAction[seat] = 0;
        MenuConfirmDeleteName[seat] = null;
        InputCooldownUntil[seat] = Time.unscaledTime + 0.14f;

        Plugin.Log?.LogInfo($"[Names] Opened keyboard for P{seat + 1} (mode={(useKb ? "KBM" : "PAD")})");
    }

    private static void ClosePopup(int seat)
    {
        bool wasKbOwner = OwnsKeyboardMode[seat] && _activeKeyboardOwner == seat;
        Modes[seat] = PopupMode.None;
        OwnsKeyboardMode[seat] = false;
        MenuAction[seat] = 0;
        MenuConfirmDeleteName[seat] = null;
        HeldDirX[seat] = 0;
        HeldDirY[seat] = 0;
        InputCooldownUntil[seat] = Time.unscaledTime + 0.18f;

        if (wasKbOwner)
        {
            _activeKeyboardOwner = -1;
            _suppressEscapeUntil = Time.unscaledTime + 0.20f;
        }
    }

    private static void CommitKeyboardName(int seat)
    {
        string newName = SanitizeName(DraftNames[seat]);
        CreateCharacter cc = ActiveCards[seat];

        if (string.IsNullOrEmpty(newName) || PlayerProfiles.IsDefaultName(newName))
        {
            SetPlayerName(seat, "", saveProfile: false, card: cc);
        }
        else
        {
            PlayerProfile existing = PlayerProfiles.Find(newName);
            bool nameChanged = !string.Equals(newName, SavedNames[seat], StringComparison.OrdinalIgnoreCase);

            if (existing != null && nameChanged && cc != null)
            {
                // Switching to an existing saved profile: load its saved Color/Kart/Hat!
                SyncCosmeticsToProfile(cc, seat);
                SetPlayerName(seat, existing.Name, saveProfile: false, card: cc);
                ApplyProfileIfExists(cc, seat);
            }
            else if (existing != null && IsProfileUsedByOtherSeat(seat, newName, out _))
            {
                // Keep name without clobbering another active player's saved look.
                SetPlayerName(seat, newName, saveProfile: false, card: cc);
            }
            else
            {
                // New profile name (or updating own profile): save with current Color/Kart/Hat!
                SetPlayerName(seat, newName, saveProfile: true, card: cc);
            }
        }
        Plugin.Log?.LogInfo($"[Names] Saved P{seat + 1} = '{GetEffectiveName(seat)}'");
        ClosePopup(seat);
    }

    private static int GetTotalMenuItems()
    {
        // Row 0 = "+ NEW PROFILE"
        // Rows 1..N = CustomPresets
        // Row N+1 = "DEFAULT (Player X)"
        return CustomPresets.Count + 2;
    }

    private static void EnsureMenuScroll(int seat, int total)
    {
        if (total <= VisiblePresetRows)
        {
            MenuScroll[seat] = 0;
            return;
        }
        int cur = Mathf.Clamp(MenuCursor[seat], 0, total - 1);
        MenuCursor[seat] = cur;
        int scroll = MenuScroll[seat];
        if (cur < scroll) scroll = cur;
        if (cur >= scroll + VisiblePresetRows) scroll = cur - VisiblePresetRows + 1;
        scroll = Mathf.Clamp(scroll, 0, total - VisiblePresetRows);
        MenuScroll[seat] = scroll;
    }

    private static bool PollMenuMove(CreateCharacter cc, int seat, out int dx, out int dy)
    {
        InputActionScriptableObject menuUp = GetMenuUp(cc);
        InputActionScriptableObject menuDown = GetMenuDown(cc);
        InputActionScriptableObject menuLeft = GetMenuLeft(cc);
        InputActionScriptableObject menuRight = GetMenuRight(cc);

        dx = 0;
        dy = 0;
        bool downTap = false;

        if (menuUp != null && menuUp.buttonDown) { dy = -1; downTap = true; }
        else if (menuDown != null && menuDown.buttonDown) { dy = 1; downTap = true; }
        else if (menuLeft != null && menuLeft.buttonDown) { dx = -1; downTap = true; }
        else if (menuRight != null && menuRight.buttonDown) { dx = 1; downTap = true; }

        if (!downTap)
        {
            if (menuUp != null && menuUp.buttonHeld) dy = -1;
            else if (menuDown != null && menuDown.buttonHeld) dy = 1;
            else if (menuLeft != null && menuLeft.buttonHeld) dx = -1;
            else if (menuRight != null && menuRight.buttonHeld) dx = 1;
        }

        float now = Time.unscaledTime;
        if (downTap)
        {
            HeldDirX[seat] = dx;
            HeldDirY[seat] = dy;
            NextRepeatAt[seat] = now + RepeatInitialDelay;
            return true;
        }
        if (dx != 0 || dy != 0)
        {
            if (dx == HeldDirX[seat] && dy == HeldDirY[seat] && now >= NextRepeatAt[seat])
            {
                NextRepeatAt[seat] = now + RepeatInterval;
                return true;
            }
            if (dx != HeldDirX[seat] || dy != HeldDirY[seat])
            {
                HeldDirX[seat] = dx;
                HeldDirY[seat] = dy;
                NextRepeatAt[seat] = now + RepeatInitialDelay;
            }
        }
        else
        {
            HeldDirX[seat] = 0;
            HeldDirY[seat] = 0;
        }
        return false;
    }

    public static bool HandleCardUpdatePrefix(CreateCharacter cc)
    {
        if (cc == null) return true;
        int seat = cc.playerNum - 1;
        if (seat < 0 || seat >= MaxPlayers) return true;

        ActiveCards[seat] = cc;
        PlayerSelect ps = GetPlayerSelector(cc);
        bool countingDown = ps?.bootScript != null && ps.bootScript.GetCountdown();
        var inputs = GetPlayerInputs(cc);

        if (countingDown)
        {
            if (Modes[seat] == PopupMode.Keyboard) CommitKeyboardName(seat);
            else if (Modes[seat] == PopupMode.PresetMenu) ClosePopup(seat);
            return true;
        }

        bool hasKeyboard = IsSeatKeyboardCapable(seat, out bool hasJoystick);
        // Isolate keyboard-sharing idle seats while a KBM player is typing/browsing a popup.
        // Pure controller players (!hasKeyboard) are NEVER blocked!
        if (AnyKeyboardEditing() && seat != _activeKeyboardOwner && hasKeyboard)
        {
            UpdateHeaderVisuals(cc, seat);
            return false;
        }

        if (Time.unscaledTime < InputCooldownUntil[seat] && Modes[seat] == PopupMode.None)
        {
            UpdateHeaderVisuals(cc, seat);
            return false;
        }

        if (Modes[seat] == PopupMode.PresetMenu)
        {
            HandlePresetMenuInput(cc, seat, inputs, hasKeyboard && !hasJoystick);
            UpdateHeaderVisuals(cc, seat);
            return false;
        }

        if (Modes[seat] == PopupMode.Keyboard)
        {
            HandleKeyboardInput(cc, seat, inputs, hasKeyboard && !hasJoystick);
            UpdateHeaderVisuals(cc, seat);
            return false;
        }

        InputActionScriptableObject menuUp = GetMenuUp(cc);
        InputActionScriptableObject menuDown = GetMenuDown(cc);
        InputActionScriptableObject menuLeft = GetMenuLeft(cc);
        InputActionScriptableObject menuRight = GetMenuRight(cc);

        // Name header row focused
        if (IsOnNameRow[seat])
        {
            if (IsResetPressed(inputs))
            {
                IsOnNameRow[seat] = false;
                return true;
            }

            if (menuUp != null && menuUp.buttonDown)
            {
                IsOnNameRow[seat] = false;
                SetSelection(cc, 5);
                UpdateHeaderVisuals(cc, seat);
                return false;
            }
            if (menuDown != null && menuDown.buttonDown)
            {
                IsOnNameRow[seat] = false;
                SetSelection(cc, 0);
                UpdateHeaderVisuals(cc, seat);
                return false;
            }

            if (menuLeft != null && menuLeft.buttonDown)
                CycleQuickPreset(seat, -1, cc);
            else if (menuRight != null && menuRight.buttonDown)
                CycleQuickPreset(seat, +1, cc);

            bool canClaimKb = hasKeyboard && !hasJoystick && !AnyKeyboardEditing();
            bool enterPressed = canClaimKb && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter));

            if (enterPressed)
            {
                OpenPresetMenu(seat, cc, openedWithKeyboard: true);
            }
            else if (IsConfirmPressed(cc, inputs))
            {
                OpenPresetMenu(seat, cc, openedWithKeyboard: false);
            }
            else if (canClaimKb && !string.IsNullOrEmpty(Input.inputString) && IsAllowedChar(Input.inputString[0]))
            {
                OpenKeyboard(seat, cc, openedWithKeyboard: true, initialDraft: "");
                AppendKeyboardChars(seat, Input.inputString);
            }

            CallPublishResults(cc);
            UpdateHeaderVisuals(cc, seat);
            return false;
        }

        // Normal card row: intercept Up from Color (0) and Down from Ready (5)
        int curSel = GetSelection(cc);
        if (curSel == 0 && menuUp != null && menuUp.buttonDown)
        {
            IsOnNameRow[seat] = true;
            UpdateHeaderVisuals(cc, seat);
            return false;
        }
        if (curSel == 5 && menuDown != null && menuDown.buttonDown)
        {
            IsOnNameRow[seat] = true;
            UpdateHeaderVisuals(cc, seat);
            return false;
        }

        return true;
    }

    private static void HandlePresetMenuInput(CreateCharacter cc, int seat, PlayerSelect.PlayerInputs inputs, bool pureKbmSeat)
    {
        bool ownsKb = OwnsKeyboardMode[seat] && _activeKeyboardOwner == seat;

        if (ownsKb && Input.GetKeyDown(KeyCode.Escape))
        {
            ClosePopup(seat);
            return;
        }

        if (IsResetPressed(inputs))
        {
            ClosePopup(seat);
            return;
        }

        int total = GetTotalMenuItems();
        int cur = Mathf.Clamp(MenuCursor[seat], 0, total - 1);
        MenuCursor[seat] = cur;

        bool isProfileRow = cur >= 1 && cur <= CustomPresets.Count;
        string selectedProfileName = isProfileRow ? CustomPresets[cur - 1] : null;
        bool lockedByOther = isProfileRow && IsProfileUsedByOtherSeat(seat, selectedProfileName, out _);

        bool moved = PollMenuMove(cc, seat, out int dx, out int dy);
        if (moved)
        {
            if (dy != 0)
            {
                cur = (cur + dy + total) % total;
                MenuCursor[seat] = cur;
                MenuAction[seat] = 0;
                MenuConfirmDeleteName[seat] = null;
                EnsureMenuScroll(seat, total);
            }
            else if (dx != 0 && isProfileRow)
            {
                if (lockedByOther)
                {
                    MenuAction[seat] = 0;
                    MenuConfirmDeleteName[seat] = null;
                }
                else
                {
                    // Cycle 0 (USE) <-> 1 (SAVE) <-> 2 (DEL)
                    MenuAction[seat] = (MenuAction[seat] + (dx > 0 ? 1 : 2)) % 3;
                    MenuConfirmDeleteName[seat] = null;
                }
            }
            return;
        }

        if (Time.unscaledTime < InputCooldownUntil[seat])
            return;

        bool enterKey = ownsKb && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter));
        bool delKey = ownsKb && Input.GetKeyDown(KeyCode.Delete);

        // Keyboard shortcut: pressing Delete on a profile row triggers/confirms delete!
        if (delKey && isProfileRow && !lockedByOther)
        {
            MenuAction[seat] = 2;
            TryDeleteProfileFromMenu(seat, selectedProfileName);
            return;
        }

        if (IsBackPressed(cc, inputs))
        {
            if (MenuConfirmDeleteName[seat] != null)
            {
                MenuConfirmDeleteName[seat] = null;
                return;
            }
            if (MenuAction[seat] != 0)
            {
                MenuAction[seat] = 0;
                return;
            }
            ClosePopup(seat);
            return;
        }

        if (enterKey || IsConfirmPressed(cc, inputs))
        {
            if (cur == 0)
            {
                // + NEW PROFILE -> open popup keyboard!
                OpenKeyboard(seat, cc, openedWithKeyboard: ownsKb, initialDraft: "");
                return;
            }

            if (cur == total - 1)
            {
                // DEFAULT (Player X)
                SyncCosmeticsToProfile(cc, seat);
                SetPlayerName(seat, "", saveProfile: false, card: cc);
                ClosePopup(seat);
                return;
            }

            if (isProfileRow)
            {
                if (MenuAction[seat] == 2 && !lockedByOther)
                {
                    TryDeleteProfileFromMenu(seat, selectedProfileName);
                }
                else if (MenuAction[seat] == 1 && !lockedByOther)
                {
                    ForceSaveCurrentCosmeticsToProfile(cc, seat, selectedProfileName);
                    InputCooldownUntil[seat] = Time.unscaledTime + 0.14f;
                }
                else
                {
                    // Load this profile's name + Color/Kart/Hat onto THIS player's card!
                    SyncCosmeticsToProfile(cc, seat);
                    SetPlayerName(seat, selectedProfileName, saveProfile: false, card: cc);
                    ApplyProfileIfExists(cc, seat);
                    ClosePopup(seat);
                }
            }
        }
    }

    private static void TryDeleteProfileFromMenu(int seat, string profileName)
    {
        if (string.IsNullOrEmpty(profileName)) return;
        // Double-check nobody else started using it right before deleting!
        if (IsProfileUsedByOtherSeat(seat, profileName, out _))
        {
            MenuAction[seat] = 0;
            MenuConfirmDeleteName[seat] = null;
            return;
        }

        if (!string.Equals(MenuConfirmDeleteName[seat], profileName, StringComparison.OrdinalIgnoreCase))
        {
            // First press asks "SURE?" so nobody deletes by accident!
            MenuConfirmDeleteName[seat] = profileName;
            InputCooldownUntil[seat] = Time.unscaledTime + 0.14f;
            return;
        }

        // Confirmed! Delete profile and reset ONLY this seat if it was wearing it.
        bool deletedSelf = !string.IsNullOrEmpty(SavedNames[seat]) &&
                           string.Equals(SavedNames[seat], profileName, StringComparison.OrdinalIgnoreCase);

        if (PlayerProfiles.DeleteProfile(profileName))
        {
            PersistLegacyPresetCsv();
            if (deletedSelf)
                SetPlayerName(seat, "", saveProfile: false, card: ActiveCards[seat]);
        }

        RefreshPresetList();
        MenuConfirmDeleteName[seat] = null;
        MenuAction[seat] = 0;
        int total = GetTotalMenuItems();
        MenuCursor[seat] = Mathf.Clamp(MenuCursor[seat], 0, total - 1);
        EnsureMenuScroll(seat, total);
        InputCooldownUntil[seat] = Time.unscaledTime + 0.14f;
    }

    private static void HandleKeyboardInput(CreateCharacter cc, int seat, PlayerSelect.PlayerInputs inputs, bool pureKbmSeat)
    {
        bool ownsKb = OwnsKeyboardMode[seat] && _activeKeyboardOwner == seat;

        bool keyboardTypedThisFrame = false;
        if (ownsKb)
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                ClosePopup(seat);
                return;
            }

            string typed = Input.inputString;
            if (!string.IsNullOrEmpty(typed))
            {
                keyboardTypedThisFrame = true;
                AppendKeyboardChars(seat, typed);
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                CommitKeyboardName(seat);
                return;
            }
        }

        if (!keyboardTypedThisFrame && (!ownsKb || !pureKbmSeat) && IsResetPressed(inputs))
        {
            ClosePopup(seat);
            return;
        }

        int row = CursorRow[seat];
        int col = CursorCol[seat];
        bool navPressedThisFrame = false;

        if (!keyboardTypedThisFrame && PollMenuMove(cc, seat, out int dx, out int dy))
        {
            navPressedThisFrame = true;
            if (dy != 0)
            {
                int newRow = (row + dy + KeyRowCount) % KeyRowCount;
                col = RemapColumn(row, col, newRow);
                row = newRow;
            }
            else if (dx != 0)
            {
                int rowLen = KeyRows[row].Length;
                col = (col + dx + rowLen) % rowLen;
            }
            CursorRow[seat] = row;
            CursorCol[seat] = col;
        }

        if (Time.unscaledTime < InputCooldownUntil[seat] || keyboardTypedThisFrame || navPressedThisFrame)
            return;

        if (IsBackPressed(cc, inputs))
        {
            BackspaceDraft(seat);
            return;
        }

        if (IsConfirmPressed(cc, inputs))
        {
            ActivateKey(seat, KeyRows[row][col]);
        }
    }

    private static int RemapColumn(int fromRow, int col, int toRow)
    {
        if (fromRow == toRow) return col;
        int fromLen = KeyRows[fromRow].Length;
        int toLen = KeyRows[toRow].Length;
        if (fromLen == toLen) return Mathf.Clamp(col, 0, toLen - 1);
        return Mathf.Clamp(Mathf.RoundToInt(col * ((toLen - 1f) / Mathf.Max(1f, fromLen - 1f))), 0, toLen - 1);
    }

    private static void AppendKeyboardChars(int seat, string typed)
    {
        string draft = DraftNames[seat] ?? "";
        for (int i = 0; i < typed.Length; i++)
        {
            char c = typed[i];
            if (c == '\b')
            {
                if (draft.Length > 0)
                    draft = draft.Substring(0, draft.Length - 1);
            }
            else if (c == '\n' || c == '\r')
            {
                continue;
            }
            else if (c == ' ')
            {
                if (draft.Length > 0 && draft[draft.Length - 1] != ' ' && draft.Length < MaxNameLength)
                    draft += ' ';
            }
            else if (IsAllowedChar(c) && draft.Length < MaxNameLength)
            {
                draft += c;
            }
        }
        DraftNames[seat] = draft;
    }

    private static void BackspaceDraft(int seat)
    {
        string draft = DraftNames[seat] ?? "";
        if (draft.Length > 0)
            DraftNames[seat] = draft.Substring(0, draft.Length - 1);
    }

    private static void ActivateKey(int seat, string key)
    {
        switch (key)
        {
            case "SPACE":
                string d = DraftNames[seat] ?? "";
                if (d.Length > 0 && d[d.Length - 1] != ' ' && d.Length < MaxNameLength)
                    DraftNames[seat] = d + ' ';
                break;
            case "DEL":
                BackspaceDraft(seat);
                break;
            case "CLR":
                DraftNames[seat] = "";
                break;
            case "OK":
                CommitKeyboardName(seat);
                break;
            default:
                string curDraft = DraftNames[seat] ?? "";
                if (curDraft.Length < MaxNameLength)
                    DraftNames[seat] = curDraft + key;
                break;
        }
    }

    public static void UpdateHeaderVisuals(CreateCharacter cc, int seat)
    {
        if (cc == null || seat < 0 || seat >= MaxPlayers) return;

        // Safety net: if a cosmetic/page change is pending while our UI owns the card, flush DoGraphics immediately!
        if (!_flushingGraphics)
        {
            bool needsGfx = (CcUpdateModelField != null && (bool)CcUpdateModelField.GetValue(cc))
                || (CcChangedSoapPageField != null && (bool)CcChangedSoapPageField.GetValue(cc))
                || (CcChangedHatPageField != null && (bool)CcChangedHatPageField.GetValue(cc));
            if (needsGfx)
            {
                _flushingGraphics = true;
                try { CcDoGraphicsMethod?.Invoke(cc, null); }
                finally { _flushingGraphics = false; }
            }
        }

        if (Modes[seat] == PopupMode.None)
            SyncCosmeticsToProfile(cc, seat);
        UpdatePlayerTextDisplay(cc, seat);

        MeshRenderer bg = EnsureHeaderBg(cc, seat);
        bool highlightName = IsOnNameRow[seat] || Modes[seat] != PopupMode.None;
        Material hi = GetHighLighted(cc);
        Material lo = GetNotHighLighted(cc);

        if (bg != null)
        {
            Material target = highlightName ? hi : lo;
            if (target != null && bg.sharedMaterial != target)
                bg.material = target;
        }

        List<MeshRenderer> bgs = GetBackgrounds(cc);
        if (highlightName && bgs != null)
        {
            for (int i = 0; i < bgs.Count; i++)
            {
                if (bgs[i] != null && lo != null)
                    bgs[i].material = lo;
            }
        }
    }

    private static void UpdatePlayerTextDisplay(CreateCharacter cc, int seat)
    {
        TextMeshPro pt = GetPlayerText(cc);
        if (pt == null) return;
        string displayName = Modes[seat] == PopupMode.Keyboard
            ? (string.IsNullOrEmpty(DraftNames[seat]) ? "TYPE NAME" : DraftNames[seat])
            : GetEffectiveName(seat);

        if (IsOnNameRow[seat] || Modes[seat] != PopupMode.None)
        {
            pt.text = $"< {displayName} >";
            pt.color = AccentGold;
        }
        else
        {
            pt.text = displayName;
            pt.color = Color.white;
        }
    }

    private static string GetActionLabel(CreateCharacter cc, PlayerSelect.PlayerInputs inputs, bool confirm)
    {
        try
        {
            if (confirm)
            {
                string a = GetMenuAccept(cc)?.GetLocalizedName();
                if (!string.IsNullOrEmpty(a)) return a;
                string b = inputs?.ArmsUpAction?.GetLocalizedName();
                if (!string.IsNullOrEmpty(b)) return b;
                return "A";
            }
            else
            {
                string a = GetMenuCancel(cc)?.GetLocalizedName();
                if (!string.IsNullOrEmpty(a)) return a;
                string b = inputs?.BreakAction?.GetLocalizedName();
                if (!string.IsNullOrEmpty(b)) return b;
                return "B";
            }
        }
        catch
        {
            return confirm ? "A" : "B";
        }
    }

    private static string GetResetLabel(PlayerSelect.PlayerInputs inputs)
    {
        try
        {
            string r = inputs?.ResetAction?.GetLocalizedName();
            if (!string.IsNullOrEmpty(r)) return r;
        }
        catch { }
        return "Reset";
    }

    // --- UI Construction ---
    private static void EnsureOverlay()
    {
        if (_overlayRoot != null)
        {
            bool hadFont = _cachedFont != null;
            TryGrabFont();
            if (!hadFont && _cachedFont != null)
            {
                foreach (var t in _overlayRoot.GetComponentsInChildren<TextMeshProUGUI>(true))
                    ApplyFont(t);
            }
            return;
        }

        TryGrabFont();

        _overlayRoot = new GameObject("SplitScreenTimeAttack_NameOverlay");
        UnityEngine.Object.DontDestroyOnLoad(_overlayRoot);

        var canvas = _overlayRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;

        var scaler = _overlayRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        for (int i = 0; i < MaxPlayers; i++)
        {
            EditorViews[i] = BuildEditorView(i);
            PresetViews[i] = BuildPresetMenuView(i);
            HintViews[i] = BuildHintView(i);
        }

        Canvas.ForceUpdateCanvases();
    }

    private static void TryGrabFont()
    {
        if (_cachedFont != null && _cachedFontMat != null) return;

        TMP_Text src = UnityEngine.Object.FindObjectOfType<TextMeshProUGUI>();
        if (src == null) src = UnityEngine.Object.FindObjectOfType<TMP_Text>();

        if (src != null && src.font != null)
        {
            _cachedFont = src.font;
            Material baseMat = src.font.material != null ? src.font.material : src.fontSharedMaterial;
            _cachedFontMat = baseMat != null ? new Material(baseMat) : null;
            return;
        }

        if (TMP_Settings.defaultFontAsset != null)
        {
            _cachedFont = TMP_Settings.defaultFontAsset;
            _cachedFontMat = _cachedFont.material != null ? new Material(_cachedFont.material) : null;
        }
    }

    private static Camera FindSelectCamera()
    {
        if (Camera.main != null && Camera.main.isActiveAndEnabled)
            return Camera.main;

        Camera best = null;
        foreach (Camera c in Camera.allCameras)
        {
            if (c == null || !c.isActiveAndEnabled || c.targetTexture != null) continue;
            if (c.name.IndexOf("Cubemap", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (best == null || c.depth > best.depth)
                best = c;
        }
        return best;
    }

    private static Color GetKeyColor(int row, string label)
    {
        if (row != 4) return KeyBgNormal;
        if (label == "OK") return KeyBgOk;
        if (label == "CLR") return KeyBgDanger;
        return KeyBgAction;
    }

    private static void ApplyFont(TextMeshProUGUI tmp)
    {
        if (tmp == null) return;
        if (_cachedFont != null) tmp.font = _cachedFont;
        if (_cachedFontMat != null) tmp.fontSharedMaterial = _cachedFontMat;
    }

    private static GameObject NewUI(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<RectTransform>();
        return go;
    }

    private static IconBar BuildIconBar(string name, Transform parent, int slotCount, float fontSize)
    {
        var bar = new IconBar();
        bar.Root = NewUI(name, parent);
        var hlg = bar.Root.AddComponent<HorizontalLayoutGroup>();
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.spacing = 12f;
        hlg.childControlWidth = false;
        hlg.childControlHeight = false;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        for (int i = 0; i < slotCount; i++)
        {
            var slotGo = NewUI($"Slot_{i}", bar.Root.transform);
            slotGo.GetComponent<RectTransform>().sizeDelta = new Vector2(88f, 22f);
            var shlg = slotGo.AddComponent<HorizontalLayoutGroup>();
            shlg.childAlignment = TextAnchor.MiddleCenter;
            shlg.spacing = 4f;
            shlg.childControlWidth = false;
            shlg.childControlHeight = false;
            shlg.childForceExpandWidth = false;
            shlg.childForceExpandHeight = false;

            var imgGo = NewUI("Icon", slotGo.transform);
            var imgRt = imgGo.GetComponent<RectTransform>();
            imgRt.sizeDelta = new Vector2(20f, 20f);
            var img = imgGo.AddComponent<Image>();
            img.preserveAspect = true;
            img.raycastTarget = false;

            var badgeGo = NewUI("BadgeTxt", imgGo.transform);
            var bRt = badgeGo.GetComponent<RectTransform>();
            bRt.anchorMin = Vector2.zero;
            bRt.anchorMax = Vector2.one;
            bRt.offsetMin = new Vector2(2f, 0f);
            bRt.offsetMax = new Vector2(-2f, 0f);
            var bTmp = badgeGo.AddComponent<TextMeshProUGUI>();
            ApplyFont(bTmp);
            bTmp.fontSize = 11f;
            bTmp.fontStyle = FontStyles.Bold;
            bTmp.alignment = TextAlignmentOptions.Center;
            bTmp.color = Color.white;
            bTmp.enableAutoSizing = true;
            bTmp.fontSizeMin = 8f;
            bTmp.fontSizeMax = 12f;
            bTmp.raycastTarget = false;

            var lblGo = NewUI("Label", slotGo.transform);
            lblGo.GetComponent<RectTransform>().sizeDelta = new Vector2(54f, 20f);
            var lTmp = lblGo.AddComponent<TextMeshProUGUI>();
            ApplyFont(lTmp);
            lTmp.fontSize = fontSize;
            lTmp.fontStyle = FontStyles.Bold;
            lTmp.alignment = TextAlignmentOptions.MidlineLeft;
            lTmp.color = new Color(0.90f, 0.93f, 0.99f, 1f);
            lTmp.enableWordWrapping = false;
            lTmp.raycastTarget = false;

            bar.Slots.Add(new IconSlot
            {
                Root = slotGo,
                Img = img,
                ImgRt = imgRt,
                BadgeText = bTmp,
                LabelText = lTmp
            });
        }
        return bar;
    }

    private static void SetIconSlot(IconSlot slot, ButtonIcons.IconKind kind, string badgeTxt, Color badgeTxtColor, string labelText, Color labelColor, float labelWidth)
    {
        if (slot == null) return;
        slot.Root.SetActive(true);
        string key = $"{(int)kind}|{badgeTxt}|{labelText}";
        if (slot.LastKey == key) return;
        slot.LastKey = key;

        if (kind == ButtonIcons.IconKind.None)
        {
            slot.Img.gameObject.SetActive(false);
        }
        else
        {
            slot.Img.gameObject.SetActive(true);
            slot.Img.sprite = ButtonIcons.GetSprite(kind);
            slot.Img.color = ButtonIcons.GetTint(kind);
            slot.Img.type = kind == ButtonIcons.IconKind.Pill ? Image.Type.Sliced : Image.Type.Simple;
            float w = kind == ButtonIcons.IconKind.ArrowsLR ? 30f
                    : kind == ButtonIcons.IconKind.Pill ? Mathf.Max(26f, 12f + badgeTxt.Length * 7.5f)
                    : 20f;
            float h = kind == ButtonIcons.IconKind.ArrowsLR ? 17f : 19f;
            slot.ImgRt.sizeDelta = new Vector2(w, h);
            slot.BadgeText.text = badgeTxt ?? "";
            slot.BadgeText.color = badgeTxtColor;
        }

        slot.LabelText.text = labelText ?? "";
        slot.LabelText.color = labelColor;
        float iconW = kind == ButtonIcons.IconKind.None ? 0f : slot.ImgRt.sizeDelta.x + 4f;
        slot.LabelText.rectTransform.sizeDelta = new Vector2(labelWidth, 20f);
        slot.Root.GetComponent<RectTransform>().sizeDelta = new Vector2(iconW + labelWidth, 22f);
    }

    private static void SetButtonSlot(IconSlot slot, string rawButtonName, string actionLabel, Color labelColor, float labelWidth)
    {
        var kind = ButtonIcons.Resolve(rawButtonName, out string badgeTxt, out Color badgeColor);
        SetIconSlot(slot, kind, badgeTxt, badgeColor, actionLabel, labelColor, labelWidth);
    }

    private static void HideSlot(IconSlot slot)
    {
        if (slot?.Root != null && slot.Root.activeSelf)
            slot.Root.SetActive(false);
    }

    private static GameObject BuildCardFrame(string name, Vector2 size, out RectTransform rootRt, out GameObject innerGo)
    {
        var root = NewUI(name, _overlayRoot.transform);
        rootRt = root.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.zero;
        rootRt.pivot = new Vector2(0.5f, 0.5f);
        rootRt.sizeDelta = size;

        var border = root.AddComponent<Image>();
        border.color = PanelBorderColor;
        border.raycastTarget = false;

        innerGo = NewUI("InnerPanel", root.transform);
        var innerRt = innerGo.GetComponent<RectTransform>();
        innerRt.anchorMin = Vector2.zero;
        innerRt.anchorMax = Vector2.one;
        innerRt.offsetMin = new Vector2(3f, 3f);
        innerRt.offsetMax = new Vector2(-3f, -3f);
        var bg = innerGo.AddComponent<Image>();
        bg.color = PanelBgColor;
        bg.raycastTarget = false;

        return root;
    }

    private static PresetMenuView BuildPresetMenuView(int seat)
    {
        var view = new PresetMenuView();
        view.Root = BuildCardFrame($"PresetMenu_P{seat + 1}", new Vector2(394f, 314f), out view.Rect, out GameObject inner);

        var titleGo = NewUI("Title", inner.transform);
        var titleRt = titleGo.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -7f);
        titleRt.sizeDelta = new Vector2(-18f, 24f);
        view.TitleText = titleGo.AddComponent<TextMeshProUGUI>();
        ApplyFont(view.TitleText);
        view.TitleText.fontSize = 16f;
        view.TitleText.fontStyle = FontStyles.Bold;
        view.TitleText.color = AccentGold;
        view.TitleText.alignment = TextAlignmentOptions.Center;
        view.TitleText.raycastTarget = false;

        var scrollGo = NewUI("ScrollInfo", inner.transform);
        var sRt = scrollGo.GetComponent<RectTransform>();
        sRt.anchorMin = new Vector2(0f, 1f);
        sRt.anchorMax = new Vector2(1f, 1f);
        sRt.pivot = new Vector2(0.5f, 1f);
        sRt.anchoredPosition = new Vector2(0f, -29f);
        sRt.sizeDelta = new Vector2(-18f, 16f);
        view.ScrollInfoText = scrollGo.AddComponent<TextMeshProUGUI>();
        ApplyFont(view.ScrollInfoText);
        view.ScrollInfoText.fontSize = 11f;
        view.ScrollInfoText.color = new Color(0.75f, 0.82f, 0.94f, 0.90f);
        view.ScrollInfoText.alignment = TextAlignmentOptions.Center;
        view.ScrollInfoText.raycastTarget = false;

        // 6 visible rows (top y = -48, 37px pitch -> bottom at -270)
        const float rowTop = -48f;
        const float rowH = 33f;
        const float rowGap = 4f;

        for (int r = 0; r < VisiblePresetRows; r++)
        {
            var rowGo = NewUI($"Row_{r}", inner.transform);
            var rRt = rowGo.GetComponent<RectTransform>();
            rRt.anchorMin = new Vector2(0f, 1f);
            rRt.anchorMax = new Vector2(1f, 1f);
            rRt.pivot = new Vector2(0.5f, 1f);
            rRt.anchoredPosition = new Vector2(0f, rowTop - r * (rowH + rowGap));
            rRt.sizeDelta = new Vector2(-16f, rowH);

            var rBg = rowGo.AddComponent<Image>();
            rBg.color = RowBgNormal;
            rBg.raycastTarget = false;

            var nameGo = NewUI("Name", rowGo.transform);
            var nRt = nameGo.GetComponent<RectTransform>();
            nRt.anchorMin = new Vector2(0f, 0f);
            nRt.anchorMax = new Vector2(1f, 1f);
            nRt.offsetMin = new Vector2(12f, 0f);
            nRt.offsetMax = new Vector2(-148f, 0f);
            var nTmp = nameGo.AddComponent<TextMeshProUGUI>();
            ApplyFont(nTmp);
            nTmp.fontSize = 17f;
            nTmp.fontStyle = FontStyles.Bold;
            nTmp.alignment = TextAlignmentOptions.MidlineLeft;
            nTmp.color = Color.white;
            nTmp.enableWordWrapping = false;
            nTmp.overflowMode = TextOverflowModes.Ellipsis;
            nTmp.raycastTarget = false;

            var stGo = NewUI("Status", rowGo.transform);
            var stRt = stGo.GetComponent<RectTransform>();
            stRt.anchorMin = new Vector2(1f, 0f);
            stRt.anchorMax = new Vector2(1f, 1f);
            stRt.pivot = new Vector2(1f, 0.5f);
            stRt.anchoredPosition = new Vector2(-74f, 0f);
            stRt.sizeDelta = new Vector2(72f, rowH);
            var stTmp = stGo.AddComponent<TextMeshProUGUI>();
            ApplyFont(stTmp);
            stTmp.fontSize = 11f;
            stTmp.fontStyle = FontStyles.Bold;
            stTmp.alignment = TextAlignmentOptions.MidlineRight;
            stTmp.color = AccentGreen;
            stTmp.raycastTarget = false;

            var actGo = NewUI("ActionPill", rowGo.transform);
            var aRt = actGo.GetComponent<RectTransform>();
            aRt.anchorMin = new Vector2(1f, 0.5f);
            aRt.anchorMax = new Vector2(1f, 0.5f);
            aRt.pivot = new Vector2(1f, 0.5f);
            aRt.anchoredPosition = new Vector2(-6f, 0f);
            aRt.sizeDelta = new Vector2(62f, 23f);
            var aBg = actGo.AddComponent<Image>();
            aBg.sprite = ButtonIcons.GetSprite(ButtonIcons.IconKind.Pill);
            aBg.type = Image.Type.Sliced;
            aBg.color = KeyBgDanger;
            aBg.raycastTarget = false;

            var atGo = NewUI("ActTxt", actGo.transform);
            var atRt = atGo.GetComponent<RectTransform>();
            atRt.anchorMin = Vector2.zero;
            atRt.anchorMax = Vector2.one;
            atRt.offsetMin = Vector2.zero;
            atRt.offsetMax = Vector2.zero;
            var aTmp = atGo.AddComponent<TextMeshProUGUI>();
            ApplyFont(aTmp);
            aTmp.fontSize = 12f;
            aTmp.fontStyle = FontStyles.Bold;
            aTmp.alignment = TextAlignmentOptions.Center;
            aTmp.color = Color.white;
            aTmp.raycastTarget = false;

            view.Rows.Add(new PresetRowCell
            {
                Root = rowGo,
                Bg = rBg,
                NameText = nTmp,
                StatusText = stTmp,
                ActionPill = actGo,
                ActionBg = aBg,
                ActionText = aTmp
            });
        }

        view.FooterBar = BuildIconBar("FooterBar", inner.transform, 3, 12f);
        var fRt = view.FooterBar.Root.GetComponent<RectTransform>();
        fRt.anchorMin = new Vector2(0f, 0f);
        fRt.anchorMax = new Vector2(1f, 0f);
        fRt.pivot = new Vector2(0.5f, 0f);
        fRt.anchoredPosition = new Vector2(0f, 6f);
        fRt.sizeDelta = new Vector2(-10f, 24f);

        view.Root.SetActive(false);
        return view;
    }

    private static EditorView BuildEditorView(int seat)
    {
        var view = new EditorView();
        view.Root = BuildCardFrame($"NameEditor_P{seat + 1}", new Vector2(394f, 314f), out view.Rect, out GameObject inner);

        var titleGo = NewUI("Title", inner.transform);
        var titleRt = titleGo.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -7f);
        titleRt.sizeDelta = new Vector2(-18f, 22f);
        view.TitleText = titleGo.AddComponent<TextMeshProUGUI>();
        ApplyFont(view.TitleText);
        view.TitleText.fontSize = 16f;
        view.TitleText.fontStyle = FontStyles.Bold;
        view.TitleText.color = AccentGold;
        view.TitleText.alignment = TextAlignmentOptions.Center;
        view.TitleText.raycastTarget = false;

        var nameBox = NewUI("NameBox", inner.transform);
        var nbRt = nameBox.GetComponent<RectTransform>();
        nbRt.anchorMin = new Vector2(0f, 1f);
        nbRt.anchorMax = new Vector2(1f, 1f);
        nbRt.pivot = new Vector2(0.5f, 1f);
        nbRt.anchoredPosition = new Vector2(0f, -31f);
        nbRt.sizeDelta = new Vector2(-16f, 44f);
        var nbImg = nameBox.AddComponent<Image>();
        nbImg.color = NameBoxBgColor;
        nbImg.raycastTarget = false;

        var nbLine = NewUI("NameUnderline", nameBox.transform);
        var nblRt = nbLine.GetComponent<RectTransform>();
        nblRt.anchorMin = new Vector2(0f, 0f);
        nblRt.anchorMax = new Vector2(1f, 0f);
        nblRt.pivot = new Vector2(0.5f, 0f);
        nblRt.anchoredPosition = Vector2.zero;
        nblRt.sizeDelta = new Vector2(0f, 2f);
        var nblImg = nbLine.AddComponent<Image>();
        nblImg.color = PanelBorderColor;
        nblImg.raycastTarget = false;

        var nameTextGo = NewUI("NameText", nameBox.transform);
        var ntRt = nameTextGo.GetComponent<RectTransform>();
        ntRt.anchorMin = Vector2.zero;
        ntRt.anchorMax = Vector2.one;
        ntRt.offsetMin = new Vector2(10f, 3f);
        ntRt.offsetMax = new Vector2(-10f, -2f);
        view.NameText = nameTextGo.AddComponent<TextMeshProUGUI>();
        ApplyFont(view.NameText);
        view.NameText.fontSize = 26f;
        view.NameText.fontStyle = FontStyles.Bold;
        view.NameText.color = Color.white;
        view.NameText.alignment = TextAlignmentOptions.Center;
        view.NameText.enableAutoSizing = true;
        view.NameText.fontSizeMin = 14f;
        view.NameText.fontSizeMax = 26f;
        view.NameText.raycastTarget = false;

        const float padX = 8f;
        const float gridTop = -83f;
        const float totalW = 372f;
        const float cellGap = 3f;
        const float cellH = 35f;

        for (int r = 0; r < KeyRowCount; r++)
        {
            string[] row = KeyRows[r];
            float cellW = (totalW - cellGap * (row.Length - 1)) / row.Length;
            float y = gridTop - r * (cellH + cellGap);

            for (int c = 0; c < row.Length; c++)
            {
                string keyLabel = row[c];
                float x = padX + c * (cellW + cellGap);

                var keyGo = NewUI($"Key_{r}_{c}", inner.transform);
                var kRt = keyGo.GetComponent<RectTransform>();
                kRt.anchorMin = new Vector2(0f, 1f);
                kRt.anchorMax = new Vector2(0f, 1f);
                kRt.pivot = new Vector2(0f, 1f);
                kRt.anchoredPosition = new Vector2(x, y);
                kRt.sizeDelta = new Vector2(cellW, cellH);

                var kImg = keyGo.AddComponent<Image>();
                kImg.color = GetKeyColor(r, keyLabel);
                kImg.raycastTarget = false;

                var lblGo = NewUI("Lbl", keyGo.transform);
                var lRt = lblGo.GetComponent<RectTransform>();
                lRt.anchorMin = Vector2.zero;
                lRt.anchorMax = Vector2.one;
                lRt.offsetMin = Vector2.zero;
                lRt.offsetMax = Vector2.zero;

                var tmp = lblGo.AddComponent<TextMeshProUGUI>();
                ApplyFont(tmp);
                tmp.text = keyLabel;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;
                tmp.enableAutoSizing = true;
                tmp.fontSizeMin = 10f;
                tmp.fontSizeMax = r == 4 ? 15f : 19f;
                tmp.raycastTarget = false;

                view.Keys.Add(new KeyCell
                {
                    Row = r,
                    Col = c,
                    Bg = kImg,
                    Label = tmp
                });
            }
        }

        view.FooterBar = BuildIconBar("FooterBar", inner.transform, 3, 12f);
        var hRt = view.FooterBar.Root.GetComponent<RectTransform>();
        hRt.anchorMin = new Vector2(0f, 0f);
        hRt.anchorMax = new Vector2(1f, 0f);
        hRt.pivot = new Vector2(0.5f, 0f);
        hRt.anchoredPosition = new Vector2(0f, 5f);
        hRt.sizeDelta = new Vector2(-10f, 24f);

        view.Root.SetActive(false);
        return view;
    }

    private static HintView BuildHintView(int seat)
    {
        var hv = new HintView();
        hv.Root = NewUI($"NameHint_P{seat + 1}", _overlayRoot.transform);
        hv.Rect = hv.Root.GetComponent<RectTransform>();
        hv.Rect.anchorMin = Vector2.zero;
        hv.Rect.anchorMax = Vector2.zero;
        hv.Rect.pivot = new Vector2(0.5f, 1f);
        hv.Rect.sizeDelta = new Vector2(310f, 32f);

        var border = hv.Root.AddComponent<Image>();
        border.color = PanelBorderColor;
        border.raycastTarget = false;

        var inner = NewUI("Inner", hv.Root.transform);
        var innerRt = inner.GetComponent<RectTransform>();
        innerRt.anchorMin = Vector2.zero;
        innerRt.anchorMax = Vector2.one;
        innerRt.offsetMin = new Vector2(2f, 2f);
        innerRt.offsetMax = new Vector2(-2f, -2f);
        var bg = inner.AddComponent<Image>();
        bg.color = HintBgColor;
        bg.raycastTarget = false;

        hv.Bar = BuildIconBar("HintBar", inner.transform, 2, 13f);
        var rt = hv.Bar.Root.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(4f, 2f);
        rt.offsetMax = new Vector2(-4f, -2f);

        hv.Root.SetActive(false);
        return hv;
    }

    public static void TickOverlay()
    {
        PlayerProfiles.TickFlush();

        bool anyVisible = false;
        for (int i = 0; i < MaxPlayers; i++)
        {
            if (IsSeatCurrentlyActive(i) && (Modes[i] != PopupMode.None || IsOnNameRow[i]))
            {
                anyVisible = true;
                break;
            }
        }

        if (!anyVisible)
        {
            if (_overlayRoot != null)
            {
                for (int i = 0; i < MaxPlayers; i++)
                {
                    if (EditorViews[i]?.Root != null && EditorViews[i].Root.activeSelf) EditorViews[i].Root.SetActive(false);
                    if (PresetViews[i]?.Root != null && PresetViews[i].Root.activeSelf) PresetViews[i].Root.SetActive(false);
                    if (HintViews[i]?.Root != null && HintViews[i].Root.activeSelf) HintViews[i].Root.SetActive(false);
                }
            }
            return;
        }

        EnsureOverlay();
        Camera cam = FindSelectCamera();
        float scaleFactor = _overlayRoot.GetComponent<Canvas>().scaleFactor;
        if (scaleFactor <= 0.01f)
            scaleFactor = Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(Screen.width / 1920f, 2f), Mathf.Log(Screen.height / 1080f, 2f), 0.5f));
        float canvasW = Screen.width / scaleFactor;
        float canvasH = Screen.height / scaleFactor;
        bool cursorOn = Mathf.Repeat(Time.unscaledTime * 2f, 1f) < 0.55f;
        Color hintLblColor = new(0.88f, 0.92f, 0.99f, 1f);

        for (int i = 0; i < MaxPlayers; i++)
        {
            CreateCharacter cc = ActiveCards[i];
            EditorView ev = EditorViews[i];
            PresetMenuView pv = PresetViews[i];
            HintView hv = HintViews[i];

            if (!IsSeatCurrentlyActive(i))
            {
                if (Modes[i] != PopupMode.None) ClosePopup(i);
                IsOnNameRow[i] = false;
                ev.Root.SetActive(false);
                pv.Root.SetActive(false);
                hv.Root.SetActive(false);
                continue;
            }

            Vector2 cardCenter = GetCardScreenCenter(cc, i, cam, scaleFactor, canvasW, canvasH, ev.Rect.sizeDelta);
            bool isKbm = OwnsKeyboardMode[i] && _activeKeyboardOwner == i;
            var inputs = GetPlayerInputs(cc);

            if (Modes[i] == PopupMode.PresetMenu)
            {
                ev.Root.SetActive(false);
                hv.Root.SetActive(false);
                pv.Root.SetActive(true);
                pv.Rect.anchoredPosition = cardCenter;

                pv.TitleText.text = isKbm
                    ? $"PLAYER {i + 1} PRESETS  <color=#8FB8FF>[KBM]</color>"
                    : $"PLAYER {i + 1} PRESETS  <color=#7DFF9B>[PAD]</color>";

                int total = GetTotalMenuItems();
                EnsureMenuScroll(i, total);
                int scroll = MenuScroll[i];
                int cur = MenuCursor[i];

                bool canUp = scroll > 0;
                bool canDown = scroll + VisiblePresetRows < total;
                pv.ScrollInfoText.text = (canUp || canDown)
                    ? $"{(canUp ? "^ MORE ABOVE  " : "")}{CustomPresets.Count} saved{(canDown ? "  v MORE BELOW" : "")}"
                    : $"{CustomPresets.Count} saved profile{(CustomPresets.Count == 1 ? "" : "s")}";

                for (int r = 0; r < VisiblePresetRows; r++)
                {
                    PresetRowCell cell = pv.Rows[r];
                    int itemIdx = scroll + r;
                    if (itemIdx >= total)
                    {
                        cell.Root.SetActive(false);
                        continue;
                    }
                    cell.Root.SetActive(true);
                    bool selected = itemIdx == cur;

                    if (itemIdx == 0)
                    {
                        // + NEW PROFILE
                        cell.Bg.color = selected ? KeyBgSelected : RowBgNew;
                        cell.NameText.text = "+ NEW PROFILE";
                        cell.NameText.color = selected ? Color.black : AccentGreen;
                        cell.StatusText.text = "";
                        cell.ActionPill.SetActive(false);
                    }
                    else if (itemIdx == total - 1)
                    {
                        // DEFAULT (Player X)
                        bool isDefaultActive = string.IsNullOrEmpty(SavedNames[i]);
                        cell.Bg.color = selected ? KeyBgSelected : RowBgNormal;
                        cell.NameText.text = $"DEFAULT (Player {i + 1})";
                        cell.NameText.color = selected ? Color.black : new Color(0.84f, 0.88f, 0.96f, 1f);
                        cell.StatusText.text = isDefaultActive ? "ACTIVE" : "";
                        cell.StatusText.color = selected ? Color.black : AccentGreen;
                        cell.ActionPill.SetActive(false);
                    }
                    else
                    {
                        string pName = CustomPresets[itemIdx - 1];
                        bool isMine = !string.IsNullOrEmpty(SavedNames[i]) &&
                                      string.Equals(SavedNames[i], pName, StringComparison.OrdinalIgnoreCase);
                        bool inUseByOther = IsProfileUsedByOtherSeat(i, pName, out int otherSeat);
                        int action = (selected && !inUseByOther) ? MenuAction[i] : 0; // 0=USE, 1=SAVE, 2=DEL
                        bool onSave = action == 1;
                        bool onDel = action == 2;
                        bool confirmDel = onDel && string.Equals(MenuConfirmDeleteName[i], pName, StringComparison.OrdinalIgnoreCase);
                        bool justSaved = string.Equals(MenuSavedFlashName[i], pName, StringComparison.OrdinalIgnoreCase)
                                      && Time.unscaledTime < MenuSavedFlashUntil[i];

                        cell.Bg.color = (selected && action == 0) ? KeyBgSelected
                                      : selected ? RowBgSelected
                                      : RowBgNormal;
                        cell.NameText.text = pName;
                        cell.NameText.color = (selected && action == 0) ? Color.black : Color.white;

                        if (inUseByOther)
                        {
                            cell.StatusText.text = $"P{otherSeat + 1} IN USE";
                            cell.StatusText.color = selected ? Color.black : AccentAmber;
                            cell.ActionPill.SetActive(true);
                            cell.ActionBg.color = KeyBgLocked;
                            cell.ActionText.text = "LOCK";
                            cell.ActionText.color = new Color(0.75f, 0.78f, 0.84f, 1f);
                        }
                        else if (justSaved)
                        {
                            cell.StatusText.text = "SAVED!";
                            cell.StatusText.color = AccentGreen;
                            cell.ActionPill.SetActive(true);
                            cell.ActionBg.color = KeyBgOk;
                            cell.ActionText.text = "OK";
                            cell.ActionText.color = Color.white;
                        }
                        else
                        {
                            cell.StatusText.text = isMine ? "ACTIVE" : "";
                            cell.StatusText.color = (selected && action == 0) ? Color.black : AccentGreen;
                            cell.ActionPill.SetActive(true);
                            if (onDel)
                            {
                                cell.ActionBg.color = confirmDel ? KeyBgDangerConfirm : KeyBgDanger;
                                cell.ActionText.text = confirmDel ? "SURE?" : "DEL";
                            }
                            else if (onSave)
                            {
                                cell.ActionBg.color = KeyBgOk;
                                cell.ActionText.text = "SAVE";
                            }
                            else
                            {
                                cell.ActionBg.color = new Color(0.24f, 0.30f, 0.42f, 0.92f);
                                cell.ActionText.text = "USE";
                            }
                            cell.ActionText.color = Color.white;
                        }
                    }
                }

                string okBtn = GetActionLabel(cc, inputs, confirm: true);
                string delBtn = GetActionLabel(cc, inputs, confirm: false);
                if (isKbm)
                {
                    SetIconSlot(pv.FooterBar.Slots[0], ButtonIcons.IconKind.Pill, "ENT", Color.white, "Do", hintLblColor, 26f);
                    SetIconSlot(pv.FooterBar.Slots[1], ButtonIcons.IconKind.ArrowsLR, "", Color.white, "Save/Del", hintLblColor, 58f);
                    SetIconSlot(pv.FooterBar.Slots[2], ButtonIcons.IconKind.Pill, "ESC", Color.white, "Close", hintLblColor, 40f);
                }
                else
                {
                    SetButtonSlot(pv.FooterBar.Slots[0], okBtn, "Do", hintLblColor, 26f);
                    SetIconSlot(pv.FooterBar.Slots[1], ButtonIcons.IconKind.ArrowsLR, "", Color.white, "Save/Del", hintLblColor, 58f);
                    SetButtonSlot(pv.FooterBar.Slots[2], delBtn, "Back", hintLblColor, 36f);
                }
            }
            else if (Modes[i] == PopupMode.Keyboard)
            {
                pv.Root.SetActive(false);
                hv.Root.SetActive(false);
                ev.Root.SetActive(true);
                ev.Rect.anchoredPosition = cardCenter;

                ev.TitleText.text = isKbm
                    ? $"NEW NAME • P{i + 1}  <color=#8FB8FF>[KBM]</color>"
                    : $"NEW NAME • P{i + 1}  <color=#7DFF9B>[PAD]</color>";

                string draft = DraftNames[i] ?? "";
                ev.NameText.text = draft + (cursorOn ? "<color=#FFD830>_</color>" : " ");

                if (isKbm)
                {
                    SetIconSlot(ev.FooterBar.Slots[0], ButtonIcons.IconKind.Pill, "ENT", Color.white, "Save", hintLblColor, 36f);
                    SetIconSlot(ev.FooterBar.Slots[1], ButtonIcons.IconKind.Pill, "ESC", Color.white, "Cancel", hintLblColor, 46f);
                    SetIconSlot(ev.FooterBar.Slots[2], ButtonIcons.IconKind.None, "", Color.white, "or Type", AccentGold, 50f);
                }
                else
                {
                    string okBtn = GetActionLabel(cc, inputs, confirm: true);
                    string delBtn = GetActionLabel(cc, inputs, confirm: false);
                    string rstBtn = GetResetLabel(inputs);
                    SetButtonSlot(ev.FooterBar.Slots[0], okBtn, "Pick", hintLblColor, 32f);
                    SetButtonSlot(ev.FooterBar.Slots[1], delBtn, "Back", hintLblColor, 36f);
                    SetButtonSlot(ev.FooterBar.Slots[2], rstBtn, "Close", hintLblColor, 40f);
                }

                int selR = CursorRow[i];
                int selC = CursorCol[i];
                for (int k = 0; k < ev.Keys.Count; k++)
                {
                    KeyCell cell = ev.Keys[k];
                    bool selected = cell.Row == selR && cell.Col == selC;
                    if (selected)
                    {
                        cell.Bg.color = KeyBgSelected;
                        cell.Label.color = Color.black;
                    }
                    else
                    {
                        cell.Bg.color = GetKeyColor(cell.Row, KeyRows[cell.Row][cell.Col]);
                        cell.Label.color = Color.white;
                    }
                }
            }
            else if (IsOnNameRow[i])
            {
                ev.Root.SetActive(false);
                pv.Root.SetActive(false);
                hv.Root.SetActive(true);

                float cx, cy;
                if (cam != null)
                {
                    Transform headerTf = cc.transform.Find("GUI/BG/BG_Header") ?? GetPlayerText(cc)?.transform;
                    Vector3 wp = headerTf != null ? headerTf.position : cc.transform.position;
                    Vector3 sp = cam.WorldToScreenPoint(wp);
                    cx = sp.x / scaleFactor;
                    cy = sp.y / scaleFactor - 28f;
                }
                else
                {
                    cx = canvasW * ((i + 0.5f) / MaxPlayers);
                    cy = canvasH * 0.78f;
                }
                cx = Mathf.Clamp(cx, hv.Rect.sizeDelta.x * 0.5f + 6f, canvasW - hv.Rect.sizeDelta.x * 0.5f - 6f);
                cy = Mathf.Clamp(cy, 40f, canvasH - 10f);
                hv.Rect.anchoredPosition = new Vector2(cx, cy);

                bool hasKb = IsSeatKeyboardCapable(i, out bool hasJoy);
                if (hasKb && !hasJoy)
                {
                    if (AnyKeyboardEditing())
                    {
                        SetIconSlot(hv.Bar.Slots[0], ButtonIcons.IconKind.None, "", Color.white, "KBM busy...", AccentGold, 96f);
                        HideSlot(hv.Bar.Slots[1]);
                    }
                    else
                    {
                        SetIconSlot(hv.Bar.Slots[0], ButtonIcons.IconKind.ArrowsLR, "", Color.white, "Switch", AccentGold, 50f);
                        SetIconSlot(hv.Bar.Slots[1], ButtonIcons.IconKind.Pill, "ENT", Color.white, "Presets", Color.white, 52f);
                    }
                }
                else
                {
                    string editBtn = GetActionLabel(cc, inputs, confirm: true);
                    SetIconSlot(hv.Bar.Slots[0], ButtonIcons.IconKind.ArrowsLR, "", Color.white, "Switch", AccentGold, 50f);
                    SetButtonSlot(hv.Bar.Slots[1], editBtn, "Presets", Color.white, 52f);
                }
            }
            else
            {
                ev.Root.SetActive(false);
                pv.Root.SetActive(false);
                hv.Root.SetActive(false);
            }
        }
    }

    private static Vector2 GetCardScreenCenter(CreateCharacter cc, int seat, Camera cam, float scaleFactor, float canvasW, float canvasH, Vector2 size)
    {
        float cx, cy;
        if (cam != null)
        {
            Transform guiTf = cc.transform.Find("GUI");
            Vector3 worldCenter = guiTf != null ? guiTf.position : cc.transform.position;
            Vector3 sp = cam.WorldToScreenPoint(worldCenter);
            cx = sp.x / scaleFactor;
            cy = sp.y / scaleFactor;
        }
        else
        {
            cx = canvasW * ((seat + 0.5f) / MaxPlayers);
            cy = canvasH * 0.58f;
        }
        cx = Mathf.Clamp(cx, size.x * 0.5f + 6f, canvasW - size.x * 0.5f - 6f);
        cy = Mathf.Clamp(cy, size.y * 0.5f + 6f, canvasH - size.y * 0.5f - 6f);
        return new Vector2(cx, cy);
    }
}

[HarmonyPatch(typeof(PlayerManager), "UpdatePlayerNames")]
internal static class Patch_PlayerManager_UpdatePlayerNames
{
    private static void Postfix(PlayerManager __instance)
    {
        PlayerNamesModule.ApplyAllNamesToManager(__instance);
    }
}

[HarmonyPatch(typeof(PlayerManager), "SortPlayers")]
internal static class Patch_PlayerManager_SortPlayers
{
    private static void Postfix(PlayerManager __instance)
    {
        PlayerProfiles.FlushNow();
        PlayerNamesModule.ApplyCompactedNamesToManager(__instance);
    }
}

[HarmonyPatch(typeof(CreateCharacter), "OnEnable")]
internal static class Patch_CreateCharacter_OnEnable
{
    private static void Postfix(CreateCharacter __instance)
    {
        PlayerNamesModule.OnCardEnabled(__instance);
    }
}

[HarmonyPatch(typeof(CreateCharacter), "Update")]
internal static class Patch_CreateCharacter_Update
{
    private static bool Prefix(CreateCharacter __instance)
    {
        return PlayerNamesModule.HandleCardUpdatePrefix(__instance);
    }
}

[HarmonyPatch(typeof(CreateCharacter), "DoGraphics")]
internal static class Patch_CreateCharacter_DoGraphics
{
    private static void Postfix(CreateCharacter __instance)
    {
        int seat = __instance.playerNum - 1;
        PlayerNamesModule.UpdateHeaderVisuals(__instance, seat);
    }
}

[HarmonyPatch(typeof(PlayerSelect), "Update")]
internal static class Patch_PlayerSelect_Update
{
    private static bool Prefix(PlayerSelect __instance)
    {
        return PlayerNamesModule.HandlePlayerSelectUpdatePrefix(__instance);
    }
}

[HarmonyPatch(typeof(EscapeToMenu), "Update")]
internal static class Patch_EscapeToMenu_Update
{
    private static bool Prefix()
    {
        return !PlayerNamesModule.ShouldBlockEscape();
    }
}
