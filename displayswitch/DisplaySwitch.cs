// DisplaySwitch — apply a whole monitor layout atomically via the Windows
// CCD API (QueryDisplayConfig / SetDisplayConfig).
//
// Monitors are identified by their EDID "short ID" (manufacturer + product,
// e.g. DELA1E4), which never changes. Nothing here depends on \\.\DISPLAYn
// numbers or adapter LUIDs, both of which Windows reshuffles across reboots
// and driver events. The configuration is rebuilt from scratch on every call.
//
// Usage:
//   DisplaySwitch.exe list
//   DisplaySwitch.exe apply ID:WxH@HZ,X,Y [ID:WxH@HZ,X,Y ...]
//       First monitor = primary (must be at 0,0). Every connected monitor
//       not listed is turned off.
//       e.g. apply DELA1E4:3440x1440@175,0,0 DELA0B2:1920x1080@60,-1920,0
//
// Exit codes: 0 = applied and verified, 2 = bad arguments, 3 = a monitor is not
// connected, 10/11 = Windows rejected / result did not match, 12 = applied but
// a refresh rate was unavailable (screen works), 20 = timeout.
//
// Build (no SDK needed, csc ships with Windows):
//   %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /optimize /out:DisplaySwitch.exe DisplaySwitch.cs

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

static class DisplaySwitch
{
    // ---------------- CCD interop ----------------
    [StructLayout(LayoutKind.Sequential)] struct LUID { public uint Low; public int High; }
    [StructLayout(LayoutKind.Sequential)] struct RATIONAL { public uint Num; public uint Den; }

    [StructLayout(LayoutKind.Sequential)]
    struct PATH_SOURCE_INFO { public LUID adapterId; public uint id; public uint modeInfoIdx; public uint statusFlags; }

    [StructLayout(LayoutKind.Sequential)]
    struct PATH_TARGET_INFO
    {
        public LUID adapterId; public uint id; public uint modeInfoIdx;
        public uint outputTechnology; public uint rotation; public uint scaling;
        public RATIONAL refreshRate; public uint scanLineOrdering;
        public int targetAvailable; public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PATH_INFO { public PATH_SOURCE_INFO sourceInfo; public PATH_TARGET_INFO targetInfo; public uint flags; }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    struct MODE_INFO
    {
        [FieldOffset(0)] public uint infoType;          // 1 = source, 2 = target, 3 = desktop image
        [FieldOffset(4)] public uint id;
        [FieldOffset(8)] public LUID adapterId;
        // source mode
        [FieldOffset(16)] public uint srcWidth;
        [FieldOffset(20)] public uint srcHeight;
        [FieldOffset(24)] public uint srcPixelFormat;
        [FieldOffset(28)] public int srcX;
        [FieldOffset(32)] public int srcY;
        // target mode (DISPLAYCONFIG_VIDEO_SIGNAL_INFO)
        [FieldOffset(16)] public ulong tgtPixelRate;
        [FieldOffset(24)] public RATIONAL tgtHSync;
        [FieldOffset(32)] public RATIONAL tgtVSync;
        [FieldOffset(40)] public uint tgtActiveCx;
        [FieldOffset(44)] public uint tgtActiveCy;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct TARGET_DEVICE_NAME
    {
        public uint type; public uint size; public LUID adapterId; public uint id;
        public uint flags; public uint outputTechnology;
        public ushort edidManufactureId; public ushort edidProductCodeId; public uint connectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string monitorFriendlyDeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string monitorDevicePath;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SOURCE_DEVICE_NAME
    {
        public uint type; public uint size; public LUID adapterId; public uint id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string viewGdiDeviceName;
    }

    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPaths, out uint numModes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] PATH_INFO[] paths, ref uint numModes, [Out] MODE_INFO[] modes, IntPtr topologyId);
    [DllImport("user32.dll")] static extern int SetDisplayConfig(uint numPaths, [In] PATH_INFO[] paths, uint numModes, [In] MODE_INFO[] modes, uint flags);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref TARGET_DEVICE_NAME req);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SOURCE_DEVICE_NAME req);

    const uint QDC_ALL_PATHS = 0x1, QDC_ONLY_ACTIVE_PATHS = 0x2;
    const uint SDC_TOPOLOGY_SUPPLIED = 0x10, SDC_USE_SUPPLIED_DISPLAY_CONFIG = 0x20, SDC_VALIDATE = 0x40, SDC_APPLY = 0x80,
               SDC_SAVE_TO_DATABASE = 0x200, SDC_ALLOW_CHANGES = 0x400, SDC_ALLOW_PATH_ORDER_CHANGES = 0x2000;
    const uint PATH_ACTIVE = 0x1, MODE_IDX_INVALID = 0xFFFFFFFF;
    const uint ROTATION_IDENTITY = 1, SCALING_PREFERRED = 128, PIXELFORMAT_32BPP = 4;

    // ---------------- helpers ----------------
    static void Query(uint flags, out PATH_INFO[] paths, out MODE_INFO[] modes)
    {
        for (int attempt = 0; ; attempt++)
        {
            uint np, nm;
            int rc = GetDisplayConfigBufferSizes(flags, out np, out nm);
            if (rc != 0) throw new Exception("GetDisplayConfigBufferSizes failed: " + rc);
            paths = new PATH_INFO[np]; modes = new MODE_INFO[nm];
            rc = QueryDisplayConfig(flags, ref np, paths, ref nm, modes, IntPtr.Zero);
            if (rc == 122 /*ERROR_INSUFFICIENT_BUFFER*/ && attempt < 5) continue;   // topology changed mid-call
            if (rc != 0) throw new Exception("QueryDisplayConfig failed: " + rc);
            Array.Resize(ref paths, (int)np); Array.Resize(ref modes, (int)nm);
            return;
        }
    }

    static bool SameLuid(LUID a, LUID b) { return a.Low == b.Low && a.High == b.High; }

    static readonly Dictionary<string, TARGET_DEVICE_NAME> nameCache = new Dictionary<string, TARGET_DEVICE_NAME>();
    static TARGET_DEVICE_NAME TargetName(LUID adapter, uint id)
    {
        string key = adapter.Low + ":" + adapter.High + ":" + id;
        TARGET_DEVICE_NAME n;
        if (nameCache.TryGetValue(key, out n)) return n;
        n = new TARGET_DEVICE_NAME { type = 2, size = (uint)Marshal.SizeOf(typeof(TARGET_DEVICE_NAME)), adapterId = adapter, id = id };
        if (DisplayConfigGetDeviceInfo(ref n) != 0) n.monitorDevicePath = "";
        nameCache[key] = n;
        return n;
    }

    static string GdiName(LUID adapter, uint id)
    {
        var n = new SOURCE_DEVICE_NAME { type = 1, size = (uint)Marshal.SizeOf(typeof(SOURCE_DEVICE_NAME)), adapterId = adapter, id = id };
        return DisplayConfigGetDeviceInfo(ref n) == 0 ? n.viewGdiDeviceName : "?";
    }

    // EDID short ID, e.g. DELA1E4. Prefer the device path (\\?\DISPLAY#DELA1E4#...),
    // fall back to decoding the EDID manufacturer/product fields.
    static string ShortId(TARGET_DEVICE_NAME n)
    {
        var path = n.monitorDevicePath ?? "";
        var parts = path.Split('#');
        if (parts.Length >= 2 && parts[1].Length >= 7) return parts[1].ToUpperInvariant();
        if ((n.flags & 0x4) != 0) // edidIdsValid
        {
            int m = ((n.edidManufactureId & 0xFF) << 8) | (n.edidManufactureId >> 8);
            string mfg = new string(new[] { (char)('A' - 1 + ((m >> 10) & 31)), (char)('A' - 1 + ((m >> 5) & 31)), (char)('A' - 1 + (m & 31)) });
            return mfg + n.edidProductCodeId.ToString("X4");
        }
        return "";
    }

    static double Hz(RATIONAL r) { return r.Den == 0 ? 0 : (double)r.Num / r.Den; }

    class Want { public string Id; public uint W, H, Hz; public int X, Y; }

    class ActiveInfo { public string Id, Gdi, Name; public uint W, H; public int X, Y; public double Hz; public bool Primary; }

    static List<ActiveInfo> ActiveState()
    {
        PATH_INFO[] paths; MODE_INFO[] modes;
        Query(QDC_ONLY_ACTIVE_PATHS, out paths, out modes);
        var list = new List<ActiveInfo>();
        foreach (var p in paths)
        {
            if ((p.flags & PATH_ACTIVE) == 0) continue;
            var tn = TargetName(p.targetInfo.adapterId, p.targetInfo.id);
            var a = new ActiveInfo { Id = ShortId(tn), Name = tn.monitorFriendlyDeviceName, Gdi = GdiName(p.sourceInfo.adapterId, p.sourceInfo.id) };
            if (p.sourceInfo.modeInfoIdx < modes.Length)
            {
                var sm = modes[p.sourceInfo.modeInfoIdx];
                a.W = sm.srcWidth; a.H = sm.srcHeight; a.X = sm.srcX; a.Y = sm.srcY; a.Primary = sm.srcX == 0 && sm.srcY == 0;
            }
            if (p.targetInfo.modeInfoIdx < modes.Length) a.Hz = Hz(modes[p.targetInfo.modeInfoIdx].tgtVSync);
            else a.Hz = Hz(p.targetInfo.refreshRate);
            list.Add(a);
        }
        return list;
    }

    static string Describe(IEnumerable<ActiveInfo> s)
    {
        return string.Join(", ", s.Select(a => string.Format("{0}{1}@{2} {3}x{4}@{5:0.##} ({6},{7})",
            a.Id, a.Primary ? "*" : "", a.Gdi, a.W, a.H, a.Hz, a.X, a.Y)));
    }

    static bool Matches(List<Want> wants, List<ActiveInfo> state, out string why) { return Matches(wants, state, out why, true); }

    static bool Matches(List<Want> wants, List<ActiveInfo> state, out string why, bool checkHz)
    {
        why = "";
        if (state.Count != wants.Count) { why = "expected " + wants.Count + " active, got " + state.Count; return false; }
        foreach (var w in wants)
        {
            var a = state.FirstOrDefault(s => s.Id == w.Id);
            if (a == null) { why = w.Id + " not active"; return false; }
            if (a.W != w.W || a.H != w.H) { why = w.Id + " resolution " + a.W + "x" + a.H; return false; }
            if (a.X != w.X || a.Y != w.Y) { why = w.Id + " position " + a.X + "," + a.Y; return false; }
            if (checkHz && Math.Abs(a.Hz - w.Hz) > 1.5) { why = w.Id + " refresh " + a.Hz.ToString("0.##"); return false; }
        }
        return true;
    }

    // ---------------- commands ----------------
    static int List()
    {
        PATH_INFO[] paths; MODE_INFO[] modes;
        Query(QDC_ALL_PATHS, out paths, out modes);
        var seen = new HashSet<string>();
        Console.WriteLine("Connected monitors (Short ID — name):");
        foreach (var p in paths)
        {
            if (p.targetInfo.targetAvailable == 0) continue;
            var tn = TargetName(p.targetInfo.adapterId, p.targetInfo.id);
            var id = ShortId(tn);
            if (id == "" || !seen.Add(id)) continue;
            Console.WriteLine("  " + id + "  " + tn.monitorFriendlyDeviceName);
        }
        Console.WriteLine("Active: " + Describe(ActiveState()));
        return 0;
    }

    static int Apply(string[] specs)
    {
        var wants = new List<Want>();
        foreach (var s in specs)
        {
            // ID:WxH@HZ,X,Y
            try
            {
                var idRest = s.Split(new[] { ':' }, 2);
                var modePos = idRest[1].Split(',');
                var wh = modePos[0].Split('@')[0].Split('x');
                wants.Add(new Want
                {
                    Id = idRest[0].Trim().ToUpperInvariant(),
                    W = uint.Parse(wh[0]), H = uint.Parse(wh[1]), Hz = uint.Parse(modePos[0].Split('@')[1]),
                    X = int.Parse(modePos[1]), Y = int.Parse(modePos[2])
                });
            }
            catch { Console.WriteLine("Bad spec '" + s + "' (expected ID:WxH@HZ,X,Y)"); return 2; }
        }
        if (wants.Count == 0) { Console.WriteLine("No monitors given"); return 2; }
        if (wants[0].X != 0 || wants[0].Y != 0) { Console.WriteLine("First (primary) monitor must be at 0,0"); return 2; }

        Console.WriteLine("Before: " + Describe(ActiveState()));

        PATH_INFO[] all; MODE_INFO[] allModes;
        Query(QDC_ALL_PATHS, out all, out allModes);

        // Pick one path per wanted monitor. Keep a monitor's current (active)
        // path if it has one; otherwise take a free source on its adapter.
        var chosen = new List<PATH_INFO>();
        var chosenWant = new List<Want>();
        var usedSources = new HashSet<string>();
        Func<PATH_INFO, string> srcKey = p => p.sourceInfo.adapterId.Low + ":" + p.sourceInfo.adapterId.High + ":" + p.sourceInfo.id;
        Func<PATH_INFO, string> tgtKey = p => p.targetInfo.adapterId.Low + ":" + p.targetInfo.adapterId.High + ":" + p.targetInfo.id;
        var usedTargets = new HashSet<string>();

        foreach (var pass in new[] { true, false })          // pass 1: already-active paths, pass 2: new ones
        {
            foreach (var w in wants)
            {
                if (chosenWant.Contains(w)) continue;
                foreach (var p in all)
                {
                    if (p.targetInfo.targetAvailable == 0) continue;
                    if (pass && (p.flags & PATH_ACTIVE) == 0) continue;
                    if (ShortId(TargetName(p.targetInfo.adapterId, p.targetInfo.id)) != w.Id) continue;
                    if (usedSources.Contains(srcKey(p)) || usedTargets.Contains(tgtKey(p))) continue;
                    chosen.Add(p); chosenWant.Add(w);
                    usedSources.Add(srcKey(p)); usedTargets.Add(tgtKey(p));
                    break;
                }
            }
        }
        var missing = wants.Where(w => !chosenWant.Contains(w)).Select(w => w.Id).ToList();
        if (missing.Count > 0)
        {
            Console.WriteLine("Not connected / not found: " + string.Join(", ", missing));
            return 3;
        }

        // PHASE 1 — topology: which monitors are on. Uses SDC_TOPOLOGY_SUPPLIED,
        // the documented way to change topology: paths only, no modes; Windows
        // fills modes from its own database. Geometry is pinned in phase 2.
        int rc = 0;
        PATH_INFO[] act; MODE_INFO[] actModes;
        Query(QDC_ONLY_ACTIVE_PATHS, out act, out actModes);
        var activeIds = act.Select(p => ShortId(TargetName(p.targetInfo.adapterId, p.targetInfo.id))).ToList();
        bool topologyOk = activeIds.Count == wants.Count && wants.All(w => activeIds.Contains(w.Id));
        if (!topologyOk)
        {
            var tp = new PATH_INFO[chosen.Count];
            for (int i = 0; i < chosen.Count; i++)
            {
                var p = chosen[i];
                p.flags = PATH_ACTIVE;
                p.sourceInfo.modeInfoIdx = MODE_IDX_INVALID;
                p.targetInfo.modeInfoIdx = MODE_IDX_INVALID;
                p.sourceInfo.statusFlags = 0; p.targetInfo.statusFlags = 0;
                tp[i] = p;
            }
            rc = SetDisplayConfig((uint)tp.Length, tp, 0, null, SDC_TOPOLOGY_SUPPLIED | SDC_APPLY | SDC_ALLOW_PATH_ORDER_CHANGES);
            Console.WriteLine("Topology (supplied): " + rc + Err(rc));
            if (rc != 0)
            {
                // Fallback: full supplied config — live active paths, unwanted ones
                // flagged inactive, new ones appended with no modes.
                for (int i = 0; i < act.Length; i++)
                {
                    if (wants.Any(w => w.Id == activeIds[i])) continue;
                    act[i].flags = 0;
                    act[i].sourceInfo.modeInfoIdx = MODE_IDX_INVALID;
                    act[i].targetInfo.modeInfoIdx = MODE_IDX_INVALID;
                }
                var all2 = act.ToList();
                for (int i = 0; i < chosen.Count; i++)
                {
                    if ((chosen[i].flags & PATH_ACTIVE) != 0) continue;
                    var p = chosen[i]; p.flags = PATH_ACTIVE;
                    p.sourceInfo.modeInfoIdx = MODE_IDX_INVALID; p.targetInfo.modeInfoIdx = MODE_IDX_INVALID;
                    all2.Add(p);
                }
                var pa = all2.ToArray();
                rc = SetDisplayConfig((uint)pa.Length, pa, (uint)actModes.Length, actModes,
                    SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES | SDC_ALLOW_PATH_ORDER_CHANGES | SDC_APPLY | SDC_SAVE_TO_DATABASE);
                Console.WriteLine("Topology (full config): " + rc + Err(rc));
            }
            Thread.Sleep(1500);
        }

        // PHASE 2 — geometry: on the now-active config set resolution, position
        // (primary = the source at 0,0) and refresh rate for every monitor.
        rc = SetGeometry(wants, true);
        Console.WriteLine("Geometry: " + rc + Err(rc));
        if (rc != 0)
        {
            rc = SetGeometry(wants, false);
            Console.WriteLine("Geometry (positions only): " + rc + Err(rc));
        }

        // Exact refresh rates (e.g. 120 vs 119.88) can make Windows fall back to
        // a default rate. If so, fix rates in a second pass on the now-active
        // config by picking the matching target mode explicitly.
        string why = "";
        for (int i = 0; i < 20; i++)
        {
            Thread.Sleep(250);
            if (Matches(wants, ActiveState(), out why)) break;
        }
        if (!Matches(wants, ActiveState(), out why) && why.Contains("refresh"))
        {
            Console.WriteLine("Refresh mismatch (" + why + "), fixing rates...");
            FixRefresh(wants);
            for (int i = 0; i < 20; i++) { Thread.Sleep(250); if (Matches(wants, ActiveState(), out why)) break; }
        }

        var after = ActiveState();
        Console.WriteLine("After: " + Describe(after));
        if (Matches(wants, after, out why)) { Console.WriteLine("OK"); return 0; }
        string why2;
        if (Matches(wants, after, out why2, false))
        {
            // Right monitors on, right resolution/positions, but the requested
            // refresh rate isn't available right now (cable, TV input mode...).
            // The screen works — report it as a warning, not a failure.
            Console.WriteLine("OK-WARNING: " + why + " (requested rate not available)");
            return 12;
        }
        Console.WriteLine("MISMATCH: " + why);
        return rc != 0 ? 10 : 11;
    }

    static int SetGeometry(List<Want> wants, bool withRefresh)
    {
        PATH_INFO[] paths; MODE_INFO[] modes;
        Query(QDC_ONLY_ACTIVE_PATHS, out paths, out modes);
        for (int i = 0; i < paths.Length; i++)
        {
            var w = wants.FirstOrDefault(x => x.Id == ShortId(TargetName(paths[i].targetInfo.adapterId, paths[i].targetInfo.id)));
            if (w == null) continue;
            uint si = paths[i].sourceInfo.modeInfoIdx;
            if (si < modes.Length)
            {
                if (modes[si].srcWidth != w.W || modes[si].srcHeight != w.H)
                {
                    modes[si].srcWidth = w.W; modes[si].srcHeight = w.H;
                    paths[i].targetInfo.modeInfoIdx = MODE_IDX_INVALID;   // let Windows re-pick the signal mode
                }
                modes[si].srcX = w.X; modes[si].srcY = w.Y;
            }
            uint ti = paths[i].targetInfo.modeInfoIdx;
            if (withRefresh && (ti >= modes.Length || Math.Abs(Hz(modes[ti].tgtVSync) - w.Hz) > 1.5))
            {
                paths[i].targetInfo.modeInfoIdx = MODE_IDX_INVALID;
                paths[i].targetInfo.refreshRate = new RATIONAL { Num = w.Hz, Den = 1 };
            }
        }
        return SetDisplayConfig((uint)paths.Length, paths, (uint)modes.Length, modes,
            SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES | SDC_APPLY | SDC_SAVE_TO_DATABASE);
    }

    static void FixRefresh(List<Want> wants)
    {
        PATH_INFO[] paths; MODE_INFO[] modes;
        Query(QDC_ONLY_ACTIVE_PATHS, out paths, out modes);
        for (int i = 0; i < paths.Length; i++)
        {
            var w = wants.FirstOrDefault(x => x.Id == ShortId(TargetName(paths[i].targetInfo.adapterId, paths[i].targetInfo.id)));
            if (w == null) continue;
            paths[i].targetInfo.modeInfoIdx = MODE_IDX_INVALID;
            paths[i].targetInfo.refreshRate = new RATIONAL { Num = w.Hz, Den = 1 };
        }
        int rc = SetDisplayConfig((uint)paths.Length, paths, (uint)modes.Length, modes,
            SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES | SDC_APPLY | SDC_SAVE_TO_DATABASE);
        Console.WriteLine("Refresh pass: " + rc + Err(rc));
    }

    static string Err(int rc)
    {
        switch (rc)
        {
            case 0: return "";
            case 5: return " (ACCESS_DENIED: not on the active console desktop?)";
            case 31: return " (GEN_FAILURE)";
            case 50: return " (NOT_SUPPORTED)";
            case 87: return " (INVALID_PARAMETER)";
            case 1610: return " (BAD_CONFIGURATION)";
            default: return "";
        }
    }

    static int Main(string[] args)
    {
        // Watchdog: never hang the caller, whatever the display driver does.
        var watchdog = new Thread(() => { Thread.Sleep(45000); Console.WriteLine("TIMEOUT: gave up after 45s"); Console.Out.Flush(); Environment.Exit(20); });
        watchdog.IsBackground = true; watchdog.Start();
        try
        {
            if (args.Length >= 1 && args[0].Equals("list", StringComparison.OrdinalIgnoreCase)) return List();
            if (args.Length >= 2 && args[0].Equals("apply", StringComparison.OrdinalIgnoreCase)) return Apply(args.Skip(1).ToArray());
            Console.WriteLine("Usage: DisplaySwitch list | apply ID:WxH@HZ,X,Y ...   (first = primary at 0,0)");
            return 2;
        }
        catch (Exception e) { Console.WriteLine("ERROR: " + e.Message); return 1; }
    }
}
