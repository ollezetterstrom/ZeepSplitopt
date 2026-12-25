using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SplitScreenTimeAttack;

[BepInPlugin("local.zeepkist.splitscreentimeattack", "SplitScreen Time Attack", "0.12.1")]
public class Plugin : BaseUnityPlugin
{
    internal static ManualLogSource Log;
    internal static ConfigEntry<bool> TimeAttackEnabled;
    internal static ConfigEntry<float> RoundDurationSeconds;
    internal static ConfigEntry<bool> PerformanceEnabled;
    internal static ConfigEntry<bool> AdaptiveQualityEnabled;
    internal static ConfigEntry<float> TargetFps;

    // Per-round Time Attack state
    internal static GameMaster ActiveMaster;
    internal static readonly Dictionary<int, float> BestTimes = new();
    internal static readonly Dictionary<int, int> FinishCounts = new();
    internal static readonly Dictionary<int, float> CurrentRunFrozenTime = new();
    internal static float RoundTimeRemaining;
    internal static bool RoundActive;
    internal static bool OvertimeActive;
    internal static bool EndingRoundNow;
    internal static bool QuittingNow;
    private static bool _finalRoundSoundTriggered;
    internal static bool ResultsAlreadyFinalized;
    private static float _endingRoundStartedAt;

    internal static readonly HashSet<int> OvertimeLockedOut = new();
    internal static readonly Dictionary<int, string> OvertimeLockReason = new();

    private static readonly Dictionary<int, float> LastRespawnTime = new();
    private static readonly HashSet<int> LoggedDeathForCurrentLife = new();
    private static readonly Dictionary<int, List<Collider>> CachedCarColliders = new();
    private const float RespawnCooldown = 0.25f;

    // Persistent native TMP gameplay HUD
    private static GameObject _hudRoot;
    private static GameObject _timerPill;
    private static TextMeshProUGUI _timerMainText;
    private static TextMeshProUGUI _timerSubText;
    private static readonly TextMeshProUGUI[] _pbTexts = new TextMeshProUGUI[4];
    private static readonly GameObject[] _pbBadges = new GameObject[4];
    private static TMP_FontAsset _cachedFont;
    private static Material _cachedFontMat;

    // Cached Reflection handles
    private static readonly FieldInfo GmSpawnsField = AccessTools.Field(typeof(GameMaster), "spawns");
    private static readonly FieldInfo GmNoStartsField = AccessTools.Field(typeof(GameMaster), "noStarts");
    private static readonly FieldInfo GmRoundEndCheck2Field = AccessTools.Field(typeof(GameMaster), "roundEndCheck2");
    private static readonly MethodInfo GmEndRound2Method = AccessTools.Method(typeof(GameMaster), "EndRound2");

    private static readonly FieldInfo RtrMasterField = AccessTools.Field(typeof(ReadyToReset), "master");
    private static readonly FieldInfo RtrIndexField = AccessTools.Field(typeof(ReadyToReset), "index");
    private static readonly FieldInfo RtrCcField = AccessTools.Field(typeof(ReadyToReset), "cc");
    private static readonly FieldInfo RtrCharacterField = AccessTools.Field(typeof(ReadyToReset), "character");
    private static readonly MethodInfo RtrDisableRaceGuiMethod = AccessTools.Method(typeof(ReadyToReset), "DisableRaceGUI");
    private static readonly MethodInfo RtrSetLocalDeadResultsMethod = AccessTools.Method(typeof(ReadyToReset), "SetLocalDeadResults", new[] { typeof(string) });
    private static readonly FieldInfo RtrAllTriggersField = AccessTools.Field(typeof(ReadyToReset), "allTriggers");
    private static readonly FieldInfo RtrFinishedField = AccessTools.Field(typeof(ReadyToReset), "finished");
    private static readonly FieldInfo RtrActuallyFinishedField = AccessTools.Field(typeof(ReadyToReset), "actuallyFinished");

    private static readonly FieldInfo DmgLookAtField = AccessTools.Field(typeof(DamageCharacterScript), "lookatScript");
    private static readonly FieldInfo DmgDeadTopField = AccessTools.Field(typeof(DamageCharacterScript), "deadTop");

    private static readonly FieldInfo CgVelocityField = AccessTools.Field(typeof(CameraGuideScript), "velocity");
    private static readonly FieldInfo CgLerpedDirField = AccessTools.Field(typeof(CameraGuideScript), "lerpedDirection");
    private static readonly FieldInfo CgSpawnTickerField = AccessTools.Field(typeof(CameraGuideScript), "spawnTicker");
    private static readonly FieldInfo CgFollowingStateField = AccessTools.Field(typeof(CameraGuideScript), "followingState");
    private static readonly FieldInfo CgBackwardsField = AccessTools.Field(typeof(CameraGuideScript), "whoopWeAreBackwards");
    private static readonly FieldInfo CgDirLerperField = AccessTools.Field(typeof(CameraGuideScript), "directionLerper");
    private static readonly FieldInfo CgTempDirField = AccessTools.Field(typeof(CameraGuideScript), "tempDirection");
    private static readonly FieldInfo CgDirGuiderField = AccessTools.Field(typeof(CameraGuideScript), "directionGuider");
    private static readonly FieldInfo CgPitchField = AccessTools.Field(typeof(CameraGuideScript), "pitch");
    private static readonly FieldInfo CgPitchDeltaField = AccessTools.Field(typeof(CameraGuideScript), "pitchDelta");
    private static readonly FieldInfo CgPrevPitchField = AccessTools.Field(typeof(CameraGuideScript), "previousPitch");
    private static readonly FieldInfo CgSmoothPitchField = AccessTools.Field(typeof(CameraGuideScript), "smoothedPitchDelta");
    private static readonly FieldInfo CgPrevForwardField = AccessTools.Field(typeof(CameraGuideScript), "previousForward");

    private static readonly FieldInfo CfInertiaField = AccessTools.Field(typeof(CameraGuideFollower), "inertia");
    private static readonly FieldInfo CfInertia2Field = AccessTools.Field(typeof(CameraGuideFollower), "inertia2");
    private static readonly FieldInfo CfEulerInertiaField = AccessTools.Field(typeof(CameraGuideFollower), "eulerInertia");
    private static readonly FieldInfo CfEulerInertia2Field = AccessTools.Field(typeof(CameraGuideFollower), "eulerInertia2");
    private static readonly FieldInfo CfRotationField = AccessTools.Field(typeof(CameraGuideFollower), "rotation");
    private static readonly FieldInfo CfSideField = AccessTools.Field(typeof(CameraGuideFollower), "side");
    private static readonly FieldInfo CfUpField = AccessTools.Field(typeof(CameraGuideFollower), "up");
    private static readonly FieldInfo CfUpMultField = AccessTools.Field(typeof(CameraGuideFollower), "upMult");
    private static readonly FieldInfo CfRollCrashLerpField = AccessTools.Field(typeof(CameraGuideFollower), "rollCrashLerp");
    private static readonly FieldInfo CfFluidSideSignField = AccessTools.Field(typeof(CameraGuideFollower), "fluidSideSign");
    private static readonly FieldInfo CfGoToUpField = AccessTools.Field(typeof(CameraGuideFollower), "goToUpPosition");
    private static readonly FieldInfo CfSmoothVelUpField = AccessTools.Field(typeof(CameraGuideFollower), "smoothedVelocityUp");
    private static readonly FieldInfo CfFlyingBackField = AccessTools.Field(typeof(CameraGuideFollower), "flyingLerpedBack");
    private static readonly FieldInfo CfFollowInverseField = AccessTools.Field(typeof(CameraGuideFollower), "followingInverse");
    private static readonly FieldInfo CfBaseMainCamPosField = AccessTools.Field(typeof(CameraGuideFollower), "baseMainCameraPosition");

    private static readonly FieldInfo DcPrevVelField = AccessTools.Field(typeof(DamageCarScript), "previousVelocity");
    private static readonly FieldInfo DcPrevPosField = AccessTools.Field(typeof(DamageCarScript), "previousPosition");
    private static readonly FieldInfo DcStartFixedVelField = AccessTools.Field(typeof(DamageCarScript), "startFixedVelocity");
    private static readonly FieldInfo DcEndFixedVelField = AccessTools.Field(typeof(DamageCarScript), "endFixedVelocity");
    private static readonly FieldInfo DcFixedDeltaVelField = AccessTools.Field(typeof(DamageCarScript), "fixedDeltaVelocity");
    private static readonly FieldInfo DcVelBeforeColField = AccessTools.Field(typeof(DamageCarScript), "velocityBeforeCollision");
    private static readonly FieldInfo DcAfterColTimerField = AccessTools.Field(typeof(DamageCarScript), "afterCollisionTimer");
    private static readonly FieldInfo DcWeJustColField = AccessTools.Field(typeof(DamageCarScript), "weJustCollided");
    private static readonly FieldInfo DcOnColEnterField = AccessTools.Field(typeof(DamageCarScript), "onCollisionEnterCollision");
    private static readonly FieldInfo DcColWithRbField = AccessTools.Field(typeof(DamageCarScript), "collidedWithRigidbody");
    private static readonly FieldInfo DcOneWheelKilledField = AccessTools.Field(typeof(DamageCarScript), "isOneWheelKilledManually");
    private static readonly FieldInfo DcFixedIterField = AccessTools.Field(typeof(DamageCarScript), "fixedUpdateIterator");
    private static readonly FieldInfo DcFixedYieldIterField = AccessTools.Field(typeof(DamageCarScript), "fixedYieldIterator");
    private static readonly FieldInfo DcStartPosListField = AccessTools.Field(typeof(DamageCarScript), "start_positions");
    private static readonly FieldInfo DcStartVelListField = AccessTools.Field(typeof(DamageCarScript), "start_velocities");
    private static readonly FieldInfo DcEndPosListField = AccessTools.Field(typeof(DamageCarScript), "end_positions");
    private static readonly FieldInfo DcEndVelListField = AccessTools.Field(typeof(DamageCarScript), "end_velocities");
    private static readonly FieldInfo DcPrevPosListField = AccessTools.Field(typeof(DamageCarScript), "previousPositions");

    private static readonly FieldInfo CcLocalVelField = AccessTools.Field(typeof(New_ControlCar), "localVelocity");
    private static readonly FieldInfo CcLocalAngVelField = AccessTools.Field(typeof(New_ControlCar), "localAngularVelocity");
    private static readonly FieldInfo CcPrevLocalVelField = AccessTools.Field(typeof(New_ControlCar), "previousLocalVelocity");
    private static readonly FieldInfo CcOnMonorailField = AccessTools.Field(typeof(New_ControlCar), "isCurrentlyOnMonorail");

    private static readonly FieldInfo PgCanBreakField = AccessTools.Field(typeof(ParagliderPilot), "canBreak");
    private static readonly FieldInfo AwRpsField = AccessTools.Field(typeof(AnimateWheels), "rps");

    private static readonly FieldInfo RtrPrevRacepointsField = AccessTools.Field(typeof(ReadyToReset), "prevRacepoints");
    private static readonly FieldInfo RtrTimeOutTickerField = AccessTools.Field(typeof(ReadyToReset), "timeOutTicker");
    private static readonly FieldInfo RtrArmTimeOutField = AccessTools.Field(typeof(ReadyToReset), "armTimeOutTicker");
    private static readonly FieldInfo RtrAllowTimeOutField = AccessTools.Field(typeof(ReadyToReset), "allowTimeoutTicker");
    private static readonly FieldInfo RtrExternalKilledField = AccessTools.Field(typeof(ReadyToReset), "externalKilled");
    private static readonly FieldInfo RtrKilledByKillBlockField = AccessTools.Field(typeof(ReadyToReset), "killedByKillBlock");
    private static readonly FieldInfo RtrInvertMsgTickerField = AccessTools.Field(typeof(ReadyToReset), "invertMessageTicker");
    private static readonly FieldInfo RtrInvertSteerStrField = AccessTools.Field(typeof(ReadyToReset), "invertSteeringString");
    private static readonly FieldInfo RtrInvertArmsStrField = AccessTools.Field(typeof(ReadyToReset), "invertArmsUpString");
    private static readonly FieldInfo RtrSplitCoroutineField = AccessTools.Field(typeof(ReadyToReset), "splitCorotuine");
    private static readonly FieldInfo RtrSteeringCoroutineField = AccessTools.Field(typeof(ReadyToReset), "steeringCoroutine");

    private sealed class LimbPose
    {
        public Rigidbody Rb;
        public Vector3 LocalPos;
        public Quaternion LocalRot;
    }

    private sealed class CarResetSnapshot
    {
        public readonly List<LimbPose> RagdollLimbs = new();
        public CameraGuideFollower Follower;
        public CameraGuideScript Guide;
        public bool GuideRbIsChildOfCar;
        public Vector3 GuideRbLocalPos;
        public Quaternion GuideRbLocalRot;
        public bool HasGuideRbPose;
        public int SpawnCameraState;
        public bool SpawnIsFirstPerson;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SetupCar, CarResetSnapshot> CarSnapshots = new();
    private static bool _loggedCameraResetDiag;

    internal static readonly FieldInfo SettingsItemRectsField = AccessTools.Field(typeof(SettingsUI), "ItemRects");
    internal static readonly MethodInfo SettingsHeaderMethod = AccessTools.Method(typeof(SettingsUI), "GenerateHeader", new[] { typeof(string) });
    internal static readonly MethodInfo SettingsToggleMethod = AccessTools.Method(typeof(SettingsUI), "GenerateToggle", new[] { typeof(string), typeof(bool) });
    internal static readonly MethodInfo SettingsStringMethod = AccessTools.Method(typeof(SettingsUI), "GenerateString", new[] { typeof(string), typeof(string), typeof(string), typeof(TMP_InputField.ContentType) });
    internal static readonly MethodInfo SettingsRedrawMethod = AccessTools.Method(typeof(SettingsUI), "Redraw");

    private static readonly Color AccentGold = new(1f, 0.85f, 0.22f, 1f);

    private Harmony _harmony;

    private void Awake()
    {
        Log = Logger;

        TimeAttackEnabled = Config.Bind("General", "Enabled", true, "Enable rolling Time Attack mode in local split-screen.");
        RoundDurationSeconds = Config.Bind("General", "RoundDurationSeconds", 180f, "Length of each split-screen Time Attack round in seconds.");
        PerformanceEnabled = Config.Bind("Performance", "Enabled", true, "Enable split-screen optimizations (zero-alloc LOD traversal, etc.).");
        AdaptiveQualityEnabled = Config.Bind("Performance", "AdaptiveQuality", true, "Automatically scale shadow distance & LOD bias to hold TargetFps in split-screen.");
        TargetFps = Config.Bind("Performance", "TargetFps", 60f, "Target frame rate for Adaptive Quality.");
        PlayerNamesModule.Init(Config);
        FinalRoundAudioModule.Init(this, Config);

        _harmony = new Harmony("local.zeepkist.splitscreentimeattack");
        _harmony.PatchAll();
        SceneManager.activeSceneChanged += OnActiveSceneChanged;
        Log.LogInfo($"Phase 12.1 (Scene/Menu Cleanup + Clear End-Round Flow + FOV Snap) loaded OK! Enabled={TimeAttackEnabled.Value}, RoundDuration={RoundDurationSeconds.Value}s");
    }

    private void OnDestroy()
    {
        SceneManager.activeSceneChanged -= OnActiveSceneChanged;
    }

    private static void OnActiveSceneChanged(Scene oldScene, Scene newScene)
    {
        PlayerNamesModule.ClearOverlay();
        ClearRoundState($"scene changed -> {newScene.name}");
    }

    internal static void ClearRoundState(string reason)
    {
        bool hadState = RoundActive || OvertimeActive || EndingRoundNow || ActiveMaster != null || BestTimes.Count > 0;
        ActiveMaster = null;
        RoundActive = false;
        OvertimeActive = false;
        EndingRoundNow = false;
        QuittingNow = false;
        _finalRoundSoundTriggered = false;
        ResultsAlreadyFinalized = false;
        _endingRoundStartedAt = 0f;
        RoundTimeRemaining = 0f;
        BestTimes.Clear();
        FinishCounts.Clear();
        CurrentRunFrozenTime.Clear();
        OvertimeLockedOut.Clear();
        OvertimeLockReason.Clear();
        LastRespawnTime.Clear();
        LoggedDeathForCurrentLife.Clear();
        CachedCarColliders.Clear();
        StabilityModule.ClearFans();
        _loggedCameraResetDiag = false;
        HideGameplayHud();
        FinalRoundAudioModule.Stop();
        AdaptiveQualityModule.Restore();
        ProfilerModule.ResetForNewRound();
        if (hadState && Log != null)
            Log.LogInfo($"[Phase 12.1] Cleared round state ({reason})");
    }

    internal static bool IsSplitScreenTimeAttack()
    {
        return TimeAttackEnabled != null
            && TimeAttackEnabled.Value
            && PlayerManager.Instance != null
            && PlayerManager.Instance.amountOfPlayers > 1;
    }

    internal static GameMaster GetMaster(ReadyToReset rtr) => RtrMasterField?.GetValue(rtr) as GameMaster;
    internal static int GetIndex(ReadyToReset rtr) => RtrIndexField != null ? (int)RtrIndexField.GetValue(rtr) : -1;
    internal static New_ControlCar GetCC(ReadyToReset rtr) => RtrCcField?.GetValue(rtr) as New_ControlCar;
    private static bool IsRoundEndCheck2(GameMaster master) => master != null && GmRoundEndCheck2Field != null && (bool)GmRoundEndCheck2Field.GetValue(master);

    internal static string FormatTime(float seconds)
    {
        if (seconds <= 0f) return "--:--.---";
        TimeSpan ts = TimeSpan.FromSeconds(seconds);
        return $"{(int)ts.TotalMinutes:00}:{ts.Seconds:00}.{ts.Milliseconds:000}";
    }

    private static void TryGrabNativeFontStyle(GameMaster master)
    {
        if (_cachedFont != null && _cachedFontMat != null) return;
        if (master != null && master.PlayerScreensUI != null)
        {
            PlayerScreenPointer p = master.PlayerScreensUI.GetScreen(0);
            TMP_Text src = p?.checkpoints ?? p?.elapsedTime ?? p?.velocity;
            if (src != null && src.font != null)
            {
                _cachedFont = src.font;
                _cachedFontMat = new Material(src.fontSharedMaterial);
                _cachedFontMat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.28f);
                _cachedFontMat.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
                _cachedFontMat.EnableKeyword("OUTLINE_ON");
                return;
            }
        }
        TMP_Text any = UnityEngine.Object.FindObjectOfType<TMP_Text>();
        if (any != null && any.font != null)
        {
            _cachedFont = any.font;
            _cachedFontMat = new Material(any.fontSharedMaterial);
            _cachedFontMat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.28f);
            _cachedFontMat.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
            _cachedFontMat.EnableKeyword("OUTLINE_ON");
        }
    }

    private static void ApplyNativeStyle(TextMeshProUGUI tmp)
    {
        if (tmp == null) return;
        if (_cachedFont != null) tmp.font = _cachedFont;
        if (_cachedFontMat != null) tmp.fontSharedMaterial = _cachedFontMat;
        tmp.outlineWidth = 0.22f;
        tmp.outlineColor = new Color32(0, 0, 0, 220);
    }

    private static GameObject CreateUIObject(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<RectTransform>();
        return go;
    }

    private static void EnsureHud()
    {
        if (_hudRoot != null)
        {
            if (_cachedFont == null || _cachedFontMat == null)
            {
                TryGrabNativeFontStyle(ActiveMaster);
                if (_cachedFont != null)
                {
                    foreach (var t in _hudRoot.GetComponentsInChildren<TextMeshProUGUI>(true))
                        ApplyNativeStyle(t);
                }
            }
            return;
        }

        TryGrabNativeFontStyle(ActiveMaster);

        _hudRoot = new GameObject("SplitScreenTimeAttack_HUD");
        UnityEngine.Object.DontDestroyOnLoad(_hudRoot);

        Canvas canvas = _hudRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;

        CanvasScaler scaler = _hudRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // 1. Clean borderless top-center round timer (native Zeepkist outlined text)
        _timerPill = CreateUIObject("TimerPill", _hudRoot.transform);
        RectTransform pillRt = _timerPill.GetComponent<RectTransform>();
        pillRt.anchorMin = new Vector2(0.5f, 1f);
        pillRt.anchorMax = new Vector2(0.5f, 1f);
        pillRt.pivot = new Vector2(0.5f, 1f);
        pillRt.anchoredPosition = new Vector2(0f, -10f);
        pillRt.sizeDelta = new Vector2(420f, 64f);

        GameObject mainObj = CreateUIObject("TimerMain", _timerPill.transform);
        RectTransform mainRt = mainObj.GetComponent<RectTransform>();
        mainRt.anchorMin = new Vector2(0f, 0.34f);
        mainRt.anchorMax = new Vector2(1f, 1f);
        mainRt.offsetMin = Vector2.zero;
        mainRt.offsetMax = Vector2.zero;

        _timerMainText = mainObj.AddComponent<TextMeshProUGUI>();
        ApplyNativeStyle(_timerMainText);
        _timerMainText.alignment = TextAlignmentOptions.Center;
        _timerMainText.fontStyle = FontStyles.Bold;
        _timerMainText.color = Color.white;
        _timerMainText.enableAutoSizing = true;
        _timerMainText.fontSizeMin = 20f;
        _timerMainText.fontSizeMax = 36f;
        _timerMainText.raycastTarget = false;

        GameObject subObj = CreateUIObject("TimerSub", _timerPill.transform);
        RectTransform subRt = subObj.GetComponent<RectTransform>();
        subRt.anchorMin = new Vector2(0f, 0f);
        subRt.anchorMax = new Vector2(1f, 0.38f);
        subRt.offsetMin = Vector2.zero;
        subRt.offsetMax = Vector2.zero;

        _timerSubText = subObj.AddComponent<TextMeshProUGUI>();
        ApplyNativeStyle(_timerSubText);
        _timerSubText.alignment = TextAlignmentOptions.Center;
        _timerSubText.color = AccentGold;
        _timerSubText.enableAutoSizing = true;
        _timerSubText.fontSizeMin = 12f;
        _timerSubText.fontSizeMax = 18f;
        _timerSubText.raycastTarget = false;
        _timerPill.SetActive(false);

        // 2. Clean borderless per-player PB readout — floating right above 0/2 in each viewport
        for (int i = 0; i < 4; i++)
        {
            GameObject badge = CreateUIObject($"PB_Badge_P{i + 1}", _hudRoot.transform);
            RectTransform brt = badge.GetComponent<RectTransform>();
            brt.pivot = new Vector2(0f, 0f);
            brt.sizeDelta = new Vector2(280f, 76f);

            TextMeshProUGUI tmp = badge.AddComponent<TextMeshProUGUI>();
            ApplyNativeStyle(tmp);
            tmp.alignment = TextAlignmentOptions.BottomLeft;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = Color.white;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 13f;
            tmp.fontSizeMax = 24f;
            tmp.raycastTarget = false;

            badge.SetActive(false);
            _pbBadges[i] = badge;
            _pbTexts[i] = tmp;
        }
    }

    private static void HideGameplayHud()
    {
        if (_timerPill != null && _timerPill.activeSelf)
            _timerPill.SetActive(false);
        for (int i = 0; i < 4; i++)
        {
            if (_pbBadges[i] != null && _pbBadges[i].activeSelf)
                _pbBadges[i].SetActive(false);
        }
    }

    private static bool ShouldHideHud(GameMaster master)
    {
        if (QuittingNow || master == null) return true;
        if (master.pauseMenuHandler != null && master.pauseMenuHandler.IsPaused) return true;
        if (master.isPhotoMode) return true;
        if (master.RaceResultsUI != null && master.RaceResultsUI.IsOpen) return true;
        if (PlayerManager.Instance != null && PlayerManager.Instance.currentOpenSettingsMenu != null) return true;
        return false;
    }

    private static CarResetSnapshot CaptureCarSnapshot(SetupCar car)
    {
        if (car == null) return null;
        var snap = new CarResetSnapshot();
        Rigidbody carRb = car.cc != null ? car.cc.GetRB() : null;

        if (car.fakeRagdoll != null)
        {
            var limbs = car.fakeRagdoll.GetComponentsInChildren<Rigidbody>(true);
            for (int r = 0; r < limbs.Length; r++)
            {
                Rigidbody limb = limbs[r];
                if (limb == null || limb == carRb) continue;
                snap.RagdollLimbs.Add(new LimbPose
                {
                    Rb = limb,
                    LocalPos = car.transform.InverseTransformPoint(limb.transform.position),
                    LocalRot = Quaternion.Inverse(car.transform.rotation) * limb.transform.rotation
                });
            }
        }

        CameraGuideFollower follower = car.cc?.cameraManager?.follower;
        if (follower == null)
            follower = car.GetComponentInChildren<CameraGuideFollower>(true);
        snap.Follower = follower;

        CameraGuideScript guide = follower != null ? follower.guide : null;
        if (guide == null)
            guide = car.GetComponentInChildren<CameraGuideScript>(true);
        snap.Guide = guide;

        if (guide != null && guide.ownRB != null)
        {
            snap.GuideRbIsChildOfCar = guide.ownRB.transform.IsChildOf(car.transform);
            snap.GuideRbLocalPos = car.transform.InverseTransformPoint(guide.ownRB.transform.position);
            snap.GuideRbLocalRot = Quaternion.Inverse(car.transform.rotation) * guide.ownRB.transform.rotation;
            snap.HasGuideRbPose = true;
        }

        if (car.cc?.cameraManager != null)
        {
            snap.SpawnCameraState = car.cc.cameraManager.currentCameraState;
            snap.SpawnIsFirstPerson = car.cc.cameraManager.isFirstPerson;
        }

        return snap;
    }

    private static void RegisterCarSnapshot(SetupCar car)
    {
        if (car == null) return;
        CarResetSnapshot snap = CaptureCarSnapshot(car);
        if (snap == null) return;
        CarSnapshots.Remove(car);
        CarSnapshots.Add(car, snap);
    }

    internal static void StartNewRound(GameMaster master)
    {
        ActiveMaster = master;
        BestTimes.Clear();
        FinishCounts.Clear();
        CurrentRunFrozenTime.Clear();
        LastRespawnTime.Clear();
        LoggedDeathForCurrentLife.Clear();
        CachedCarColliders.Clear();
        _loggedCameraResetDiag = false;
        RoundTimeRemaining = Mathf.Max(10f, RoundDurationSeconds.Value);
        RoundActive = IsSplitScreenTimeAttack();
        OvertimeActive = false;
        EndingRoundNow = false;
        QuittingNow = false;
        _finalRoundSoundTriggered = false;
        ResultsAlreadyFinalized = false;
        _endingRoundStartedAt = 0f;
        OvertimeLockedOut.Clear();
        OvertimeLockReason.Clear();
        ProfilerModule.ResetForNewRound();

        EnsureHud();
        if (RoundActive)
        {
            for (int i = 0; i < master.carSetups.Count; i++)
            {
                SetupCar car = master.carSetups[i];
                CachedCarColliders[i] = CollectCarColliders(car);
                RegisterCarSnapshot(car);
            }
            Log.LogInfo($"[Phase 12.1] Started Time Attack round: {RoundTimeRemaining:F0}s, players={master.carSetups.Count}");
        }
        else
        {
            HideGameplayHud();
        }
    }

    internal static void RecordPlayerFinish(int playerIndex, float time)
    {
        if (playerIndex < 0 || time <= 0f) return;

        // If finishing during overtime, lock them out so final scoreboard waits only for remaining racers.
        if (OvertimeActive)
            LockOutOvertimePlayer(ActiveMaster, playerIndex, "FINISHED");

        if (ActiveMaster != null && playerIndex < ActiveMaster.playerResults.Count)
        {
            if (ActiveMaster.playerResults[playerIndex].racepoints < ActiveMaster.racePoints)
            {
                Log.LogInfo($"[Phase 8] Player {playerIndex + 1} crossed finish missing checkpoints ({ActiveMaster.playerResults[playerIndex].racepoints}/{ActiveMaster.racePoints}) — not counted as PB");
                return;
            }
        }
        CurrentRunFrozenTime[playerIndex] = time;

        FinishCounts.TryGetValue(playerIndex, out int count);
        FinishCounts[playerIndex] = count + 1;

        if (!BestTimes.TryGetValue(playerIndex, out float prev) || time < prev)
        {
            BestTimes[playerIndex] = time;
            Log.LogInfo($"[Phase 8] Player {playerIndex + 1} NEW PB: {FormatTime(time)} (finish #{count + 1})");
        }
        else
        {
            Log.LogInfo($"[Phase 8] Player {playerIndex + 1} finished: {FormatTime(time)} (PB stays {FormatTime(prev)})");
        }
    }

    internal static void LockOutOvertimePlayer(GameMaster master, int playerIndex, string reason)
    {
        if (playerIndex < 0) return;
        if (OvertimeLockedOut.Add(playerIndex))
        {
            OvertimeLockReason[playerIndex] = reason;
            if (master != null && playerIndex < master.PlayersReady.Count && master.PlayersReady[playerIndex] != null)
            {
                ReadyToReset rtr = master.PlayersReady[playerIndex];
                rtr.GetRidOfTimeOutTicker();
                if (reason == "DONE" && rtr.ticker != null)
                    rtr.ticker.what_tick = false;
            }
            Log.LogInfo($"[Overtime] Player {playerIndex + 1} locked out ({reason})");
        }
    }

    internal static void EnterOvertime(GameMaster master, string reason)
    {
        if (master == null || OvertimeActive || EndingRoundNow || master.GetRoundEnded())
            return;

        RoundActive = false;
        OvertimeActive = true;
        OvertimeLockedOut.Clear();
        OvertimeLockReason.Clear();

        int count = Mathf.Min(master.PlayersReady.Count, master.carSetups.Count);
        for (int i = 0; i < count; i++)
        {
            ReadyToReset rtr = master.PlayersReady[i];
            SetupCar car = master.carSetups[i];
            if (rtr == null || car == null || car.cc == null)
            {
                LockOutOvertimePlayer(master, i, "DONE");
                continue;
            }

            bool isFinished = (RtrFinishedField != null && (bool)RtrFinishedField.GetValue(rtr))
                || (RtrActuallyFinishedField != null && (bool)RtrActuallyFinishedField.GetValue(rtr));
            if (isFinished)
                LockOutOvertimePlayer(master, i, "FINISHED");
            else if (car.cc.GetDead())
                LockOutOvertimePlayer(master, i, "CRASHED");
        }

        int stillRacing = Mathf.Max(0, count - OvertimeLockedOut.Count);
        Log.LogInfo($"[Overtime] Entered FINAL RUN ({reason}) — {stillRacing}/{count} still racing");

        if (stillRacing == 0)
            TriggerEndRound(master, "no players still racing");
        else if (!_finalRoundSoundTriggered)
        {
            _finalRoundSoundTriggered = true;
            FinalRoundAudioModule.Play();
        }
    }

    internal static void ApplyBestTimesToResults(GameMaster master, string source)
    {
        if (master?.playerResults == null) return;
        for (int j = 0; j < master.playerResults.Count; j++)
        {
            var res = master.playerResults[j];
            if (res == null) continue;
            // Match by res.playerNum (NOT list index!) so sorted/reordered lists never mix up players.
            int pIdx = res.playerNum;
            if (BestTimes.TryGetValue(pIdx, out float pb) && pb > 0f)
            {
                res.SetTime(pb);
                res.racepoints = master.racePoints;
                Log.LogInfo($"[Scoreboard:{source}] P{pIdx + 1} ({PlayerNamesModule.GetEffectiveName(pIdx)}) = {FormatTime(pb)}");
            }
            else
            {
                res.SetTime(0f);
                res.racepoints = 0;
                Log.LogInfo($"[Scoreboard:{source}] P{pIdx + 1} ({PlayerNamesModule.GetEffectiveName(pIdx)}) = DNF");
            }
        }
    }

    internal static void TriggerEndRound(GameMaster master, string reason)
    {
        if (master == null || EndingRoundNow || master.GetRoundEnded())
            return;

        OvertimeActive = false;
        EndingRoundNow = true;
        RoundActive = false;
        _endingRoundStartedAt = Time.unscaledTime;
        FinalRoundAudioModule.Stop();

        Log.LogInfo($"[Phase 8] Ending Time Attack round ({reason}). Writing best times...");
        ApplyBestTimesToResults(master, "EndRound");

        for (int i = 0; i < master.PlayersReady.Count; i++)
        {
            if (master.PlayersReady[i] != null)
            {
                master.PlayersReady[i].ready = true;
            }
        }
    }

    private static string GetPrimaryResetKeyName(GameMaster master)
    {
        if (master != null && master.carSetups.Count > 0 && master.carSetups[0]?.cc?.ResetAction != null)
        {
            string key = master.carSetups[0].cc.ResetAction.GetLocalizedName();
            if (!string.IsNullOrEmpty(key)) return key;
        }
        return "Reset";
    }

    internal static void TickRoundAndResets(GameMaster master)
    {
        if (QuittingNow || master == null || master.IsRestartDebounce("TimeAttackPoll"))
            return;

        ActiveMaster = master;

        if ((master.pauseMenuHandler != null && master.pauseMenuHandler.IsPaused)
            || master.isPhotoMode
            || (PlayerManager.Instance != null && PlayerManager.Instance.currentOpenSettingsMenu != null))
            return;

        // Allow pressing F9 a second time (after a short 0.8s debounce) once results are ready after TIME'S UP!
        if (EndingRoundNow && !IsRoundEndCheck2(master))
        {
            if (master.allowDoingResultsScreen && (Time.unscaledTime - _endingRoundStartedAt) >= 0.8f && Input.GetKeyDown(KeyCode.F9) && GmEndRound2Method != null)
            {
                if (GmEndRound2Method.Invoke(master, null) is IEnumerator routine)
                {
                    Log.LogInfo("[Phase 12.1] F9 pressed on TIME'S UP screen -> opening results");
                    master.StartCoroutine(routine);
                }
            }
            return;
        }

        // Overtime ("FINAL RUN!"): players may finish their current run, NO respawns allowed.
        // Round only ends when ALL players are finished/dead/done, or F9 is pressed again.
        if (OvertimeActive && !master.GetRoundEnded())
        {
            if (Input.GetKeyDown(KeyCode.F9))
            {
                TriggerEndRound(master, "F9 skipped overtime");
                return;
            }

            int otCount = Mathf.Min(master.PlayersReady.Count, master.carSetups.Count);
            for (int i = 0; i < otCount; i++)
            {
                if (OvertimeLockedOut.Contains(i)) continue;

                ReadyToReset rtr = master.PlayersReady[i];
                SetupCar car = master.carSetups[i];
                if (rtr == null || car == null || car.cc == null)
                {
                    LockOutOvertimePlayer(master, i, "DONE");
                    continue;
                }

                bool isFinished = (RtrFinishedField != null && (bool)RtrFinishedField.GetValue(rtr))
                    || (RtrActuallyFinishedField != null && (bool)RtrActuallyFinishedField.GetValue(rtr));
                if (isFinished)
                {
                    LockOutOvertimePlayer(master, i, "FINISHED");
                }
                else if (car.cc.GetDead())
                {
                    LockOutOvertimePlayer(master, i, "CRASHED");
                }
                else if (car.cc.ResetAction != null && car.cc.ResetAction.buttonDown && !rtr.photomodeIsActiveSoDontKillManually)
                {
                    // Pressing Reset during final round kills the player (no respawn!).
                    KillPlayerForOvertime(master, i, rtr, car);
                }
            }

            if (OvertimeLockedOut.Count >= otCount)
            {
                TriggerEndRound(master, "all players done in overtime");
            }
            return;
        }

        if (master.GetRoundEnded() || !RoundActive)
            return;

        RoundTimeRemaining = Mathf.Max(0f, RoundTimeRemaining - Time.deltaTime);

        // Start the final round voice line 0.5s early so it hits right on "00:00 / FINAL RUN!"
        if (!_finalRoundSoundTriggered && RoundTimeRemaining <= 0.5f && RoundTimeRemaining > 0f)
        {
            _finalRoundSoundTriggered = true;
            FinalRoundAudioModule.Play();
        }

        if (Input.GetKeyDown(KeyCode.F9) || RoundTimeRemaining <= 0f)
        {
            EnterOvertime(master, Input.GetKeyDown(KeyCode.F9) ? "F9 pressed" : "timer expired");
            return;
        }

        int count = Mathf.Min(master.PlayersReady.Count, master.carSetups.Count);
        for (int i = 0; i < count; i++)
        {
            ReadyToReset rtr = master.PlayersReady[i];
            if (rtr == null) continue;

            New_ControlCar cc = GetCC(rtr);
            if (cc == null) continue;

            if (cc.GetDead() && LoggedDeathForCurrentLife.Add(i))
            {
                Log.LogInfo($"[Phase 8] Player {i + 1} died (rtr.enabled={rtr.enabled})");
            }

            if (cc.ResetAction.buttonDown && !rtr.photomodeIsActiveSoDontKillManually && master.carSetups.Count > 1)
            {
                RespawnSinglePlayer(master, i);
            }
        }
    }

    private static void KillPlayerForOvertime(GameMaster master, int playerIndex, ReadyToReset rtr, SetupCar car)
    {
        try
        {
            if (rtr != null)
            {
                rtr.ready = true;
                rtr.GetRidOfTimeOutTicker();
                RtrDisableRaceGuiMethod?.Invoke(rtr, null);
                var dmg = RtrCharacterField?.GetValue(rtr) as DamageCharacterScript ?? car?.cc?.damageDuge;
                if (dmg != null)
                {
                    dmg.KillCharacter(true, "FinalRunReset", DamageCharacterScript.DeathReasonEnum.Gameplay_Crashed);
                    RtrSetLocalDeadResultsMethod?.Invoke(rtr, new object[] { dmg.GetDeathReasonString(DamageCharacterScript.DeathReasonEnum.Gameplay_Crashed) });
                }
                rtr.enabled = false;
            }
            else if (car?.cc?.damageDuge != null)
            {
                car.cc.damageDuge.KillCharacter(true, "FinalRunReset", DamageCharacterScript.DeathReasonEnum.Gameplay_Crashed);
            }
        }
        catch (Exception ex)
        {
            Log?.LogWarning($"[Overtime] KillPlayerForOvertime failed for P{playerIndex + 1}: {ex.Message}");
        }
        LockOutOvertimePlayer(master, playerIndex, "CRASHED");
    }

    private void LateUpdate()
    {
        PlayerNamesModule.TickOverlay();
        ProfilerModule.Tick();
        bool pausedOrMenu = ShouldHideHud(ActiveMaster);
        FinalRoundAudioModule.SetPaused(pausedOrMenu);
        bool inSplitScreenRace = ActiveMaster != null
            && !ActiveMaster.GetRoundEnded()
            && !pausedOrMenu
            && PlayerManager.Instance != null
            && PlayerManager.Instance.amountOfPlayers > 1;
        AdaptiveQualityModule.Tick(inSplitScreenRace);

        bool enabledNow = IsSplitScreenTimeAttack();
        bool showActiveTimer = enabledNow && RoundActive && ActiveMaster != null && !ActiveMaster.GetRoundEnded();
        bool showOvertimeBanner = enabledNow && OvertimeActive && ActiveMaster != null && !ActiveMaster.GetRoundEnded();
        bool showTimesUpBanner = enabledNow && EndingRoundNow && ActiveMaster != null && !IsRoundEndCheck2(ActiveMaster);

        if ((!showActiveTimer && !showOvertimeBanner && !showTimesUpBanner) || pausedOrMenu)
        {
            HideGameplayHud();
            return;
        }

        EnsureHud();
        if (_timerPill != null && !_timerPill.activeSelf)
            _timerPill.SetActive(true);

        if (showTimesUpBanner)
        {
            _timerMainText.text = "TIME'S UP!";
            _timerMainText.color = AccentGold;
            if (ActiveMaster.allowDoingResultsScreen)
                _timerSubText.text = $"Press [{GetPrimaryResetKeyName(ActiveMaster)}] or [F9] for Results";
            else
                _timerSubText.text = "Finalizing results...";
            _timerSubText.color = Color.white;
        }
        else if (showOvertimeBanner)
        {
            int totalPlayers = Mathf.Min(ActiveMaster.PlayersReady.Count, ActiveMaster.carSetups.Count);
            int remaining = Mathf.Max(0, totalPlayers - OvertimeLockedOut.Count);
            _timerMainText.text = "FINAL RUN!";
            _timerMainText.color = AccentGold;
            _timerSubText.text = $"{remaining} racing  •  No respawns  •  F9: End";
            _timerSubText.color = Color.white;
        }
        else
        {
            int mins = Mathf.FloorToInt(RoundTimeRemaining / 60f);
            int secs = Mathf.FloorToInt(RoundTimeRemaining % 60f);
            _timerMainText.text = $"{mins:00}:{secs:00}";
            _timerMainText.color = RoundTimeRemaining <= 15f ? AccentGold : Color.white;
            _timerSubText.text = "TIME ATTACK  •  F9: Final Run";
            _timerSubText.color = AccentGold;
        }

        // Scalable native outlined PB text floating right above 0/2 in each viewport
        PlayerManager mgr = ActiveMaster.manager != null ? ActiveMaster.manager : PlayerManager.Instance;
        if (mgr == null) return;

        int n = Mathf.Min(ActiveMaster.carSetups.Count, 4);
        for (int i = 0; i < 4; i++)
        {
            if (_pbBadges[i] == null || _pbTexts[i] == null) continue;
            if (i >= n)
            {
                _pbBadges[i].SetActive(false);
                continue;
            }

            _pbBadges[i].SetActive(true);
            Rect camRect;
            if (n == 2)
                camRect = mgr.instellingen.Settings.splitscreen_twoplayerlayout_vertical ? mgr.rects2P_vertical[i] : mgr.rects2P[i];
            else if (n == 3)
                camRect = mgr.rects3P[i];
            else
                camRect = mgr.rects4P[i];

            RectTransform brt = _pbBadges[i].GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(camRect.x, camRect.y);
            brt.anchorMax = new Vector2(camRect.x, camRect.y);
            brt.anchoredPosition = new Vector2(22f, 118f);

            ReadyToReset rtr = i < ActiveMaster.PlayersReady.Count ? ActiveMaster.PlayersReady[i] : null;
            string pName = (mgr.playersNames != null && i < mgr.playersNames.Count && !string.IsNullOrEmpty(mgr.playersNames[i]))
                ? mgr.playersNames[i]
                : PlayerNamesModule.GetEffectiveName(i);
            string liveStr = CurrentRunFrozenTime.TryGetValue(i, out float frozenTime)
                ? $"<color=#7DFF8A>{FormatTime(frozenTime)}</color>"
                : ((rtr != null && rtr.ticker != null) ? FormatTime(rtr.ticker.GetTicker()) : "--:--.---");
            string pbStr = BestTimes.TryGetValue(i, out float pb) ? FormatTime(pb) : "--:--.---";
            string statusTag = "";
            if (showOvertimeBanner)
            {
                if (OvertimeLockReason.TryGetValue(i, out string reason))
                {
                    string col = reason == "FINISHED" ? "#7DFF8A" : (reason == "CRASHED" ? "#FF7070" : "#B8C4D8");
                    statusTag = $"  <color={col}>{reason}</color>";
                }
                else
                {
                    statusTag = "  <color=#FFE44D>FINAL</color>";
                }
            }
            _pbTexts[i].text = $"<size=72%><color=#D8E8FF>{pName}</color>{statusTag}</size>\n{liveStr}\n<color=#FFE44D>PB {pbStr}</color>";
        }
    }

    internal static void ReplaceMissingTranslationLabel(Component element, string label)
    {
        if (element == null) return;
        foreach (var tmp in element.GetComponentsInChildren<TMP_Text>(true))
        {
            if (tmp != null && tmp.text != null && tmp.text.Contains("Missing Translation"))
            {
                tmp.text = label;
            }
        }
    }

    private static void CleanupDeathCamera(SetupCar oldCar)
    {
        if (oldCar == null || oldCar.cc == null || oldCar.cc.damageDuge == null)
            return;

        DamageCharacterScript dmg = oldCar.cc.damageDuge;

        if (DmgLookAtField?.GetValue(dmg) is Behaviour lookAt && lookAt != null)
        {
            lookAt.enabled = false;
            lookAt.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(lookAt.gameObject);
        }

        if (DmgDeadTopField?.GetValue(dmg) is Behaviour deadTop && deadTop != null)
        {
            deadTop.enabled = false;
        }

        if (dmg.character != null && dmg.character.parent == null)
        {
            UnityEngine.Object.Destroy(dmg.character.gameObject);
        }
    }

    private static void ResetSingleGuide(CameraGuideScript guide, SetupCar car, Transform spawn, CarResetSnapshot snap, Vector3 oldPos, Quaternion rotDelta, Vector3 fwd, Quaternion lookRot)
    {
        if (guide == null) return;
        if (guide.ownRB != null)
        {
            guide.ownRB.velocity = Vector3.zero;
            guide.ownRB.angularVelocity = Vector3.zero;
            if (snap != null && snap.HasGuideRbPose)
            {
                if (!snap.GuideRbIsChildOfCar)
                {
                    Vector3 newPos = spawn.TransformPoint(snap.GuideRbLocalPos);
                    guide.ownRB.position = newPos;
                    guide.ownRB.transform.position = newPos;
                }
                Quaternion targetRot = spawn.rotation * snap.GuideRbLocalRot;
                guide.ownRB.rotation = targetRot;
                guide.ownRB.transform.rotation = targetRot;
            }
            else
            {
                if (!guide.ownRB.transform.IsChildOf(car.transform))
                {
                    Vector3 newPos = spawn.position + (rotDelta * (guide.ownRB.position - oldPos));
                    guide.ownRB.position = newPos;
                    guide.ownRB.transform.position = newPos;
                }
                guide.ownRB.rotation = lookRot;
                guide.ownRB.transform.rotation = lookRot;
            }
        }
        guide.transform.rotation = lookRot;
        guide.followingVelocity = false;
        guide.isSpawning = true;
        CgVelocityField?.SetValue(guide, Vector3.zero);
        CgLerpedDirField?.SetValue(guide, fwd);
        CgTempDirField?.SetValue(guide, fwd);
        CgDirGuiderField?.SetValue(guide, Vector3.zero);
        CgSpawnTickerField?.SetValue(guide, 0f);
        CgFollowingStateField?.SetValue(guide, false);
        CgBackwardsField?.SetValue(guide, false);
        CgDirLerperField?.SetValue(guide, 0.4f);
        CgPitchField?.SetValue(guide, fwd.y);
        CgPitchDeltaField?.SetValue(guide, 0f);
        CgPrevPitchField?.SetValue(guide, fwd.y);
        CgSmoothPitchField?.SetValue(guide, 0f);
        CgPrevForwardField?.SetValue(guide, fwd);
    }

    private static void ResetSingleFollower(CameraGuideFollower follower, Quaternion lookRot, bool isFlying)
    {
        if (follower == null) return;
        follower.SetFollowReverse(false);
        Vector3 eul = lookRot.eulerAngles;
        Vector3 eulerInertia = new(0f, eul.y, 0f);
        Vector3 eulerInertia2 = new(eul.x, 0f, 0f);
        follower.transform.eulerAngles = eulerInertia + eulerInertia2;

        float upMult = CfUpMultField != null ? (float)CfUpMultField.GetValue(follower) : 1.5f;
        CfInertiaField?.SetValue(follower, lookRot);
        CfInertia2Field?.SetValue(follower, lookRot);
        CfEulerInertiaField?.SetValue(follower, eulerInertia);
        CfEulerInertia2Field?.SetValue(follower, eulerInertia2);
        CfRotationField?.SetValue(follower, lookRot);
        CfSideField?.SetValue(follower, 0f);
        CfUpField?.SetValue(follower, upMult);
        CfRollCrashLerpField?.SetValue(follower, 1f);
        CfFluidSideSignField?.SetValue(follower, 1f);
        CfGoToUpField?.SetValue(follower, 0f);
        CfSmoothVelUpField?.SetValue(follower, 0f);
        CfFlyingBackField?.SetValue(follower, isFlying ? 1f : 0f);
        CfFollowInverseField?.SetValue(follower, false);

        if (follower.mainCameraPosition != null && CfBaseMainCamPosField != null)
        {
            Vector3 basePos = (Vector3)CfBaseMainCamPosField.GetValue(follower);
            follower.mainCameraPosition.localPosition = basePos;
        }
    }

    private static void ResetCameraInstant(SetupCar car, Transform spawn, CarResetSnapshot snap, Vector3 oldPos, Quaternion rotDelta, bool noStarts)
    {
        if (car == null) return;
        Vector3 fwd = spawn.forward;
        Vector3 up = spawn.up;
        Quaternion lookRot = Quaternion.LookRotation(fwd, up);

        if (car.cc != null && car.cc.cameraManager != null)
        {
            var cm = car.cc.cameraManager;
            cm.lookingBack = false;
            int targetCam = snap != null ? snap.SpawnCameraState : 0;
            bool targetFp = snap != null && snap.SpawnIsFirstPerson;
            cm.cameraBeforeParaglider = targetCam;
            if (cm.currentCameraState != targetCam || cm.isFirstPerson != targetFp)
            {
                cm.SetCameraActive(targetCam, rememberChangeForReset: false, showMessage: false);
                cm.isFirstPerson = targetFp;
            }
        }

        CameraGuideFollower primaryFollower = snap?.Follower ?? car.cc?.cameraManager?.follower;
        CameraGuideScript primaryGuide = snap?.Guide ?? primaryFollower?.guide;

        int guidesReset = 0;
        if (primaryGuide != null)
        {
            ResetSingleGuide(primaryGuide, car, spawn, snap, oldPos, rotDelta, fwd, lookRot);
            guidesReset++;
        }
        var childGuides = car.GetComponentsInChildren<CameraGuideScript>(true);
        for (int g = 0; g < childGuides.Length; g++)
        {
            if (childGuides[g] == null || childGuides[g] == primaryGuide) continue;
            ResetSingleGuide(childGuides[g], car, spawn, null, oldPos, rotDelta, fwd, lookRot);
            guidesReset++;
        }

        int followersReset = 0;
        if (primaryFollower != null)
        {
            ResetSingleFollower(primaryFollower, lookRot, noStarts);
            followersReset++;
        }
        var childFollowers = car.GetComponentsInChildren<CameraGuideFollower>(true);
        for (int f = 0; f < childFollowers.Length; f++)
        {
            if (childFollowers[f] == null || childFollowers[f] == primaryFollower) continue;
            ResetSingleFollower(childFollowers[f], lookRot, noStarts);
            followersReset++;
        }

        if (car.theCamera != null && PlayerManager.Instance?.instellingen?.Settings != null)
        {
            var settings = PlayerManager.Instance.instellingen.Settings;
            car.theCamera.fieldOfView = noStarts ? settings.fov_slow_flying : settings.fov_slow;
        }

        if (!_loggedCameraResetDiag)
        {
            _loggedCameraResetDiag = true;
            bool guideIsChild = primaryGuide != null && primaryGuide.transform.IsChildOf(car.transform);
            bool followerIsChild = primaryFollower != null && primaryFollower.transform.IsChildOf(car.transform);
            Log.LogInfo($"[Phase 12] Camera reset diag: guides={guidesReset} (child={guideIsChild}), followers={followersReset} (child={followerIsChild}), guideRbChild={snap?.GuideRbIsChildOfCar ?? false}");
        }
    }

    private static void ReviveWheelIfDead(DamageWheel dw)
    {
        if (dw == null) return;
        if (dw.GetDead())
        {
            dw.Revive();
            if (dw.windTrail != null)
            {
                dw.windTrail.Clear();
                dw.windTrail.gameObject.SetActive(true);
            }
        }
        else if (dw.windTrail != null)
        {
            dw.windTrail.Clear();
        }
        if (dw.theActualWheel != null)
            dw.theActualWheel.Kill();
        if (dw.animateWheel != null)
            AwRpsField?.SetValue(dw.animateWheel, 0f);
    }

    private static void ResetDamageCarState(DamageCarScript dc, Vector3 spawnPos)
    {
        if (dc == null) return;
        DcPrevVelField?.SetValue(dc, Vector3.zero);
        DcPrevPosField?.SetValue(dc, spawnPos);
        DcStartFixedVelField?.SetValue(dc, Vector3.zero);
        DcEndFixedVelField?.SetValue(dc, Vector3.zero);
        DcFixedDeltaVelField?.SetValue(dc, Vector3.zero);
        DcVelBeforeColField?.SetValue(dc, Vector3.zero);
        DcAfterColTimerField?.SetValue(dc, 20);
        DcWeJustColField?.SetValue(dc, false);
        DcOnColEnterField?.SetValue(dc, null);
        DcColWithRbField?.SetValue(dc, false);
        DcOneWheelKilledField?.SetValue(dc, false);
        DcFixedIterField?.SetValue(dc, 0);
        DcFixedYieldIterField?.SetValue(dc, 0);
        (DcStartPosListField?.GetValue(dc) as List<Vector3>)?.Clear();
        (DcStartVelListField?.GetValue(dc) as List<Vector3>)?.Clear();
        (DcEndPosListField?.GetValue(dc) as List<Vector3>)?.Clear();
        (DcEndVelListField?.GetValue(dc) as List<Vector3>)?.Clear();
        (DcPrevPosListField?.GetValue(dc) as List<Vector3>)?.Clear();
    }

    internal static void RespawnSinglePlayer(GameMaster master, int i)
    {
        if (master == null || i < 0 || i >= master.carSetups.Count || i >= master.PlayersReady.Count)
            return;

        if (master.IsRestartDebounce("TimeAttackRespawn") || master.GetRoundEnded() || EndingRoundNow || OvertimeActive)
            return;

        float now = Time.unscaledTime;
        if (LastRespawnTime.TryGetValue(i, out float last) && (now - last) < RespawnCooldown)
            return;
        float _respawnStartRealtime = Time.realtimeSinceStartup;
        LastRespawnTime[i] = now;
        LoggedDeathForCurrentLife.Remove(i);
        CurrentRunFrozenTime.Remove(i);

        PlayerManager manager = master.manager != null ? master.manager : PlayerManager.Instance;
        Spawns spawns = GmSpawnsField?.GetValue(master) as Spawns;
        SetupCar prefab = master.soapboxPrefab;
        bool noStarts = GmNoStartsField != null && (bool)GmNoStartsField.GetValue(master);

        if (manager == null || spawns == null || prefab == null)
            return;

        Transform spawn;
        Rect rect;
        int count = manager.amountOfPlayers;
        if (count == 2)
        {
            spawn = spawns.spawns2P[i];
            rect = manager.instellingen.Settings.splitscreen_twoplayerlayout_vertical
                ? manager.rects2P_vertical[i]
                : manager.rects2P[i];
        }
        else if (count == 3)
        {
            spawn = spawns.spawns3P[i];
            rect = manager.rects3P[i];
        }
        else
        {
            spawn = spawns.spawns4P[i];
            rect = manager.rects4P[i];
        }

        SetupCar oldCar = master.carSetups[i];
        ReadyToReset oldRtr = master.PlayersReady[i];
        bool isDead = oldCar == null || oldCar.cc == null || oldCar.cc.GetDead();
        bool isFinished = oldRtr == null
            || (RtrFinishedField != null && (bool)RtrFinishedField.GetValue(oldRtr))
            || (RtrActuallyFinishedField != null && (bool)RtrActuallyFinishedField.GetValue(oldRtr));

        // FAST PATH: Zero-alloc in-place teleport reset when alive & unfinished (no Destroy/Instantiate!)
        if (!isDead && !isFinished && oldCar != null && oldRtr != null)
        {
            Vector3 oldPos = oldCar.transform.position;
            Quaternion oldRot = oldCar.transform.rotation;
            Quaternion rotDelta = spawn.rotation * Quaternion.Inverse(oldRot);

            Rigidbody rb = oldCar.cc.GetRB();
            if (rb != null)
            {
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.position = spawn.position;
                rb.rotation = spawn.rotation;
            }
            oldCar.transform.SetPositionAndRotation(spawn.position, spawn.rotation);

            // Snap every fakeRagdoll limb Rigidbody into the exact upright seat pose with zero velocity
            CarSnapshots.TryGetValue(oldCar, out CarResetSnapshot snap);
            if (snap != null && snap.RagdollLimbs.Count > 0)
            {
                for (int r = 0; r < snap.RagdollLimbs.Count; r++)
                {
                    LimbPose pose = snap.RagdollLimbs[r];
                    if (pose.Rb == null) continue;
                    Vector3 targetPos = spawn.TransformPoint(pose.LocalPos);
                    Quaternion targetRot = spawn.rotation * pose.LocalRot;
                    pose.Rb.position = targetPos;
                    pose.Rb.rotation = targetRot;
                    pose.Rb.transform.SetPositionAndRotation(targetPos, targetRot);
                    pose.Rb.velocity = Vector3.zero;
                    pose.Rb.angularVelocity = Vector3.zero;
                }
            }
            else if (oldCar.fakeRagdoll != null)
            {
                var limbs = oldCar.fakeRagdoll.GetComponentsInChildren<Rigidbody>(true);
                for (int r = 0; r < limbs.Length; r++)
                {
                    Rigidbody limb = limbs[r];
                    if (limb == null || limb == rb) continue;
                    Vector3 rel = limb.position - oldPos;
                    Vector3 targetPos = spawn.position + (rotDelta * rel);
                    Quaternion targetRot = rotDelta * limb.rotation;
                    limb.position = targetPos;
                    limb.rotation = targetRot;
                    limb.transform.SetPositionAndRotation(targetPos, targetRot);
                    limb.velocity = Vector3.zero;
                    limb.angularVelocity = Vector3.zero;
                }
            }

            // Revive any broken wheels, clear wheel spin/trails, and reset DamageCarScript velocity history
            ReviveWheelIfDead(oldCar.damageRF);
            ReviveWheelIfDead(oldCar.damageLF);
            ReviveWheelIfDead(oldCar.damageRR);
            ReviveWheelIfDead(oldCar.damageLR);
            ResetDamageCarState(oldCar.damageCarScript, spawn.position);

            // Reset New_ControlCar state (monorail, inverted controls, steering limit, booster/slow/fan/fly, velocity cache, paraglider/state)
            oldCar.cc.RemoveMonorailJoint();
            oldCar.cc.invertSteering = false;
            oldCar.cc.invertBraking = false;
            oldCar.cc.SetSteerLimit(1f, doMessage: false);
            oldCar.cc.lerpedSteering = 0f;
            oldCar.cc.hornTicker = 0f;
            oldCar.cc.isHorning = false;
            CcLocalVelField?.SetValue(oldCar.cc, Vector3.zero);
            CcLocalAngVelField?.SetValue(oldCar.cc, Vector3.zero);
            CcPrevLocalVelField?.SetValue(oldCar.cc, Vector3.zero);
            CcOnMonorailField?.SetValue(oldCar.cc, false);

            if (oldCar.cc.boosterPointer != null)
            {
                var bp = oldCar.cc.boosterPointer;
                bp.isBoosting = false;
                bp.isSlowing = false;
                bp.isBoosting_any = false;
                bp.isFanning = false;
                bp.isFeathering = false;
                bp.isBoosting_Omni = false;
                bp.isFlying = false;
                if (bp.fanTrails != null)
                {
                    for (int t = 0; t < bp.fanTrails.Count; t++)
                        bp.fanTrails[t]?.Clear();
                }
            }

            // Clear any stray trails on the car (boosters, wind, paraglider, fans) so nothing streaks across the map
            var trails = oldCar.GetComponentsInChildren<TrailRenderer>(true);
            for (int t = 0; t < trails.Length; t++)
                trails[t]?.Clear();

            if (oldCar.cc.paraglider != null)
            {
                PgCanBreakField?.SetValue(oldCar.cc.paraglider, false);
                if (oldCar.cc.paraglider.trail1 != null) oldCar.cc.paraglider.trail1.Clear();
                if (oldCar.cc.paraglider.trail2 != null) oldCar.cc.paraglider.trail2.Clear();
            }
            oldCar.cc.SetZeepkistState(noStarts ? (byte)3 : (byte)0, "SplitScreenTimeAttack", playSound: false);

            // Full subsystem cleanup: Fans, stray FixedJoints, DamageCarScript coroutines, wheels, steering,
            // AntiRoll, RotateDragOnBrake, Slipstream/MaxSpeed, skidmarks, particles, grind sparks, FastIsZoom.
            CachedCarColliders.TryGetValue(i, out var myCols);
            StabilityModule.ResetCarSubsystems(oldCar, myCols, noStarts);

            ResetCameraInstant(oldCar, spawn, snap, oldPos, rotDelta, noStarts);
            Physics.SyncTransforms();

            if (RtrAllTriggersField?.GetValue(oldRtr) is List<GameObject> triggers)
                triggers.Clear();
            oldRtr.ready = false;
            oldRtr.hasStarted = false;
            RtrPrevRacepointsField?.SetValue(oldRtr, -1);
            RtrTimeOutTickerField?.SetValue(oldRtr, 0f);
            RtrArmTimeOutField?.SetValue(oldRtr, false);
            RtrAllowTimeOutField?.SetValue(oldRtr, true);
            RtrExternalKilledField?.SetValue(oldRtr, false);
            RtrKilledByKillBlockField?.SetValue(oldRtr, false);
            RtrInvertMsgTickerField?.SetValue(oldRtr, 0f);
            RtrInvertSteerStrField?.SetValue(oldRtr, "");
            RtrInvertArmsStrField?.SetValue(oldRtr, "");
            if (RtrSplitCoroutineField?.GetValue(oldRtr) is Coroutine splitCo)
            {
                oldRtr.StopCoroutine(splitCo);
                RtrSplitCoroutineField.SetValue(oldRtr, null);
            }
            if (RtrSteeringCoroutineField?.GetValue(oldRtr) is Coroutine steerCo)
            {
                oldRtr.StopCoroutine(steerCo);
                RtrSteeringCoroutineField.SetValue(oldRtr, null);
            }

            if (i < master.playerResults.Count)
            {
                master.playerResults[i].racepoints = 0;
                master.playerResults[i].SetTime(0f);
                master.playerResults[i].split_times.Clear();
            }

            oldRtr.GetRidOfTimeOutTicker();
            if (oldRtr.ticker != null)
            {
                oldRtr.ticker.what_ticker = 0f;
                oldRtr.ticker.what_tick = true;
            }

            PlayerScreenPointer fastScreen = master.PlayerScreensUI.GetScreen(i);
            if (fastScreen != null)
            {
                if (fastScreen.CPpanel != null) fastScreen.CPpanel.enabled = true;
                if (fastScreen.CPimage != null) fastScreen.CPimage.enabled = true;
                fastScreen.timeoutTimer.rectTransform.gameObject.SetActive(false);
                fastScreen.timeoutText.rectTransform.gameObject.SetActive(false);
                fastScreen.splitTimePanel.gameObject.SetActive(false);
                fastScreen.invertSteerMessagePanel.gameObject.SetActive(false);
                fastScreen.inverseSteeringIcon?.gameObject.SetActive(false);
                fastScreen.inverseBrakingIcon?.gameObject.SetActive(false);
                if (fastScreen.steeringLimitText != null) fastScreen.steeringLimitText.text = "";
                fastScreen.invertSteeringMessage.text = "";
                fastScreen.velocity.text = "";
                fastScreen.resultCheckpoints.text = "";
                fastScreen.resultTime.text = "";
                fastScreen.resultPressAnythingToContinue.text = "";
                fastScreen.resultPosition.text = "";
            }

            double fastMs = (Time.realtimeSinceStartup - _respawnStartRealtime) * 1000.0;
            ProfilerModule.RecordRespawnMs(fastMs);
            Log.LogInfo($"[Phase 12] INSTANT reset player {i + 1} in {fastMs:F2}ms (zero-alloc)");
            return;
        }

        // FULL PATH: car is dead/crashed or finished — destroy death camera & respawn fresh soapbox
        if (oldCar != null)
        {
            CleanupDeathCamera(oldCar);
            if (oldCar.fakeRagdoll != null)
                UnityEngine.Object.Destroy(oldCar.fakeRagdoll.gameObject);
            oldCar.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(oldCar.gameObject);
        }

        SetupCar newCar = UnityEngine.Object.Instantiate(prefab);
        newCar.transform.position = spawn.position;
        newCar.transform.rotation = spawn.rotation;
        newCar.DoCarSetup(i + 1, rect);

        ReadyToReset newReady = newCar.GetComponent<ReadyToReset>();
        PlayerScreenPointer screen = master.PlayerScreensUI.GetScreen(i);
        master.PlayersReady[i] = newReady;
        newReady.GiveMaster(master, i);
        newReady.screenPointer = screen;
        newReady.WakeScreenPointer();
        master.carSetups[i] = newCar;

        CachedCarColliders[i] = CollectCarColliders(newCar);
        RegisterCarSnapshot(newCar);

        if (i < master.playerResults.Count)
        {
            master.playerResults[i].racepoints = 0;
            master.playerResults[i].SetTime(0f);
            master.playerResults[i].split_times.Clear();
        }

        if (manager.instellingen.Settings.splitscreen_disableCollisions)
        {
            ApplyIgnoreCollisionsForPlayer(master, i);
        }

        if (screen != null)
        {
            screen.timeoutTimer.rectTransform.gameObject.SetActive(false);
            screen.timeoutText.rectTransform.gameObject.SetActive(false);
            screen.splitTimePanel.gameObject.SetActive(false);
            screen.velocity.text = "";
            screen.elapsedTime.text = "";
            screen.resultCheckpoints.text = "";
            screen.resultTime.text = "";
            screen.resultPressAnythingToContinue.text = "";
            screen.resultPosition.text = "";
        }

        newReady.ticker.what_tick = true;
        newCar.cc.GetRB().isKinematic = false;
        if (noStarts)
        {
            newCar.cc.SetZeepkistState(3, "SplitScreenTimeAttack");
        }

        ProfilerModule.RecordRespawnMs((Time.realtimeSinceStartup - _respawnStartRealtime) * 1000.0);
        Log.LogInfo($"[Phase 10b] Respawned player {i + 1} in {(Time.realtimeSinceStartup - _respawnStartRealtime) * 1000.0:F2}ms");
    }

    private static List<Collider> CollectCarColliders(SetupCar car)
    {
        var list = new List<Collider>();
        if (car == null) return list;
        list.AddRange(car.GetComponentsInChildren<Collider>(true));
        if (car.fakeRagdoll != null)
            list.AddRange(car.fakeRagdoll.gameObject.GetComponentsInChildren<Collider>(true));
        return list;
    }

    private static void ApplyIgnoreCollisionsForPlayer(GameMaster master, int playerIndex)
    {
        if (!CachedCarColliders.TryGetValue(playerIndex, out var mine) || mine == null)
            return;

        for (int j = 0; j < master.carSetups.Count; j++)
        {
            if (j == playerIndex) continue;
            if (!CachedCarColliders.TryGetValue(j, out var theirs) || theirs == null)
            {
                theirs = CollectCarColliders(master.carSetups[j]);
                CachedCarColliders[j] = theirs;
            }
            for (int a = 0; a < mine.Count; a++)
            {
                if (mine[a] == null) continue;
                for (int b = 0; b < theirs.Count; b++)
                {
                    if (theirs[b] == null) continue;
                    Physics.IgnoreCollision(mine[a], theirs[b], true);
                }
            }
        }
    }
}

[HarmonyPatch(typeof(SettingsUI), "GenerateGeneralCategory")]
internal static class Patch_SettingsUI_General
{
    private static void Postfix(SettingsUI __instance)
    {
        Plugin.SettingsHeaderMethod?.Invoke(__instance, new object[] { "TimeAttackHeader" });
        if (Plugin.SettingsItemRectsField?.GetValue(__instance) is List<RectTransform> rects && rects.Count > 0)
        {
            Plugin.ReplaceMissingTranslationLabel(rects[rects.Count - 1], "Time Attack");
        }

        var toggle = Plugin.SettingsToggleMethod?.Invoke(__instance, new object[] { "TimeAttackMode", Plugin.TimeAttackEnabled.Value }) as ToggleSettingElement;
        if (toggle != null)
        {
            Plugin.ReplaceMissingTranslationLabel(toggle, "Time Attack Mode");
            toggle.OnValueChanged = (UnityAction<bool>)Delegate.Combine(toggle.OnValueChanged, (UnityAction<bool>)((bool val) =>
            {
                Plugin.TimeAttackEnabled.Value = val;
                Plugin.Log.LogInfo($"[Phase 8] SettingsUI toggled Time Attack: {val}");
            }));
        }

        var duration = Plugin.SettingsStringMethod?.Invoke(
            __instance,
            new object[] { "RoundDurationSec", Mathf.RoundToInt(Plugin.RoundDurationSeconds.Value).ToString(), "180", TMP_InputField.ContentType.IntegerNumber }
        ) as StringSettingElement;
        if (duration != null)
        {
            Plugin.ReplaceMissingTranslationLabel(duration, "Round Duration (sec)");
            duration.OnIntValueChanged = (UnityAction<int>)Delegate.Combine(duration.OnIntValueChanged, (UnityAction<int>)((int val) =>
            {
                int clamped = Mathf.Clamp(val, 30, 1800);
                Plugin.RoundDurationSeconds.Value = clamped;
                if (clamped != val)
                    duration.SetValue(clamped.ToString());
                Plugin.Log.LogInfo($"[Phase 12] SettingsUI set Round Duration: {clamped}s");
            }));
        }

        var perfToggle = Plugin.SettingsToggleMethod?.Invoke(__instance, new object[] { "PerfOptimizations", Plugin.PerformanceEnabled.Value }) as ToggleSettingElement;
        if (perfToggle != null)
        {
            Plugin.ReplaceMissingTranslationLabel(perfToggle, "Split-Screen Optimizations");
            perfToggle.OnValueChanged = (UnityAction<bool>)Delegate.Combine(perfToggle.OnValueChanged, (UnityAction<bool>)((bool val) =>
            {
                Plugin.PerformanceEnabled.Value = val;
                if (!val) AdaptiveQualityModule.Restore();
            }));
        }

        var adaptiveToggle = Plugin.SettingsToggleMethod?.Invoke(__instance, new object[] { "AdaptiveQuality", Plugin.AdaptiveQualityEnabled.Value }) as ToggleSettingElement;
        if (adaptiveToggle != null)
        {
            Plugin.ReplaceMissingTranslationLabel(adaptiveToggle, "Adaptive FPS Governor");
            adaptiveToggle.OnValueChanged = (UnityAction<bool>)Delegate.Combine(adaptiveToggle.OnValueChanged, (UnityAction<bool>)((bool val) =>
            {
                Plugin.AdaptiveQualityEnabled.Value = val;
                if (!val) AdaptiveQualityModule.Restore();
            }));
        }

        // Critical: re-run Zeepkist's own ItemRects anchor/scroll layout!
        Plugin.SettingsRedrawMethod?.Invoke(__instance, null);
    }
}

[HarmonyPatch(typeof(GameMaster), "SpawnPlayers")]
internal static class Patch_SpawnPlayers
{
    private static void Postfix(GameMaster __instance)
    {
        Plugin.StartNewRound(__instance);
    }
}

[HarmonyPatch(typeof(GameMaster), "RestartLevel")]
internal static class Patch_GameMaster_RestartLevel
{
    private static void Prefix(GameMaster __instance)
    {
        if (__instance != null && !__instance.restartDebouce && !__instance.loadNewLevel)
            Plugin.ClearRoundState("level restart");
    }
}

[HarmonyPatch(typeof(PauseMenuUI), "OnQuit")]
internal static class Patch_PauseMenuUI_OnQuit
{
    private static void Prefix()
    {
        Plugin.QuittingNow = true;
        Plugin.ClearRoundState("pause menu quit");
        Plugin.QuittingNow = true;
    }
}

[HarmonyPatch(typeof(GameMaster), "Update")]
internal static class Patch_GameMaster_Update
{
    private static void Postfix(GameMaster __instance)
    {
        if (!Plugin.IsSplitScreenTimeAttack())
            return;

        Plugin.TickRoundAndResets(__instance);
    }
}

[HarmonyPatch(typeof(GameMaster), "HasSomeoneFinished")]
internal static class Patch_HasSomeoneFinished
{
    private static bool Prefix(ref bool __result)
    {
        if (!Plugin.IsSplitScreenTimeAttack())
            return true;

        __result = false;
        return false;
    }
}

[HarmonyPatch(typeof(GameMaster), "isEveryoneReadyToReset")]
internal static class Patch_IsEveryoneReadyToReset
{
    private static bool Prefix(ref bool __result)
    {
        if (!Plugin.IsSplitScreenTimeAttack())
            return true;

        __result = Plugin.EndingRoundNow;
        return false;
    }
}

[HarmonyPatch(typeof(BlockTriggerFinishOrCheckpoint), "TriggerNewPerson")]
internal static class Patch_TriggerNewPerson
{
    private static void Postfix(BlockTriggerFinishOrCheckpoint __instance)
    {
        if (!Plugin.IsSplitScreenTimeAttack())
            return;

        __instance.peopleWhoTriggeredThis?.Clear();
    }
}

[HarmonyPatch(typeof(ReadyToReset), "SetLocalResults")]
internal static class Patch_SetLocalResults
{
    private static void Postfix(ReadyToReset __instance, float time)
    {
        if (!Plugin.IsSplitScreenTimeAttack())
            return;

        int idx = Plugin.GetIndex(__instance);
        Plugin.RecordPlayerFinish(idx, time);
    }
}

[HarmonyPatch(typeof(GameMaster), "GetResults2")]
internal static class Patch_GameMaster_GetResults2
{
    private static bool Prefix(GameMaster __instance)
    {
        if (!Plugin.IsSplitScreenTimeAttack())
            return true;

        // Prevent double-execution (DoSplitScreenLogic unconditionally adds championship points!)
        if (Plugin.ResultsAlreadyFinalized)
            return false;
        Plugin.ResultsAlreadyFinalized = true;

        // Guarantee the scoreboard ALWAYS displays each player's exact PB (matched by playerNum)
        // AND racepoints = master.racePoints (required by DefaultRaceComparer & OpenResultScreen WinLastGame).
        Plugin.ApplyBestTimesToResults(__instance, "GetResults2");
        return true;
    }
}

[HarmonyPatch(typeof(ReadyToReset), "Update")]
internal static class Patch_ReadyToReset_Update
{
    private static bool Prefix(ReadyToReset __instance)
    {
        if (!Plugin.IsSplitScreenTimeAttack())
            return true;

        GameMaster master = Plugin.GetMaster(__instance);
        if (master == null || master.IsRestartDebounce("READY TO RESET UPDATE"))
            return true;

        New_ControlCar cc = Plugin.GetCC(__instance);
        if (cc != null
            && cc.ResetAction != null
            && cc.ResetAction.buttonDown
            && !__instance.photomodeIsActiveSoDontKillManually
            && master.carSetups.Count > 1)
        {
            return false;
        }

        // During overtime, prevent locked-out players from respawning via vanilla ReadyToReset.
        int idx = Plugin.GetIndex(__instance);
        if (Plugin.OvertimeActive && Plugin.OvertimeLockedOut.Contains(idx))
        {
            return false;
        }

        return true;
    }
}
