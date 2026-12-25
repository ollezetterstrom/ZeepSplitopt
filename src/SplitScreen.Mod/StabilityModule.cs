using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace SplitScreenTimeAttack;

/// <summary>
/// Core stability, hidden-bug, and GC-leak fixes verified against Zeepkist v2025.02.18 source:
/// - New_CustomWheel.GetCurrentSurface() cached empty MaterialHolder (stops per-frame ScriptableObject leak!)
/// - Fan.stayingColliders tracking + cleanup on instant teleport respawn (prevents permanent invisible fan push!)
/// - BlockTriggerKillZeepkist.peopleWhoTriggeredThis clear (prevents red kill-block forcefields vanishing!)
/// - Full per-car subsystem reset on instant respawn (wheels, steering, AntiRoll, RotateDragOnBrake,
///   MaxSpeed, Slipstream, DamageCarScript coroutines, skidmarks, particles, grind sparks, stray FixedJoints, FastIsZoom).
/// - SpeedDisplay split-screen fix (uses PlayerNumber instead of hardcoded carSetups[0]).
/// </summary>
internal static class StabilityModule
{
    // --- Cached empty MaterialHolder for airborne wheels ---
    private static MaterialHolder _emptyMaterialHolder;

    internal static MaterialHolder GetEmptyMaterialHolder()
    {
        if (_emptyMaterialHolder == null)
        {
            _emptyMaterialHolder = ScriptableObject.CreateInstance<MaterialHolder>();
            _emptyMaterialHolder.hideFlags = HideFlags.HideAndDontSave;
        }
        return _emptyMaterialHolder;
    }

    // --- Active Fan tracking (zero FindObjectsOfType during respawn!) ---
    private static readonly List<Fan> ActiveFans = new();
    private static readonly FieldInfo FanStayingField = AccessTools.Field(typeof(Fan), "stayingColliders");

    internal static void RegisterFan(Fan fan)
    {
        if (fan != null && !ActiveFans.Contains(fan))
            ActiveFans.Add(fan);
    }

    internal static void UnregisterFan(Fan fan)
    {
        if (fan != null)
            ActiveFans.Remove(fan);
    }

    internal static void ClearFans() => ActiveFans.Clear();

    internal static void DetachCarFromFans(List<Collider> carColliders)
    {
        if (carColliders == null || carColliders.Count == 0 || FanStayingField == null)
            return;

        for (int f = ActiveFans.Count - 1; f >= 0; f--)
        {
            Fan fan = ActiveFans[f];
            if (fan == null)
            {
                ActiveFans.RemoveAt(f);
                continue;
            }
            if (FanStayingField.GetValue(fan) is List<Collider> staying && staying.Count > 0)
            {
                for (int c = 0; c < carColliders.Count; c++)
                {
                    Collider col = carColliders[c];
                    if (col != null)
                        staying.Remove(col);
                }
            }
        }
    }

    // --- Cached reflection for per-car subsystem resets ---
    private static readonly FieldInfo WPrevHitField = AccessTools.Field(typeof(New_CustomWheel), "previousHitPosition");
    private static readonly FieldInfo WCurHitField = AccessTools.Field(typeof(New_CustomWheel), "currentHitPosition");
    private static readonly FieldInfo WDepField = AccessTools.Field(typeof(New_CustomWheel), "depression");
    private static readonly FieldInfo WAnimDepField = AccessTools.Field(typeof(New_CustomWheel), "animationDepression");
    private static readonly FieldInfo WDeltaField = AccessTools.Field(typeof(New_CustomWheel), "delta");
    private static readonly FieldInfo WGroundedField = AccessTools.Field(typeof(New_CustomWheel), "isGrounded");
    private static readonly FieldInfo WFakeGroundedField = AccessTools.Field(typeof(New_CustomWheel), "fakeIsGrounded");
    private static readonly FieldInfo WSlippingField = AccessTools.Field(typeof(New_CustomWheel), "isSlipping");
    private static readonly FieldInfo WHandbrakedField = AccessTools.Field(typeof(New_CustomWheel), "isHandbraked");
    private static readonly FieldInfo WGroundMovField = AccessTools.Field(typeof(New_CustomWheel), "groundMovement");
    private static readonly FieldInfo WUpdateGroundMovField = AccessTools.Field(typeof(New_CustomWheel), "updateGroundMovement");
    private static readonly FieldInfo WLocalVelField = AccessTools.Field(typeof(New_CustomWheel), "localVelocity");
    private static readonly FieldInfo WOldLocalVelField = AccessTools.Field(typeof(New_CustomWheel), "oldLocalVelocity");
    private static readonly FieldInfo WFrictionXField = AccessTools.Field(typeof(New_CustomWheel), "frictionX");
    private static readonly FieldInfo WFrictionZField = AccessTools.Field(typeof(New_CustomWheel), "frictionZ");
    private static readonly FieldInfo WDriveForceZField = AccessTools.Field(typeof(New_CustomWheel), "driveForceZ");
    private static readonly FieldInfo WSurfaceInfoField = AccessTools.Field(typeof(New_CustomWheel), "currentSurfaceInfo");
    private static readonly FieldInfo WOffroadSoftField = AccessTools.Field(typeof(New_CustomWheel), "offroadSwitchSoftener");
    private static readonly FieldInfo WPrevStateField = AccessTools.Field(typeof(New_CustomWheel), "previousZeepkistState");
    private static readonly FieldInfo WTotalAngVMultField = AccessTools.Field(typeof(New_CustomWheel), "totalAngularVmultiplier");
    private static readonly FieldInfo WLoopFixField = AccessTools.Field(typeof(New_CustomWheel), "applyLoopFixMultiplier");
    private static readonly FieldInfo WLoopFixLagField = AccessTools.Field(typeof(New_CustomWheel), "applyLoopFixMultiplierLagging");
    private static readonly MethodInfo WGetCurSuspLenMethod = AccessTools.Method(typeof(New_CustomWheel), "GetCurrentSuspensionLength");

    private static readonly FieldInfo SmCurInputField = AccessTools.Field(typeof(New_SteeringModule), "currentInput");
    private static readonly FieldInfo SmRealTurnField = AccessTools.Field(typeof(New_SteeringModule), "realTurn");

    private static readonly FieldInfo ArDefaultMaxAngVelField = AccessTools.Field(typeof(AntiRoll), "defaultMaxAngularVelocity");
    private static readonly FieldInfo ArCatchForceDownField = AccessTools.Field(typeof(AntiRoll), "catchForceDownEnabled");
    private static readonly FieldInfo ArPrimedField = AccessTools.Field(typeof(AntiRoll), "primed");
    private static readonly FieldInfo ArAngleCatchDebounceField = AccessTools.Field(typeof(AntiRoll), "angleCatchDebounce");
    private static readonly FieldInfo ArAngleCatchHitField = AccessTools.Field(typeof(AntiRoll), "angleCatchRaycastHit");
    private static readonly FieldInfo ArDoingCatchField = AccessTools.Field(typeof(AntiRoll), "doingCatchRightNow");
    private static readonly FieldInfo ArOverrideAngVelField = AccessTools.Field(typeof(AntiRoll), "overrideAngularVelocity");
    private static readonly FieldInfo ArPrevRollField = AccessTools.Field(typeof(AntiRoll), "previousRoll");
    private static readonly FieldInfo ArIsTickingField = AccessTools.Field(typeof(AntiRoll), "isTicking");
    private static readonly FieldInfo ArTickerField = AccessTools.Field(typeof(AntiRoll), "ticker");

    private static readonly FieldInfo RdOverrideField = AccessTools.Field(typeof(RotateDragOnBrake), "isOverride");
    private static readonly FieldInfo SsDefaultMaxSpeedField = AccessTools.Field(typeof(Slipstream), "defaultMaxSpeed");
    private static readonly FieldInfo SsMaxSpeedScriptField = AccessTools.Field(typeof(Slipstream), "maxSpeedScript");
    private static readonly MethodInfo SsDisableMethod = AccessTools.Method(typeof(Slipstream), "DisableSlipstream");

    private static readonly MethodInfo SkidDisableDebounceMethod = AccessTools.Method(typeof(New_Skidmarks), "DisableSkidDebounce");
    private static readonly MethodInfo PhStopSlippingMethod = AccessTools.Method(typeof(ParticleHandler), "StopSlipping");
    private static readonly MethodInfo PhNewSurfaceMethod = AccessTools.Method(typeof(ParticleHandler), "NewSurface");
    private static readonly FieldInfo PhPrevSlippingField = AccessTools.Field(typeof(ParticleHandler), "previousSlipping");
    private static readonly FieldInfo PhPrevGroundedField = AccessTools.Field(typeof(ParticleHandler), "previousGrounded");
    private static readonly FieldInfo PhPrevSurfIdField = AccessTools.Field(typeof(ParticleHandler), "previousSurfaceID");

    private static readonly FieldInfo CcPrevHeldField = AccessTools.Field(typeof(New_ControlCar), "previousHeld");
    private static readonly FieldInfo CcMonorailColField = AccessTools.Field(typeof(New_ControlCar), "currentMonorailCollider");
    private static readonly FieldInfo CcLocalGForceField = AccessTools.Field(typeof(New_ControlCar), "localGForce");
    private static readonly FieldInfo CcVisibleHornField = AccessTools.Field(typeof(New_ControlCar), "visibleHorn");

    private static readonly FieldInfo DcCollisionJustHadField = AccessTools.Field(typeof(DamageCarScript), "collisionWeJustHad");
    private static readonly FieldInfo FizDoAbberationField = AccessTools.Field(typeof(FastIsZoom), "doAbberation");
    private static readonly FieldInfo FizPrivAbberationField = AccessTools.Field(typeof(FastIsZoom), "privateAbberation");
    private static readonly FieldInfo WheelSurfaceInfoField = AccessTools.Field(typeof(New_CustomWheel), "currentSurfaceInfo");

    internal static void ResetCarSubsystems(SetupCar car, List<Collider> carColliders, bool noStarts)
    {
        if (car == null || car.cc == null) return;
        New_ControlCar cc = car.cc;
        Rigidbody rb = cc.GetRB();

        // 1. Detach from any active Fan.stayingColliders (teleport does NOT trigger OnTriggerExit!)
        DetachCarFromFans(carColliders);

        // 2. Remove any stray FixedJoints attached to the car by cacti or tumbleweeds
        if (rb != null)
        {
            var joints = rb.GetComponents<FixedJoint>();
            for (int i = 0; i < joints.Length; i++)
            {
                if (joints[i] != null)
                    UnityEngine.Object.Destroy(joints[i]);
            }
        }

        // 3. Stop in-flight DamageCarScript coroutines & clear collisionWeJustHad
        if (car.damageCarScript != null)
        {
            car.damageCarScript.StopAllCoroutines();
            DcCollisionJustHadField?.SetValue(car.damageCarScript, null);
        }

        // 4. ControlCar extra fields + inertia tensor
        cc.SetInertiaTensorGood();
        CcPrevHeldField?.SetValue(cc, (byte)0);
        CcMonorailColField?.SetValue(cc, null);
        CcLocalGForceField?.SetValue(cc, Vector2.zero);
        if (CcVisibleHornField?.GetValue(cc) is GameObject hornObj && hornObj != null)
            hornObj.SetActive(false);

        // 5. Steering modules
        ResetSteeringModule(car.steeringModuleLeft);
        ResetSteeringModule(car.steeringModuleRight);

        // 6. Custom wheels (prevents false TireImpact sound & suspension spike on spawn!)
        if (cc.customWheels != null)
        {
            for (int i = 0; i < cc.customWheels.Count; i++)
                ResetCustomWheel(cc.customWheels[i]);
        }

        // 7. AntiRoll (stop lingering ClampSuspension / ResetAfterCatch coroutines!)
        var antiRoll = car.GetComponentInChildren<AntiRoll>(true);
        if (antiRoll != null)
        {
            antiRoll.StopAllCoroutines();
            antiRoll.clampSuspension = false;
            antiRoll.armUpUpVector = Vector3.up;
            ArCatchForceDownField?.SetValue(antiRoll, false);
            ArPrimedField?.SetValue(antiRoll, false);
            ArAngleCatchDebounceField?.SetValue(antiRoll, false);
            ArAngleCatchHitField?.SetValue(antiRoll, false);
            ArDoingCatchField?.SetValue(antiRoll, false);
            ArOverrideAngVelField?.SetValue(antiRoll, false);
            ArPrevRollField?.SetValue(antiRoll, 0f);
            ArIsTickingField?.SetValue(antiRoll, false);
            ArTickerField?.SetValue(antiRoll, 0f);
            if (rb != null && ArDefaultMaxAngVelField != null)
                rb.maxAngularVelocity = (float)ArDefaultMaxAngVelField.GetValue(antiRoll);
        }

        // 8. RotateDragOnBrake
        var rdb = car.GetComponentInChildren<RotateDragOnBrake>(true);
        if (rdb != null)
            RdOverrideField?.SetValue(rdb, false);
        if (rb != null)
        {
            rb.angularDrag = 0f;
            rb.drag = 0f;
        }

        // 9. Slipstream + MaxSpeed
        var slip = car.GetComponentInChildren<Slipstream>(true);
        if (slip != null)
        {
            SsDisableMethod?.Invoke(slip, null);
            var ms = SsMaxSpeedScriptField?.GetValue(slip) as MaxSpeed;
            if (ms != null && SsDefaultMaxSpeedField != null)
                ms.maxSpeed = (float)SsDefaultMaxSpeedField.GetValue(slip);
        }

        // 10. Skidmarks + ParticleHandler + GrindSparks
        var skids = car.GetComponentsInChildren<New_Skidmarks>(true);
        for (int i = 0; i < skids.Length; i++)
        {
            if (skids[i] != null)
                SkidDisableDebounceMethod?.Invoke(skids[i], null);
        }

        var phs = car.GetComponentsInChildren<ParticleHandler>(true);
        for (int i = 0; i < phs.Length; i++)
        {
            ParticleHandler ph = phs[i];
            if (ph == null) continue;
            PhStopSlippingMethod?.Invoke(ph, null);
            PhNewSurfaceMethod?.Invoke(ph, null);
            PhPrevSlippingField?.SetValue(ph, false);
            PhPrevGroundedField?.SetValue(ph, false);
            PhPrevSurfIdField?.SetValue(ph, -1);
        }

        var sparks = car.GetComponentInChildren<GrindSparksManager>(true);
        if (sparks != null)
        {
            sparks.RRsparks?.SetParticlesActive(false);
            sparks.LRsparks?.SetParticlesActive(false);
            sparks.RFsparks?.SetParticlesActive(false);
            sparks.LFsparks?.SetParticlesActive(false);
            sparks.bottomSparks?.SetParticlesActive(false);
            sparks.topSparks?.SetParticlesActive(false);
        }

        // 11. Paraglider trail emitting & tailfin angle
        if (cc.paraglider != null)
        {
            if (cc.paraglider.trail1 != null) { cc.paraglider.trail1.emitting = false; cc.paraglider.trail1.Clear(); }
            if (cc.paraglider.trail2 != null) { cc.paraglider.trail2.emitting = false; cc.paraglider.trail2.Clear(); }
            if (cc.paraglider.tailfin != null) cc.paraglider.tailfin.localEulerAngles = Vector3.zero;
        }

        // 12. FastIsZoom aberration reset
        var fiz = car.GetComponentInChildren<FastIsZoom>(true);
        if (fiz != null)
        {
            if (fiz.thisCamera != null && PlayerManager.Instance?.instellingen?.Settings != null)
            {
                var s = PlayerManager.Instance.instellingen.Settings;
                fiz.thisCamera.fieldOfView = noStarts ? s.fov_slow_flying : s.fov_slow;
            }
            try
            {
                if (FizDoAbberationField != null && (bool)FizDoAbberationField.GetValue(fiz))
                {
                    object ca = FizPrivAbberationField?.GetValue(fiz);
                    object intensity = ca?.GetType().GetField("intensity")?.GetValue(ca);
                    intensity?.GetType().GetField("value")?.SetValue(intensity, 0f);
                }
            }
            catch { }
        }
    }

    private static void ResetSteeringModule(New_SteeringModule sm)
    {
        if (sm == null) return;
        SmCurInputField?.SetValue(sm, 0f);
        SmRealTurnField?.SetValue(sm, 0f);
    }

    private static void ResetCustomWheel(New_CustomWheel w)
    {
        if (w == null) return;
        float restLen = WGetCurSuspLenMethod != null ? (float)WGetCurSuspLenMethod.Invoke(w, null) : 0f;
        WPrevHitField?.SetValue(w, restLen);
        WCurHitField?.SetValue(w, restLen);
        WDepField?.SetValue(w, 0f);
        WAnimDepField?.SetValue(w, 0f);
        WDeltaField?.SetValue(w, 0f);
        WGroundedField?.SetValue(w, false);
        WFakeGroundedField?.SetValue(w, false);
        WSlippingField?.SetValue(w, false);
        WHandbrakedField?.SetValue(w, false);
        WGroundMovField?.SetValue(w, Vector3.zero);
        WUpdateGroundMovField?.SetValue(w, Vector3.zero);
        WLocalVelField?.SetValue(w, Vector3.zero);
        WOldLocalVelField?.SetValue(w, Vector3.zero);
        WFrictionXField?.SetValue(w, 0f);
        WFrictionZField?.SetValue(w, 0f);
        WDriveForceZField?.SetValue(w, 0f);
        WSurfaceInfoField?.SetValue(w, null);
        WOffroadSoftField?.SetValue(w, 1f);
        WPrevStateField?.SetValue(w, -1);
        WTotalAngVMultField?.SetValue(w, 1f);
        WLoopFixField?.SetValue(w, 0f);
        WLoopFixLagField?.SetValue(w, 0f);
        w.currentColliderWereOn = null;
        w.currentlyOnMonorailCar = false;
        w.isCurrentlyOnParkingBlock = false;
    }

    internal static MaterialHolder GetCurrentSurfaceOrCached(New_CustomWheel wheel)
    {
        var cur = WheelSurfaceInfoField?.GetValue(wheel) as MaterialHolder;
        return cur != null ? cur : GetEmptyMaterialHolder();
    }
}

// Eliminates per-frame ScriptableObject.CreateInstance<MaterialHolder>() leak whenever a wheel is airborne!
[HarmonyPatch(typeof(New_CustomWheel), "GetCurrentSurface")]
internal static class Patch_New_CustomWheel_GetCurrentSurface
{
    private static bool Prefix(New_CustomWheel __instance, ref MaterialHolder __result)
    {
        __result = StabilityModule.GetCurrentSurfaceOrCached(__instance);
        return false;
    }
}

// Track active Fans so instant respawn can remove teleported car colliders from Fan.stayingColliders.
// (Destroyed fans are pruned lazily in DetachCarFromFans and cleared on scene/round reset.)
[HarmonyPatch(typeof(Fan), "Start")]
internal static class Patch_Fan_Start
{
    private static void Postfix(Fan __instance) => StabilityModule.RegisterFan(__instance);
}

// Keep red kill-block forcefield glow visible for all players across rolling Time Attack rounds.
[HarmonyPatch(typeof(BlockTriggerKillZeepkist), "TriggerNewPerson")]
internal static class Patch_BlockTriggerKillZeepkist_TriggerNewPerson
{
    private static void Postfix(BlockTriggerKillZeepkist __instance)
    {
        if (!Plugin.IsSplitScreenTimeAttack())
            return;
        __instance.peopleWhoTriggeredThis?.Clear();
    }
}

// Fix vanilla SpeedDisplay.Update() hardcoding carSetups[0] instead of carSetups[this.PlayerNumber] in split-screen.
[HarmonyPatch(typeof(SpeedDisplay), "Update")]
internal static class Patch_SpeedDisplay_Update
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var list = new List<CodeInstruction>(instructions);
        FieldInfo carSetupsField = AccessTools.Field(typeof(GameMaster), "carSetups");
        FieldInfo playerNumField = AccessTools.Field(typeof(SpeedDisplay), "PlayerNumber");
        if (carSetupsField == null || playerNumField == null)
            return list;

        for (int i = 0; i < list.Count - 2; i++)
        {
            if (list[i].LoadsField(carSetupsField) && list[i + 1].opcode == OpCodes.Ldc_I4_0)
            {
                list[i + 1] = new CodeInstruction(OpCodes.Ldarg_0);
                list.Insert(i + 2, new CodeInstruction(OpCodes.Ldfld, playerNumField));
                break;
            }
        }
        return list;
    }
}
