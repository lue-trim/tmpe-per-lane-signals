// TMPE Per-Lane Signals — let road assets' built-in traffic-light props follow TM:PE's per-direction phases
// (left / straight / right), lane by lane. No Procedural Objects or IMT binding required.
//
// How it works:
//   In vanilla CS1 a road segment stores only ONE visual traffic-light state (two bits each in
//   NetSegment.m_trafficLightState0/1). TM:PE's CustomSegmentLight.GetVisualLightState() collapses
//   left/main/right into that single state ("any green -> green, all red -> red"), so split arrow
//   configurations can never show per-direction colours.
//   The visible traffic lights are lane props (NetLaneProps.Prop with m_colorMode = StartState /
//   EndState) that receive the node's GetNodeState colour as the material's _Color
//   (shader Custom/Props/Prop/TrafficLight).
//   This mod Harmony-prefixes NetLane.RenderInstance and replaces the startColor / endColor passed
//   to each lane with the colour built from that lane's TM:PE per-direction state, using the same
//   algorithm as vanilla RoadBaseAI.GetTrafficLightNodeState (including yellow transitions and the
//   pedestrian b channel). Each lane's own light head therefore shows its own direction state.
//   Nothing is written to game data: only the temporary colour argument is changed, so TM:PE's
//   traffic logic is completely untouched.
//   TM:PE is accessed by reflection only (no hard assembly dependency).

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using ColossalFramework;
using HarmonyLib;
using ICities;
using UnityEngine;

[assembly: System.Reflection.AssemblyTitle("TM:PE Per-Lane Signals")]
[assembly: System.Reflection.AssemblyDescription("Built-in road traffic lights follow TM:PE per-direction phases, lane by lane.")]
[assembly: System.Reflection.AssemblyVersion("1.0.3.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.0.3")]
[assembly: System.Reflection.AssemblyCopyright("Copyright (c) 2026 lue-trim - MIT License")]


namespace TMPEPerLaneSignals
{
    public class ModInfo : IUserMod
    {
        // NOTE: must NOT contain the literal "TM:PE" (with colon) or "Traffic Manager":
        // TM:PE's ModsCompatibilityChecker treats any mod whose Name contains "TM:PE" as a
        // duplicate TM:PE install and pops its "incompatible mods" dialog at the main menu.
        public string Name { get { return "TMPE Per-Lane Signals"; } }
        public string Description { get { return "Built-in road traffic lights follow TM:PE per-direction phases (left / straight / right), lane by lane. No PO or IMT setup needed."; } }

        public void OnEnabled() { SignalSync.EnsurePatched(); }
        public void OnDisabled() { }
    }

    public class Loader : ILoadingExtension
    {
        public void OnCreated(ILoading loading) { }
        public void OnReleased() { }
        public void OnLevelLoaded(LoadMode mode) { SignalSync.EnsurePatched(); SignalSync.ResetLevelCaches(); }
        public void OnLevelUnloading() { SignalSync.ResetLevelCaches(); }
    }

    public static class ModLog
    {
        static readonly object Lock = new object();
        public static void Write(string msg)
        {
            try
            {
                lock (Lock)
                {
                    string path = Path.Combine(Application.dataPath, "TMPEPerLaneSignals.log");
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + msg + "\r\n");
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(NetLane), "RenderInstance")]
    public static class NetLaneRenderPatch
    {
        // 只取需要用到的参数（Harmony 按参数名匹配）
        public static void Prefix(ushort segmentID, uint laneID, NetInfo.Lane laneInfo, ref Color startColor, ref Color endColor, bool invert)
        {
            try
            {
                SignalSync.Apply(segmentID, laneID, laneInfo, ref startColor, ref endColor, invert);
            }
            catch (Exception e)
            {
                if (!SignalSync.ErrorLogged)
                {
                    SignalSync.ErrorLogged = true;
                    ModLog.Write("RenderInstance prefix exception: " + e);
                }
            }
        }
    }

    public static class SignalSync
    {
        public static bool ErrorLogged;
        static bool patched;
        static bool patchFailed;

        internal class LaneInfoCache
        {
            public Dictionary<NetInfo.Lane, int> Index;
            public bool[] HasLightProp;
            // 0 = 不参与信号同步（人行/路缘/自行车道等）
            // 1 = 普通机动车道, 2 = 公交/无轨电车专用道, 3 = 有轨电车轨道
            public byte[] LanePriority;
            public bool[] Backward;
        }

        static readonly Dictionary<NetInfo, LaneInfoCache> InfoCaches = new Dictionary<NetInfo, LaneInfoCache>();

        // 65K 容量：More Nodes/Segments 等会把节点/路段 ID 扩到 65024，缓存数组不能再用原版 32768/36864
        internal const int CacheNodeLimit = 65536;
        internal const int CacheSegmentLimit = 65536;

        // 节点级：TMPE 是否在该节点运行自定义红绿灯（每 20 帧采样一次）
        internal static readonly int[] NodeSimEpoch = new int[CacheNodeLimit];
        internal static readonly bool[] NodeSimRunning = new bool[CacheNodeLimit];

        // 路段端级灯态缓存（每 2 帧采样一次）
        internal struct EndState
        {
            public int Epoch;
            public int LaneIdx;
            public byte Left, Main, Right, Ped;
        }
        internal static readonly EndState[] StateCache = new EndState[CacheSegmentLimit * 2];

        public static void EnsurePatched()
        {
            if (patched || patchFailed) return;
            try
            {
                var harmony = new Harmony("com.luetrim.tmpe-per-lane-signals");
                harmony.PatchAll(Assembly.GetExecutingAssembly());
                patched = true;
                ModLog.Write("Harmony patched NetLane.RenderInstance");
            }
            catch (Exception e)
            {
                patchFailed = true;
                ModLog.Write("Harmony patch FAILED: " + e);
            }
        }

        public static void ResetLevelCaches()
        {
            InfoCaches.Clear();
            for (int i = 0; i < NodeSimEpoch.Length; i++) { NodeSimEpoch[i] = 0; NodeSimRunning[i] = false; }
            for (int i = 0; i < StateCache.Length; i++) { StateCache[i] = default(EndState); }
        }

        static LaneInfoCache GetInfoCache(NetInfo info)
        {
            LaneInfoCache c;
            if (InfoCaches.TryGetValue(info, out c)) return c;
            c = new LaneInfoCache();
            int n = info.m_lanes.Length;
            c.Index = new Dictionary<NetInfo.Lane, int>(n);
            c.HasLightProp = new bool[n];
            c.LanePriority = new byte[n];
            c.Backward = new bool[n];
            for (int i = 0; i < n; i++)
            {
                NetInfo.Lane ln = info.m_lanes[i];
                c.Index[ln] = i;
                c.HasLightProp[i] = HasTrafficLightProp(ln);
                c.LanePriority[i] = SignalLanePriority(ln);
                c.Backward[i] = IsLaneBackward(ln.m_finalDirection);
            }
            InfoCaches[info] = c;
            return c;
        }

        static bool HasTrafficLightProp(NetInfo.Lane ln)
        {
            if (ln.m_laneProps == null || ln.m_laneProps.m_props == null) return false;
            var props = ln.m_laneProps.m_props;
            for (int i = 0; i < props.Length; i++)
            {
                if (props[i].m_colorMode != NetLaneProps.ColorMode.Default) return true;
            }
            return false;
        }

        static byte SignalLanePriority(NetInfo.Lane ln)
        {
            if ((ln.m_laneType & (NetInfo.LaneType.Vehicle | NetInfo.LaneType.TransportVehicle | NetInfo.LaneType.PublicTransport)) == 0) return 0;
            if ((ln.m_laneType & NetInfo.LaneType.Pedestrian) != 0) return 0;
            VehicleInfo.VehicleType vt = ln.m_vehicleType;
            // 有轨电车轨道（含 Tram 位的复合车道），最高优先级
            if ((vt & VehicleInfo.VehicleType.Tram) != 0) return 3;
            // 公交专用道（RoadBuilder/原版用 TransportVehicle 车道类型）与无轨电车
            if ((ln.m_laneType & (NetInfo.LaneType.TransportVehicle | NetInfo.LaneType.PublicTransport)) != 0
                || (vt & VehicleInfo.VehicleType.Trolleybus) != 0) return 2;
            if ((vt & VehicleInfo.VehicleType.Car) != 0) return 1;
            return 0;
        }

        static bool IsLaneBackward(NetInfo.Direction d)
        {
            return (d & NetInfo.Direction.Both) == NetInfo.Direction.Backward
                   || (d & NetInfo.Direction.AvoidBoth) == NetInfo.Direction.AvoidForward;
        }

        public static void Apply(ushort segmentID, uint laneID, NetInfo.Lane laneInfo, ref Color startColor, ref Color endColor, bool invert)
        {
            if (ErrorLogged) return;
            if (laneInfo == null) return;
            if (segmentID == 0) return;
            NetManager nm = Singleton<NetManager>.instance;
            if (nm == null) return;
            if (segmentID >= nm.m_segments.m_buffer.Length) return;
            NetSegment seg = nm.m_segments.m_buffer[segmentID];
            if ((seg.m_flags & NetSegment.Flags.Created) == 0) return;
            NetInfo info = seg.Info;
            if (info == null || info.m_lanes == null) return;

            LaneInfoCache cache = GetInfoCache(info);
            int laneIdx;
            if (!cache.Index.TryGetValue(laneInfo, out laneIdx)) return;
            if (!cache.HasLightProp[laneIdx]) return;
            TmpeBridge.EnsureInit();
            if (!TmpeBridge.Ready) return;

            // NetSegment.RenderInstance 里：startColor = invert ? endNode : startNode；endColor 反之
            ushort nodeForStartSlot = invert ? seg.m_endNode : seg.m_startNode;
            ushort nodeForEndSlot = invert ? seg.m_startNode : seg.m_endNode;

            ApplySlot(nm, segmentID, ref seg, info, cache, laneIdx, laneID, nodeForStartSlot, invert, ref startColor);
            ApplySlot(nm, segmentID, ref seg, info, cache, laneIdx, laneID, nodeForEndSlot, invert, ref endColor);
        }

        static void ApplySlot(NetManager nm, ushort segmentID, ref NetSegment seg, NetInfo info, LaneInfoCache cache,
                              int laneIdx, uint laneID, ushort node, bool invert, ref Color color)
        {
            if (node == 0) return;
            if (node >= nm.m_nodes.m_buffer.Length) return;
            if ((nm.m_nodes.m_buffer[node].m_flags & NetNode.Flags.TrafficLights) == 0) return;
            if (!TmpeBridge.HasRunningSim(node)) return;

            int resp = FindResponsibleLane(info, cache, laneIdx, node, invert, seg);
            if (resp < 0) return; // 该节点方向没有可对应车道 → 保留原版（TMPE 合并态）

            NetLane.Flags lf;
            if (resp == laneIdx)
            {
                lf = (NetLane.Flags)nm.m_lanes.m_buffer[laneID].m_flags;
            }
            else
            {
                uint lid = LaneIdAt(nm, ref seg, resp);
                if (lid == 0) return;
                lf = (NetLane.Flags)nm.m_lanes.m_buffer[lid].m_flags;
            }

            int mask = DirMask(info, resp, lf);
            byte left, main, right, ped;
            // 用负责车道的索引去查 TMPE 灯态：TMPE 的 GetCustomLight(laneIndex) 会按该车道
            // 的车辆类型（普通/公交/有轨电车…）返回对应的 CustomSegmentLight（无独立灯时回落到主灯）
            if (!TmpeBridge.ReadStates(segmentID, node == seg.m_startNode, (byte)resp, out left, out main, out right, out ped)) return;

            RoadBaseAI.TrafficLightState st;
            if (mask == 0) st = PickCollapsed(left, main, right);
            else st = PickByMask(mask, left, main, right);

            color = BuildColor(node, st, (RoadBaseAI.TrafficLightState)ped);
        }

        static uint LaneIdAt(NetManager nm, ref NetSegment seg, int index)
        {
            uint lid = seg.m_lanes;
            for (int k = 0; k < index && lid != 0; k++)
            {
                lid = nm.m_lanes.m_buffer[lid].m_nextLane;
            }
            return lid;
        }

        // 该路段端上，哪条车道负责这盏灯：优先本车道，否则最近同向车道
        // 候选车道包含普通车道 / 公交专用道 / 有轨电车轨道（距离优先，同距离按 电车>公交>普通 取高优先级）
        static int FindResponsibleLane(NetInfo info, LaneInfoCache cache, int laneIdx, ushort node, bool invert, NetSegment seg)
        {
            if (cache.LanePriority[laneIdx] > 0 && Approaches(info.m_lanes[laneIdx], seg, invert, node)) return laneIdx;
            int best = -1;
            int bestDist = int.MaxValue;
            byte bestPrio = 0;
            int n = info.m_lanes.Length;
            for (int j = 0; j < n; j++)
            {
                if (j == laneIdx) continue;
                byte prio = cache.LanePriority[j];
                if (prio == 0) continue;
                if (!Approaches(info.m_lanes[j], seg, invert, node)) continue;
                int d = Math.Abs(j - laneIdx);
                if (d < bestDist || (d == bestDist && prio > bestPrio)) { bestDist = d; best = j; bestPrio = prio; }
            }
            return best;
        }

        static bool Approaches(NetInfo.Lane ln, NetSegment seg, bool invert, ushort node)
        {
            if (ln.m_finalDirection == NetInfo.Direction.Both) return true; // 双向车道（如中间共用的电车轨道）
            bool backward = IsLaneBackward(ln.m_finalDirection);
            ushort approach;
            if (backward) approach = invert ? seg.m_endNode : seg.m_startNode;
            else approach = invert ? seg.m_startNode : seg.m_endNode;
            return approach == node;
        }

        static int DirMask(NetInfo info, int laneIdx, NetLane.Flags lf)
        {
            NetInfo.Lane ln = info.m_lanes[laneIdx];
            if ((ln.m_laneType & (NetInfo.LaneType.Vehicle | NetInfo.LaneType.TransportVehicle | NetInfo.LaneType.PublicTransport)) == 0) return 0;
            int m = 0;
            if ((lf & NetLane.Flags.Left) != 0) m |= 1;
            if ((lf & NetLane.Flags.Forward) != 0) m |= 2;
            if ((lf & NetLane.Flags.Right) != 0) m |= 4;
            return m;
        }

        static RoadBaseAI.TrafficLightState ToState(byte v)
        {
            return (RoadBaseAI.TrafficLightState)v;
        }

        // 与 TMPE CustomSegmentLight.GetVisualLightState 相同的合并规则
        static RoadBaseAI.TrafficLightState PickCollapsed(byte l, byte m, byte r)
        {
            RoadBaseAI.TrafficLightState L = ToState(l), M = ToState(m), R = ToState(r);
            if (M == RoadBaseAI.TrafficLightState.Green || L == RoadBaseAI.TrafficLightState.Green || R == RoadBaseAI.TrafficLightState.Green)
                return RoadBaseAI.TrafficLightState.Green;
            if (M == RoadBaseAI.TrafficLightState.Red && L == RoadBaseAI.TrafficLightState.Red && R == RoadBaseAI.TrafficLightState.Red)
                return RoadBaseAI.TrafficLightState.Red;
            if (M == RoadBaseAI.TrafficLightState.RedToGreen || L == RoadBaseAI.TrafficLightState.RedToGreen || R == RoadBaseAI.TrafficLightState.RedToGreen)
                return RoadBaseAI.TrafficLightState.RedToGreen;
            return RoadBaseAI.TrafficLightState.GreenToRed;
        }

        // 按车道箭头（可多选）挑一个非红状态：优先直行，其次左转、右转；全红则红
        static RoadBaseAI.TrafficLightState PickByMask(int mask, byte l, byte m, byte r)
        {
            RoadBaseAI.TrafficLightState L = ToState(l), M = ToState(m), R = ToState(r);
            if ((mask & 2) != 0 && M != RoadBaseAI.TrafficLightState.Red) return M;
            if ((mask & 1) != 0 && L != RoadBaseAI.TrafficLightState.Red) return L;
            if ((mask & 4) != 0 && R != RoadBaseAI.TrafficLightState.Red) return R;
            return RoadBaseAI.TrafficLightState.Red;
        }

        // 复刻 RoadBaseAI.GetTrafficLightNodeState 的颜色算法（r=黄/红过渡、g=绿、b=行人绿）
        static Color BuildColor(ushort nodeID, RoadBaseAI.TrafficLightState vehicle, RoadBaseAI.TrafficLightState pedestrian)
        {
            uint num = Singleton<SimulationManager>.instance.m_referenceFrameIndex - 15u;
            uint num2 = ((uint)nodeID << 8) / 32768u;
            uint num3 = (num - num2) & 0xFFu;
            Color color = Color.gray.gamma;
            color.a = 0.5f;
            switch (vehicle)
            {
                case RoadBaseAI.TrafficLightState.Green:
                    color.g = 1f;
                    break;
                case RoadBaseAI.TrafficLightState.RedToGreen:
                    if (num3 < 45u) color.g = 0f;
                    else if (num3 < 60u) color.r = 1f;
                    else color.g = 1f;
                    break;
                case RoadBaseAI.TrafficLightState.Red:
                    color.g = 0f;
                    break;
                case RoadBaseAI.TrafficLightState.GreenToRed:
                    if (num3 < 45u) color.r = 1f;
                    else color.g = 0f;
                    break;
            }
            switch (pedestrian)
            {
                case RoadBaseAI.TrafficLightState.Green:
                    color.b = 1f;
                    break;
                case RoadBaseAI.TrafficLightState.RedToGreen:
                    color.b = (num3 < 45u) ? 0f : 1f;
                    break;
                case RoadBaseAI.TrafficLightState.Red:
                    color.b = 0f;
                    break;
                case RoadBaseAI.TrafficLightState.GreenToRed:
                    if (num3 < 45u)
                    {
                        if (((num3 / 8u) & 1u) == 1u) color.b = 1f;
                    }
                    else color.b = 0f;
                    break;
            }
            return color;
        }
    }

    // 通过反射访问 TM:PE（不硬依赖其程序集，避免加载/版本问题）
    public static class TmpeBridge
    {
        static bool initTried;
        static int initFailCount;
        static int lastInitAttemptFrame;

        public static bool Ready { get; private set; }

        public static void EnsureInit() { TryInit(); }

        static Type tSimMgr;
        static FieldInfo fSimMgrInstance;
        static PropertyInfo pSimsArray;
        static MethodInfo mIsSimRunning;

        static Type tLightsMgr;
        static PropertyInfo pLightsMgrInstance;
        static MethodInfo mGetSegmentLights;
        static Type tSegLights;
        static MethodInfo mGetCustomLight;
        static Type tSegLight;
        static PropertyInfo pLightLeft, pLightMain, pLightRight;
        static PropertyInfo pPedState;

        static Type tOptions;
        static PropertyInfo pOptionsInstance;
        static FieldInfo fTimedLightsEnabled;

        static object simsArray;
        static int simsEpoch = -1000;

        static void TryInit()
        {
            if (Ready) return;
            int fc = Time.frameCount;
            if (initTried && fc - lastInitAttemptFrame < 240) return;
            lastInitAttemptFrame = fc;
            initTried = true;
            try
            {
                tSimMgr = FindType("TrafficManager.Manager.Impl.TrafficLightSimulationManager");
                tLightsMgr = FindType("TrafficManager.Manager.Impl.CustomSegmentLightsManager");
                if (tSimMgr == null || tLightsMgr == null)
                {
                    Fail("TM:PE assemblies not found yet");
                    return;
                }
                fSimMgrInstance = tSimMgr.GetField("Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy);
                pSimsArray = tSimMgr.GetProperty("TrafficLightSimulations", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy);
                Type tSim = FindType("TrafficManager.TrafficLight.Impl.TrafficLightSimulation");
                mIsSimRunning = tSim != null ? tSim.GetMethod("IsSimulationRunning", BindingFlags.Public | BindingFlags.Instance) : null;

                pLightsMgrInstance = tLightsMgr.GetProperty("Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy);
                FieldInfo fLightsMgrInstance = tLightsMgr.GetField("Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy);
                lightsMgrInstanceField = fLightsMgrInstance;

                MethodInfo[] gsl = tLightsMgr.GetMethods(BindingFlags.Public | BindingFlags.Instance);
                for (int i = 0; i < gsl.Length; i++)
                {
                    if (gsl[i].Name == "GetSegmentLights" && gsl[i].GetParameters().Length == 4) { mGetSegmentLights = gsl[i]; break; }
                }
                tSegLights = FindType("TrafficManager.TrafficLight.Impl.CustomSegmentLights");
                tSegLight = FindType("TrafficManager.TrafficLight.Impl.CustomSegmentLight");
                if (tSegLights != null)
                {
                    pPedState = tSegLights.GetProperty("PedestrianLightState", BindingFlags.Public | BindingFlags.Instance);
                    MethodInfo[] gcl = tSegLights.GetMethods(BindingFlags.Public | BindingFlags.Instance);
                    for (int i = 0; i < gcl.Length; i++)
                    {
                        if (gcl[i].Name == "GetCustomLight" && gcl[i].GetParameters().Length == 1 && gcl[i].GetParameters()[0].ParameterType == typeof(byte))
                        { mGetCustomLight = gcl[i]; break; }
                    }
                }
                if (tSegLight != null)
                {
                    pLightLeft = tSegLight.GetProperty("LightLeft", BindingFlags.Public | BindingFlags.Instance);
                    pLightMain = tSegLight.GetProperty("LightMain", BindingFlags.Public | BindingFlags.Instance);
                    pLightRight = tSegLight.GetProperty("LightRight", BindingFlags.Public | BindingFlags.Instance);
                }
                tOptions = FindType("TrafficManager.State.SavedGameOptions");
                if (tOptions != null)
                {
                    pOptionsInstance = tOptions.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
                    fTimedLightsEnabled = tOptions.GetField("timedLightsEnabled", BindingFlags.Public | BindingFlags.Instance);
                }

                if (fSimMgrInstance == null || pSimsArray == null || mIsSimRunning == null ||
                    (pLightsMgrInstance == null && lightsMgrInstanceField == null) || mGetSegmentLights == null ||
                    mGetCustomLight == null || pLightLeft == null || pLightMain == null || pLightRight == null)
                {
                    Fail("TM:PE members incomplete");
                    return;
                }
                Ready = true;
                ModLog.Write("TM:PE bridge ready");
            }
            catch (Exception e)
            {
                Fail("TM:PE init exception: " + e.Message);
            }
        }

        static FieldInfo lightsMgrInstanceField;

        static void Fail(string msg)
        {
            initFailCount++;
            if (initFailCount <= 3) ModLog.Write(msg);
        }

        static Type FindType(string fullName)
        {
            Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < asms.Length; i++)
            {
                try
                {
                    Type t = asms[i].GetType(fullName, false);
                    if (t != null) return t;
                }
                catch { }
            }
            return null;
        }

        static bool TimedLightsEnabled
        {
            get
            {
                if (tOptions == null || pOptionsInstance == null || fTimedLightsEnabled == null) return true;
                try
                {
                    object inst = pOptionsInstance.GetValue(null, null);
                    if (inst == null) return true;
                    return (bool)fTimedLightsEnabled.GetValue(inst);
                }
                catch { return true; }
            }
        }

        public static bool HasRunningSim(ushort node)
        {
            TryInit();
            if (!Ready) return false;
            int fc = Time.frameCount;
            int epoch = fc / 20;
            if (SignalSync.NodeSimEpoch[node] == epoch) return SignalSync.NodeSimRunning[node];
            bool running = false;
            try
            {
                if (epoch != simsEpoch || simsArray == null)
                {
                    object mgr = fSimMgrInstance.GetValue(null);
                    if (mgr == null) return false;
                    simsArray = pSimsArray.GetValue(mgr, null);
                    simsEpoch = epoch;
                    if (!TimedLightsEnabled) { SignalSync.NodeSimEpoch[node] = epoch; SignalSync.NodeSimRunning[node] = false; return false; }
                }
                Array arr = simsArray as Array;
                if (arr == null || node >= arr.Length) return false;
                object sim = arr.GetValue(node);
                running = (bool)mIsSimRunning.Invoke(sim, null);
            }
            catch { running = false; }
            SignalSync.NodeSimEpoch[node] = epoch;
            SignalSync.NodeSimRunning[node] = running;
            return running;
        }

        public static bool ReadStates(ushort segmentID, bool isStartNode, byte laneIndex, out byte left, out byte main, out byte right, out byte ped)
        {
            left = main = right = ped = 0;
            TryInit();
            if (!Ready) return false;
            int idx = segmentID * 2 + (isStartNode ? 0 : 1);
            int epoch = Time.frameCount / 2;
            SignalSync.EndState st = SignalSync.StateCache[idx];
            if (st.Epoch == epoch && st.LaneIdx == laneIndex)
            {
                left = st.Left; main = st.Main; right = st.Right; ped = st.Ped;
                return true;
            }
            try
            {
                object mgr = (pLightsMgrInstance != null)
                    ? pLightsMgrInstance.GetValue(null, null)
                    : lightsMgrInstanceField.GetValue(null);
                if (mgr == null) return false;
                object lights = mGetSegmentLights.Invoke(mgr, new object[] { segmentID, isStartNode, false, RoadBaseAI.TrafficLightState.Red });
                if (lights == null) return false;
                object light = mGetCustomLight.Invoke(lights, new object[] { laneIndex });
                if (light == null) return false;
                left = (byte)(RoadBaseAI.TrafficLightState)pLightLeft.GetValue(light, null);
                main = (byte)(RoadBaseAI.TrafficLightState)pLightMain.GetValue(light, null);
                right = (byte)(RoadBaseAI.TrafficLightState)pLightRight.GetValue(light, null);
                object pv = pPedState.GetValue(lights, null);
                ped = (byte)(pv == null ? RoadBaseAI.TrafficLightState.Green : (RoadBaseAI.TrafficLightState)pv);
                st.Epoch = epoch; st.LaneIdx = laneIndex; st.Left = left; st.Main = main; st.Right = right; st.Ped = ped;
                SignalSync.StateCache[idx] = st;
                return true;
            }
            catch { return false; }
        }
    }
}

