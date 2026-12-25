using System;
using System.Collections.Generic;
using System.Text;
using Expansions.Serenity;
using UnityEngine;

namespace OV100_ExoAtmoLock
{
    public class ModuleOV100ExoAtmoLock : PartModule
    {
        [KSPField(isPersistant = true, guiActive = true, guiActiveEditor = true, guiName = "大气外自动锁控")]
        [UI_Toggle(disabledText = "关闭", enabledText = "开启")]
        public bool enabledAutoLock = true;

        [KSPField(isPersistant = true, guiActive = true, guiActiveEditor = true, guiName = "上升段自动锁舵面")]
        [UI_Toggle(disabledText = "关闭", enabledText = "开启")]
        public bool lockSurfacesDuringAscent = true;

        [KSPField(isPersistant = false, guiActive = true, guiActiveEditor = false, guiName = "锁控状态")]
        public string statusText = "大气层内 (正常)";

        [KSPField(isPersistant = true)]
        public bool surfacesLocked = false;

        [KSPField(isPersistant = true)]
        public bool rs25Locked = false;

        [KSPField(isPersistant = true)]
        public string savedSurfaceMask = "";

        [KSPField]
        public float rs25BurnoutDelay = 1.5f;

        private float rs25CutoffTimer = 0f;
        private float ascentSurfaceUnlockTimer = 0f;
        private bool ascentSurfaceLockActive = false;
        private float armLabelTimer = 0f;

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            UpdateArmButtonLabel();
        }

        private List<Part> GetShipParts()
        {
            if (HighLogic.LoadedSceneIsFlight && vessel != null)
                return vessel.parts;
            if (HighLogic.LoadedSceneIsEditor && EditorLogic.fetch != null && EditorLogic.fetch.ship != null)
                return EditorLogic.fetch.ship.parts;
            return null;
        }

        private static bool HasServoAncestor(Part p)
        {
            Part cur = p != null ? p.parent : null;
            int guard = 0;
            while (cur != null && guard++ < 64)
            {
                if (cur.FindModuleImplementing<BaseServo>() != null)
                    return true;
                cur = cur.parent;
            }
            return false;
        }

        private void CollectArmParts(List<Part> allParts, out List<BaseServo> servos, out List<Part> tips, out List<Part> armSegments)
        {
            servos = new List<BaseServo>();
            tips = new List<Part>();
            armSegments = new List<Part>();
            if (allParts == null)
                return;

            for (int i = 0; i < allParts.Count; i++)
            {
                Part p = allParts[i];
                if (p == null)
                    continue;

                List<BaseServo> found = p.FindModulesImplementing<BaseServo>();
                if (found != null && found.Count > 0)
                {
                    for (int j = 0; j < found.Count; j++)
                    {
                        if (found[j] != null)
                            servos.Add(found[j]);
                    }
                    continue;
                }

                if (HasServoAncestor(p))
                {
                    armSegments.Add(p);
                    string nm = p.partInfo != null && p.partInfo.name != null ? p.partInfo.name.ToLowerInvariant() : "";
                    if ((p.children == null || p.children.Count == 0) || nm.Contains("lee"))
                    {
                        tips.Add(p);
                    }
                }
            }
        }

        private static bool IsArmCurrentlyLocked(List<BaseServo> servos, List<Part> tips)
        {
            for (int i = 0; i < servos.Count; i++)
            {
                if (servos[i] != null && servos[i].servoIsLocked)
                    return true;
            }
            for (int i = 0; i < tips.Count; i++)
            {
                if (tips[i] != null && tips[i].autoStrutMode != Part.AutoStrutMode.Off)
                    return true;
            }
            return false;
        }

        private void UpdateArmButtonLabel()
        {
            if (Events == null || Events["ToggleArmLock"] == null)
                return;

            List<Part> allParts = GetShipParts();
            CollectArmParts(allParts, out List<BaseServo> servos, out List<Part> tips, out _);

            if (HighLogic.LoadedSceneIsFlight && servos.Count == 0)
            {
                Events["ToggleArmLock"].active = false;
                return;
            }

            Events["ToggleArmLock"].active = true;
            if (servos.Count == 0)
            {
                Events["ToggleArmLock"].guiName = "机械臂：未检测到关节";
            }
            else
            {
                bool locked = IsArmCurrentlyLocked(servos, tips);
                Events["ToggleArmLock"].guiName = locked
                    ? "机械臂：已锁死 [点击解锁]"
                    : "机械臂：已解锁 [点击锁死]";
            }
        }

        [KSPAction("一键切换机械臂锁止")]
        public void ToggleArmLockAction(KSPActionParam param)
        {
            ToggleArmLock();
        }

        [KSPEvent(guiActive = true, guiActiveEditor = true, guiName = "机械臂：切换锁止")]
        public void ToggleArmLock()
        {
            List<Part> allParts = GetShipParts();
            CollectArmParts(allParts, out List<BaseServo> servos, out List<Part> tips, out List<Part> armSegments);

            if (servos.Count == 0)
            {
                ScreenMessages.PostScreenMessage(
                    "[OV-100 飞控] 当前飞船未检测到机械臂关节",
                    3.5f,
                    ScreenMessageStyle.UPPER_CENTER);
                UpdateArmButtonLabel();
                return;
            }

            bool locked = IsArmCurrentlyLocked(servos, tips);
            if (locked)
            {
                // 1. Release tips and downstream non-servo segments first
                for (int i = 0; i < armSegments.Count; i++)
                {
                    Part seg = armSegments[i];
                    if (seg == null) continue;
                    seg.autoStrutMode = Part.AutoStrutMode.Off;
                    if (HighLogic.LoadedSceneIsFlight)
                    {
                        seg.ReleaseAutoStruts();
                        seg.UpdateAutoStrut();
                    }
                }

                // 2. Unlock all servos cleanly
                for (int i = 0; i < servos.Count; i++)
                {
                    BaseServo s = servos[i];
                    if (s == null) continue;
                    if (s.part != null)
                    {
                        s.part.autoStrutMode = Part.AutoStrutMode.Off;
                        if (HighLogic.LoadedSceneIsFlight)
                        {
                            s.part.ReleaseAutoStruts();
                            s.part.UpdateAutoStrut();
                        }
                    }
                    if (HighLogic.LoadedSceneIsFlight)
                        s.DisengageServoLock();
                    else
                        s.servoIsLocked = false;
                }

                Debug.Log($"[OV100_ExoAtmoLock] Unlocked robotic arm ({servos.Count} servos, {tips.Count} tips)");
                ScreenMessages.PostScreenMessage(
                    $"[OV-100 机械臂] 已一键解锁（{servos.Count} 个关节自由 + 末端加固已解除）",
                    4.0f,
                    ScreenMessageStyle.UPPER_CENTER);
            }
            else
            {
                // 1. Lock all servos first (keep servo autostrut Off so joint locks apply cleanly)
                int busyCount = 0;
                for (int i = 0; i < servos.Count; i++)
                {
                    BaseServo s = servos[i];
                    if (s == null) continue;
                    if (s.part != null)
                    {
                        s.part.autoStrutMode = Part.AutoStrutMode.Off;
                        s.part.rigidAttachment = true;
                        if (HighLogic.LoadedSceneIsFlight)
                        {
                            s.part.ReleaseAutoStruts();
                            s.part.UpdateAutoStrut();
                        }
                    }
                    if (HighLogic.LoadedSceneIsFlight)
                    {
                        if (!s.EngageServoLock())
                            busyCount++;
                    }
                    else
                    {
                        s.servoIsLocked = true;
                    }
                }

                // 2. Rigidly clamp arm tips to Root hull
                for (int i = 0; i < tips.Count; i++)
                {
                    Part tip = tips[i];
                    if (tip == null) continue;
                    tip.rigidAttachment = true;
                    tip.autoStrutMode = Part.AutoStrutMode.Root;
                    if (HighLogic.LoadedSceneIsFlight)
                        tip.UpdateAutoStrut();
                }

                Debug.Log($"[OV100_ExoAtmoLock] Locked robotic arm ({servos.Count} servos, {tips.Count} tips, busy={busyCount})");
                if (busyCount == 0)
                {
                    ScreenMessages.PostScreenMessage(
                        $"[OV-100 机械臂] 已一键锁死（{servos.Count} 个关节锁定 + {tips.Count} 个末端 Root 加固）",
                        4.0f,
                        ScreenMessageStyle.UPPER_CENTER);
                }
                else
                {
                    ScreenMessages.PostScreenMessage(
                        $"[OV-100 机械臂] 末端已 Root 加固，{busyCount} 个关节仍在运动（静止后可再点一次完全锁死）",
                        4.5f,
                        ScreenMessageStyle.UPPER_CENTER);
                }
            }

            UpdateArmButtonLabel();
        }

        public void Update()
        {
            if (!HighLogic.LoadedSceneIsFlight && !HighLogic.LoadedSceneIsEditor)
                return;

            armLabelTimer += Time.unscaledDeltaTime;
            if (armLabelTimer >= 0.5f)
            {
                armLabelTimer = 0f;
                UpdateArmButtonLabel();
            }
        }

        [KSPEvent(guiActive = true, guiName = "手动解锁 RS-25 矢量", active = false)]
        public void ManualUnlockRS25()
        {
            if (vessel == null || vessel.parts == null)
                return;

            int unlocked = 0;
            for (int i = 0; i < vessel.parts.Count; i++)
            {
                Part p = vessel.parts[i];
                if (!IsRS25Part(p))
                    continue;

                List<ModuleGimbal> gimbals = p.FindModulesImplementing<ModuleGimbal>();
                if (gimbals == null)
                    continue;

                for (int j = 0; j < gimbals.Count; j++)
                {
                    ModuleGimbal g = gimbals[j];
                    if (g == null)
                        continue;
                    g.FreeAction(new KSPActionParam(KSPActionGroup.None, KSPActionType.Activate));
                    g.gimbalLock = false;
                    unlocked++;
                }
            }

            rs25Locked = false;
            rs25CutoffTimer = 0f;
            Events["ManualUnlockRS25"].active = false;
            Debug.Log($"[OV100_ExoAtmoLock] Manual unlock RS-25 gimbals ({unlocked} modules)");
            ScreenMessages.PostScreenMessage(
                $"[OV-100 飞控] 已手动解锁 RS-25 矢量（{unlocked} 个）",
                4.0f,
                ScreenMessageStyle.UPPER_CENTER);
        }

        private static bool IsRS25Part(Part p)
        {
            if (p == null || p.partInfo == null || string.IsNullOrEmpty(p.partInfo.name))
                return false;

            string nm = p.partInfo.name.ToLowerInvariant();
            if (nm.Contains("aj10") || nm.Contains("oms"))
                return false;

            return nm == "ssme" ||
                   nm == "ssme.rs25.lh2" ||
                   nm == "ssme_rs25_lh2" ||
                   nm == "rmm.cotopaxi" ||
                   nm == "rmm_cotopaxi" ||
                   nm.Contains("ssme") ||
                   nm.Contains("rs25") ||
                   nm.Contains("cotopaxi");
        }

        private bool IsOutsideAtmosphere()
        {
            if (vessel == null || vessel.mainBody == null)
                return false;

            if (!vessel.mainBody.atmosphere)
                return true;

            double atmoDepth = vessel.mainBody.atmosphereDepth;
            double alt = vessel.altitude;
            double press = vessel.staticPressurekPa;

            if (!surfacesLocked)
            {
                return alt >= atmoDepth || press <= 0.0001;
            }
            else
            {
                // Stay locked until clearly back inside atmosphere (hysteresis prevents chatter at boundary)
                return !(alt < atmoDepth - 500.0 && press > 0.001);
            }
        }

        private void LockControlSurfaces(string screenMsg, string logReason)
        {
            if (vessel == null || vessel.parts == null)
                return;

            var sb = new StringBuilder();
            int count = 0;

            for (int i = 0; i < vessel.parts.Count; i++)
            {
                Part p = vessel.parts[i];
                if (p == null)
                    continue;

                List<ModuleControlSurface> surfs = p.FindModulesImplementing<ModuleControlSurface>();
                if (surfs == null || surfs.Count == 0)
                    continue;

                for (int j = 0; j < surfs.Count; j++)
                {
                    ModuleControlSurface cs = surfs[j];
                    if (cs == null)
                        continue;

                    if (sb.Length > 0)
                        sb.Append(';');

                    sb.Append(p.persistentId);
                    sb.Append('#');
                    sb.Append(j);
                    sb.Append(':');
                    sb.Append(cs.ignorePitch ? '0' : '1');
                    sb.Append(cs.ignoreYaw ? '0' : '1');
                    sb.Append(cs.ignoreRoll ? '0' : '1');

                    cs.ignorePitch = true;
                    cs.ignoreYaw = true;
                    cs.ignoreRoll = true;
                    count++;
                }
            }

            savedSurfaceMask = sb.ToString();
            surfacesLocked = true;
            Debug.Log($"[OV100_ExoAtmoLock] Locked {count} control surfaces ({logReason})");
            ScreenMessages.PostScreenMessage(
                screenMsg,
                4.0f,
                ScreenMessageStyle.UPPER_CENTER);
        }

        private void RestoreControlSurfaces(string screenMsg, string logReason)
        {
            if (vessel == null || vessel.parts == null)
                return;

            var mask = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!string.IsNullOrEmpty(savedSurfaceMask))
            {
                string[] entries = savedSurfaceMask.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < entries.Length; i++)
                {
                    int colon = entries[i].IndexOf(':');
                    if (colon > 0 && colon + 3 < entries[i].Length)
                    {
                        mask[entries[i].Substring(0, colon)] = entries[i].Substring(colon + 1, 3);
                    }
                }
            }

            int restored = 0;
            for (int i = 0; i < vessel.parts.Count; i++)
            {
                Part p = vessel.parts[i];
                if (p == null)
                    continue;

                List<ModuleControlSurface> surfs = p.FindModulesImplementing<ModuleControlSurface>();
                if (surfs == null || surfs.Count == 0)
                    continue;

                for (int j = 0; j < surfs.Count; j++)
                {
                    ModuleControlSurface cs = surfs[j];
                    if (cs == null)
                        continue;

                    string key = $"{p.persistentId}#{j}";
                    if (mask.TryGetValue(key, out string bits) && bits.Length == 3)
                    {
                        cs.ignorePitch = bits[0] != '1';
                        cs.ignoreYaw = bits[1] != '1';
                        cs.ignoreRoll = bits[2] != '1';
                        restored++;
                    }
                }
            }

            surfacesLocked = false;
            Debug.Log($"[OV100_ExoAtmoLock] Restored {restored} control surfaces ({logReason})");
            ScreenMessages.PostScreenMessage(
                screenMsg,
                4.0f,
                ScreenMessageStyle.UPPER_CENTER);
        }

        private void CheckRS25State(out bool hasRS25, out bool anyBurning)
        {
            hasRS25 = false;
            anyBurning = false;

            if (vessel == null || vessel.parts == null)
                return;

            for (int i = 0; i < vessel.parts.Count; i++)
            {
                Part p = vessel.parts[i];
                if (!IsRS25Part(p))
                    continue;

                hasRS25 = true;
                List<ModuleEngines> engines = p.FindModulesImplementing<ModuleEngines>();
                if (engines == null)
                    continue;

                for (int j = 0; j < engines.Count; j++)
                {
                    ModuleEngines eng = engines[j];
                    if (eng != null && eng.isOperational && eng.EngineIgnited && !eng.flameout && eng.finalThrust >= 0.5f)
                    {
                        anyBurning = true;
                        return;
                    }
                }
            }
        }

        private void LockRS25Gimbals()
        {
            if (vessel == null || vessel.parts == null)
                return;

            int locked = 0;
            for (int i = 0; i < vessel.parts.Count; i++)
            {
                Part p = vessel.parts[i];
                if (!IsRS25Part(p))
                    continue;

                List<ModuleGimbal> gimbals = p.FindModulesImplementing<ModuleGimbal>();
                if (gimbals == null)
                    continue;

                for (int j = 0; j < gimbals.Count; j++)
                {
                    ModuleGimbal g = gimbals[j];
                    if (g == null)
                        continue;

                    g.LockAction(new KSPActionParam(KSPActionGroup.None, KSPActionType.Activate));
                    g.gimbalLock = true;
                    locked++;
                }
            }

            rs25Locked = true;
            rs25CutoffTimer = 0f;
            Debug.Log($"[OV100_ExoAtmoLock] Locked {locked} RS-25 gimbals after vacuum MECO");
            ScreenMessages.PostScreenMessage(
                "[OV-100 飞控] 真空段主引擎已熄火，RS-25 矢量已锁定（再入不恢复）",
                4.0f,
                ScreenMessageStyle.UPPER_CENTER);
        }

        public void FixedUpdate()
        {
            if (!HighLogic.LoadedSceneIsFlight || vessel == null || part == null)
                return;

            if (Events != null && Events["ManualUnlockRS25"] != null)
                Events["ManualUnlockRS25"].active = rs25Locked;

            if (!enabledAutoLock)
            {
                statusText = "已关闭";
                rs25CutoffTimer = 0f;
                ascentSurfaceUnlockTimer = 0f;
                return;
            }

            bool outside = IsOutsideAtmosphere();
            CheckRS25State(out bool hasRS25, out bool anyRS25Burning);

            // A. Ascent aerodynamic surface lock (pure TVC while RS-25 is burning)
            if (lockSurfacesDuringAscent && anyRS25Burning)
            {
                ascentSurfaceLockActive = true;
                ascentSurfaceUnlockTimer = 0f;
            }
            else if (ascentSurfaceLockActive)
            {
                if (!lockSurfacesDuringAscent)
                {
                    ascentSurfaceLockActive = false;
                    ascentSurfaceUnlockTimer = 0f;
                }
                else
                {
                    ascentSurfaceUnlockTimer += TimeWarp.fixedDeltaTime;
                    if (ascentSurfaceUnlockTimer >= 1.5f)
                    {
                        ascentSurfaceLockActive = false;
                        ascentSurfaceUnlockTimer = 0f;
                    }
                }
            }

            // B. Wing aerodynamic control surfaces (lock in vacuum or during RS-25 ascent; save mask only on initial lock)
            bool shouldLockSurfaces = outside || ascentSurfaceLockActive;
            if (shouldLockSurfaces && !surfacesLocked)
            {
                if (outside)
                {
                    LockControlSurfaces("[OV-100 飞控] 已进入大气层外，机翼控制面已自动锁定", "outside atmosphere");
                }
                else
                {
                    LockControlSurfaces("[OV-100 飞控] 主引擎上升段，机翼气动舵面已自动锁定（纯矢量控姿）", "RS-25 ascent");
                }
            }
            else if (!shouldLockSurfaces && surfacesLocked)
            {
                if (rs25Locked)
                {
                    RestoreControlSurfaces("[OV-100 飞控] 已再入大气层，机翼控制面已自动恢复", "on reentry");
                }
                else
                {
                    RestoreControlSurfaces("[OV-100 飞控] 主引擎已熄火，机翼气动舵面已自动恢复", "after RS-25 cutoff");
                }
            }

            // C. RS-25 main engine gimbals (wait for MECO cutoff in vacuum, never auto-restore on reentry)
            if (outside && !rs25Locked)
            {
                if (hasRS25 && !anyRS25Burning)
                {
                    rs25CutoffTimer += TimeWarp.fixedDeltaTime;
                    if (rs25CutoffTimer >= rs25BurnoutDelay)
                    {
                        LockRS25Gimbals();
                    }
                }
                else
                {
                    rs25CutoffTimer = 0f;
                }
            }
            else if (!outside)
            {
                rs25CutoffTimer = 0f;
            }

            if (outside)
                statusText = rs25Locked ? "大气外 (控制面/RS25均已锁)" : "大气外 (控制面已锁 / RS25待熄火)";
            else if (ascentSurfaceLockActive)
                statusText = "上升段 (气动舵面已锁 / 纯矢量控姿)";
            else
                statusText = rs25Locked ? "再入大气 (控制面已恢复 / RS25保持锁定)" : "大气层内 (控制面/RS25正常)";
        }
    }
}
