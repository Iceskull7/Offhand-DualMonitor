using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Offhand.Companion
{
    // Local persisted data and geometry adapters only. Native Apply continues
    // through the existing capability check and rollback transaction.
    internal static class WorkspaceLayoutSettings
    {
        internal const string EnabledKey = "WorkspaceLayoutEnabled";
        internal const string DocumentKey = "WorkspaceLayoutV1";
        internal const string FallbackKey = "WorkspaceLayoutFallbackV1";
        internal const int MaximumDocumentBytes = 16384;
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 32768, RecursionLimit = 16 };

        private static void Require(bool condition, string reason)
        { if (!condition) throw new InvalidOperationException(reason); }
        internal static bool Enabled(IDictionary<string,string> settings)
        { string value; return settings.TryGetValue(EnabledKey, out value) && string.Equals(value,"True",StringComparison.OrdinalIgnoreCase); }
        internal static bool IsSetting(string key)
        { return key == EnabledKey || key == DocumentKey || key == FallbackKey; }
        internal static bool IsWorkspaceRegionSetting(string key)
        {
            return Regex.IsMatch(key, @"\AWorkspaceRegion(?:sEnabled|Version|Count|[1-3](?:Id|Identity|MonitorWidth|MonitorHeight|X|Y|Width|Height))\z");
        }
        internal static bool LegacyKey(string key)
        {
            return IsWorkspaceRegionSetting(key) || Regex.IsMatch(key,@"\A(?:WorkspacePrimary|MainhandIdentity|MainhandDevice|DisplayIdentityVersion|MonitorIdentities|MonitorDevices|Monitors|SingleDisplaySplit|SingleGameSide|Partial(?:SpanEnabled|DisplayIdentity|MonitorWidth|MonitorHeight|Edge|GameSide|Width|WorkspaceWidth)|Secondary(?:AreaEnabled|AreaIdentity|AreaX|AreaY|AreaWidth|AreaHeight|MonitorWidth|MonitorHeight)|WorkspaceProfileID|WorkspaceProfileName)\z");
        }
        private static Dictionary<string,object> Object(object value, params string[] keys)
        {
            var result=value as Dictionary<string,object>;
            Require(result!=null && result.Count==keys.Length,"Incomplete or unsupported layout data.");
            foreach(string key in keys) Require(result.ContainsKey(key),"Incomplete or unsupported layout data.");
            return result;
        }
        private static int Integer(Dictionary<string,object> value,string key)
        { Require(value[key] is int,"Layout dimensions must be whole 32-bit pixels."); return (int)value[key]; }
        private static string Text(Dictionary<string,object> value,string key)
        { Require(value[key] is string,"Invalid layout text."); return (string)value[key]; }
        private static object[] Array(object value,int maximum)
        { var result=value as object[]; Require(result!=null && result.Length>0 && result.Length<=maximum,"Invalid layout collection."); return result; }
        private static object RegionData(WorkspaceLayoutRegion region)
        {
            return new Dictionary<string,object>{{"id",region.Id},{"displayRole",region.DisplayRole},
                {"x",region.Bounds.X},{"y",region.Bounds.Y},{"width",region.Bounds.Width},{"height",region.Bounds.Height}};
        }
        private static WorkspaceLayoutRegion ReadRegion(object value)
        {
            var data=Object(value,"id","displayRole","x","y","width","height");
            return new WorkspaceLayoutRegion{Id=Text(data,"id"),DisplayRole=Text(data,"displayRole"),
                Bounds=new Rectangle(Integer(data,"x"),Integer(data,"y"),Integer(data,"width"),Integer(data,"height"))};
        }
        internal static string Encode(WorkspaceLayoutDocument document,IList<MonitorSelection.Display> displays)
        {
            WorkspaceLayoutPlanner.Resolve(document,displays);
            var regions=new List<object>();foreach(var region in document.Workspaces)regions.Add(RegionData(region));
            var monitors=new List<object>();foreach(var monitor in document.Displays)monitors.Add(new Dictionary<string,object>{
                {"role",monitor.Role},{"stableId",displays[MonitorSelection.FindDisplay(displays,monitor.StableId,null)].StableId},{"width",monitor.Resolution.Width},{"height",monitor.Resolution.Height}});
            string text=Json.Serialize(new Dictionary<string,object>{{"version",document.Version},{"id",document.Id},{"name",document.Name},
                {"primaryWorkspaceId",document.PrimaryWorkspaceId},{"game",RegionData(document.Game)},{"workspaces",regions},{"displays",monitors}});
            Require(Encoding.UTF8.GetByteCount(text)<=MaximumDocumentBytes,"The layout document is too large.");return text;
        }
        internal static WorkspaceLayoutDocument Decode(string text)
        {
            Require(text!=null && text.Length<=MaximumDocumentBytes && Encoding.UTF8.GetByteCount(text)<=MaximumDocumentBytes,"The layout document is missing or too large.");
            try {
                var data=Object(Json.DeserializeObject(text),"version","id","name","primaryWorkspaceId","game","workspaces","displays");
                Require(Integer(data,"version")==WorkspaceLayoutDocument.CurrentVersion,"Unsupported layout document version; the existing value was retained.");
                var document=new WorkspaceLayoutDocument{Id=Text(data,"id"),Name=Text(data,"name"),PrimaryWorkspaceId=Text(data,"primaryWorkspaceId"),Game=ReadRegion(data["game"])};
                foreach(var region in Array(data["workspaces"],WorkspaceLayoutPlanner.MaximumWorkspaces))document.Workspaces.Add(ReadRegion(region));
                foreach(var raw in Array(data["displays"],WorkspaceLayoutPlanner.MaximumDisplays)) {
                    var display=Object(raw,"role","stableId","width","height");
                    document.Displays.Add(new WorkspaceLayoutBinding{Role=Text(display,"role"),StableId=Text(display,"stableId"),
                        Resolution=new Size(Integer(display,"width"),Integer(display,"height"))});
                }
                return document;
            } catch(ArgumentException) {throw new InvalidOperationException("Saved flexible layout data could not be read. The existing value was retained.");}
        }
        internal static WorkspaceLayoutDocument Read(IDictionary<string,string> settings)
        { string text;Require(settings.TryGetValue(DocumentKey,out text),"A flexible layout document is missing.");return Decode(text); }
        private static Dictionary<string,string> ReadFallback(string text)
        {
            Require(text!=null && text.Length<=32768,"The saved fallback layout is missing or too large.");
            try {
                var data=Json.DeserializeObject(text) as Dictionary<string,object>;
                Require(data!=null && data.Count<=64,"Invalid fallback layout.");
                var result=new Dictionary<string,string>();
                foreach(var pair in data) {
                    Require(LegacyKey(pair.Key) && pair.Value is string && ((string)pair.Value).Length<=4096,"Unsupported fallback layout data; the existing value was retained.");
                    result[pair.Key]=(string)pair.Value;
                }
                return result;
            } catch(ArgumentException) {throw new InvalidOperationException("The fallback layout could not be read. Existing settings were retained.");}
        }
        internal static Dictionary<string,string> Save(IDictionary<string,string> current,WorkspaceLayoutDocument document,IList<MonitorSelection.Display> displays)
        {
            var resolved=WorkspaceLayoutPlanner.Resolve(document,displays);string encoded=Encode(document,displays);
            string existingDocument;if(current.TryGetValue(DocumentKey,out existingDocument))Decode(existingDocument);
            var result=new Dictionary<string,string>(current);string fallback;
            if(current.TryGetValue(FallbackKey,out fallback))ReadFallback(fallback);
            if(!Enabled(current)) {
                var original=new Dictionary<string,string>();foreach(var pair in current)if(LegacyKey(pair.Key))original[pair.Key]=pair.Value;
                result[FallbackKey]=Json.Serialize(original);
                ReadFallback(result[FallbackKey]);
            } else Require(result.ContainsKey(FallbackKey),"The previous layout snapshot is missing; retain the current preferences and use Restore Window.");
            result[EnabledKey]="True";result[DocumentKey]=encoded;result["AutoSpan"]="False";
            result["WorkspaceRegionsEnabled"]="False";result["PartialSpanEnabled"]="False";result["SecondaryAreaEnabled"]="False";result["SingleDisplaySplit"]="False";
            var identities=new List<string>();var devices=new List<string>();var indices=new List<string>();
            foreach(int index in resolved.DisplayIndices){identities.Add(displays[index].StableId);devices.Add(displays[index].DeviceName);indices.Add(index.ToString());}
            result["DisplayIdentityVersion"]="2";result["MainhandIdentity"]=displays[resolved.Game.DisplayIndex].StableId;result["MainhandDevice"]=displays[resolved.Game.DisplayIndex].DeviceName;
            result["MonitorIdentities"]=string.Join("|",identities);result["MonitorDevices"]=string.Join("|",devices);result["Monitors"]=string.Join(",",indices);
            result["WorkspaceProfileID"]=document.Id;result["WorkspaceProfileName"]=document.Name;
            return result;
        }
        internal static Dictionary<string,string> Disable(IDictionary<string,string> current)
        {
            var result=new Dictionary<string,string>(current);
            if(Enabled(current)) {
                string text;Require(current.TryGetValue(FallbackKey,out text),"The previous layout snapshot is missing. Use Restore Window before changing modes.");
                var fallback=ReadFallback(text);
                foreach(string key in new List<string>(result.Keys))if(LegacyKey(key))result.Remove(key);
                foreach(var pair in fallback)result[pair.Key]=pair.Value;
            }
            result[EnabledKey]="False";result["AutoSpan"]="False";return result;
        }
        internal static MonitorSelection.Plan CreatePlan(IDictionary<string,string> settings,IList<MonitorSelection.Display> displays)
        {
            var document=Read(settings);var resolved=WorkspaceLayoutPlanner.Resolve(document,displays);
            var indices=new List<int>(resolved.DisplayIndices);var regions=new List<MonitorSelection.WorkspaceRegion>();
            MonitorSelection.WorkspaceRegion primary=null;
            foreach(var region in resolved.Workspaces){var value=new MonitorSelection.WorkspaceRegion{Id=region.Id,DisplayIndex=region.DisplayIndex,Bounds=region.Bounds};regions.Add(value);if(value.Id==resolved.PrimaryWorkspaceId)primary=value;}
            string id,name;settings.TryGetValue("WorkspaceProfileID",out id);settings.TryGetValue("WorkspaceProfileName",out name);
            if(id==null||!Regex.IsMatch(id,@"\A[a-f0-9]{32}\z")){id=null;name=null;}else name=WorkspacePlanProfiles.Name(name);
            return new MonitorSelection.Plan{FlexibleLayout=true,Indices=indices.ToArray(),MainhandIndex=resolved.Game.DisplayIndex,
                WorkspaceIndex=primary.DisplayIndex,SplitSingle=indices.Count==1,Bounds=resolved.Bounds,MainhandBounds=resolved.Game.Bounds,
                WorkspaceBounds=primary.Bounds,Workspaces=regions.ToArray(),PrimaryWorkspaceId=resolved.PrimaryWorkspaceId,WorkspaceProfileID=id,WorkspaceProfileName=name};
        }
    }
}

namespace Offhand.Companion
{
    using System.ComponentModel;
    using System.Diagnostics;
    using System.Runtime.InteropServices;

    internal enum MultiboxLayout { Grid, Rows, Columns }

    internal sealed class MultiboxWindows
    {
        private const int FrameMask = NativeMethods.WS_CAPTION | NativeMethods.WS_THICKFRAME;
        private const uint FrameFlags = NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED;

        private sealed class Snapshot
        {
            internal WoWClientWindow Client;
            internal NativeMethods.WINDOWPLACEMENT Placement;
            internal int Frame;
            internal bool FrameChanged;
        }

        // HWNDs can be reused. Each lookup also checks PID and process creation time.
        private readonly Dictionary<IntPtr, Snapshot> originals = new Dictionary<IntPtr, Snapshot>();

        internal static Rectangle[] Slots(Rectangle area, int count, MultiboxLayout layout)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            if (count == 0) return new Rectangle[0];
            int columns;
            switch (layout)
            {
                case MultiboxLayout.Rows: columns = 1; break;
                case MultiboxLayout.Columns: columns = count; break;
                case MultiboxLayout.Grid: columns = (int)Math.Ceiling(Math.Sqrt(count)); break;
                default: throw new ArgumentOutOfRangeException("layout");
            }
            int rows = 1 + (count - 1) / columns;
            if (columns > area.Width || rows > area.Height)
                throw new InvalidOperationException("The selected work area is too small for this layout.");

            var slots = new Rectangle[count];
            for (int i = 0; i < count; i++)
            {
                int row = i / columns, column = i % columns;
                int inRow = Math.Min(columns, count - row * columns);
                int left = area.Left + (int)((long)area.Width * column / inRow);
                int right = area.Left + (int)((long)area.Width * (column + 1) / inRow);
                int top = area.Top + (int)((long)area.Height * row / rows);
                int bottom = area.Top + (int)((long)area.Height * (row + 1) / rows);
                slots[i] = Rectangle.FromLTRB(left, top, right, bottom);
            }
            return slots;
        }

        private static Snapshot Capture(WoWClientWindow client)
        {
            var placement = new NativeMethods.WINDOWPLACEMENT();
            placement.length = Marshal.SizeOf(typeof(NativeMethods.WINDOWPLACEMENT));
            if (!NativeMethods.GetWindowPlacement(client.Handle, ref placement))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not read the WoW window placement.");
            return new Snapshot { Client = client, Placement = placement,
                Frame = ReadStyle(client.Handle) & FrameMask };
        }

        private static int ReadStyle(IntPtr window)
        {
            // GWL_STYLE is a 32-bit value on both Win32 and Win64.
            NativeMethods.SetLastError(0);
            int style = NativeMethods.GetWindowLong(window, NativeMethods.GWL_STYLE);
            if (style == 0)
            {
                int error = Marshal.GetLastWin32Error();
                if (error != 0) throw new Win32Exception(error, "Could not read the WoW window style.");
            }
            return style;
        }

        private static void SetFrame(IntPtr window, int frame)
        {
            int style = ReadStyle(window);
            int next = (style & ~FrameMask) | frame;
            if (style == next) return;
            NativeMethods.SetLastError(0);
            if (NativeMethods.SetWindowLong(window, NativeMethods.GWL_STYLE, next) == 0)
            {
                int error = Marshal.GetLastWin32Error();
                if (error != 0) throw new Win32Exception(error, "Windows refused the title bar change.");
            }
        }

        internal bool HasChanges(WoWClientWindow client)
        {
            Snapshot snapshot;
            return client != null && originals.TryGetValue(client.Handle, out snapshot) && snapshot.Client.SameWindow(client);
        }

        internal void Apply(WoWClientWindow primary, WoWClientWindow secondary, Rectangle bounds, bool removeTitleBars)
        {
            if (primary == null || secondary == null || primary.Pid == secondary.Pid)
                throw new InvalidOperationException("Select a main client and a different secondary client.");
            if (bounds.Width < 1 || bounds.Height < 1)
                throw new ArgumentOutOfRangeException("bounds");

            using (Process main = CompanionForm.OpenLiveClient(primary))
            using (Process other = CompanionForm.OpenLiveClient(secondary))
            {
                if (main == null || other == null)
                    throw new InvalidOperationException("A WoW window has closed or changed. Refresh the client list.");
                IntPtr window = secondary.Handle;
                if (NativeMethods.IsHungAppWindow(window))
                    throw new InvalidOperationException("The secondary WoW window is not responding.");
                var before = Capture(secondary);
                bool wasManaged = HasChanges(secondary);
                var original = wasManaged ? originals[window] : before;
                originals[window] = original;

                try
                {
                    if (NativeMethods.IsIconic(window) || NativeMethods.IsZoomed(window))
                    {
                        var normal = before.Placement;
                        normal.flags = 0;
                        normal.showCmd = 4; // SW_SHOWNOACTIVATE
                        if (!NativeMethods.SetWindowPlacement(window, ref normal))
                            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not restore the window for tiling.");
                    }
                    int frame = removeTitleBars ? 0 : (original.FrameChanged ? original.Frame : before.Frame);
                    if (frame != before.Frame)
                    {
                        SetFrame(window, frame);
                        original.FrameChanged = true;
                    }
                    if (!NativeMethods.SetWindowPos(window, IntPtr.Zero, bounds.X, bounds.Y,
                        bounds.Width, bounds.Height, FrameFlags))
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows refused the requested layout.");
                    NativeMethods.RECT actual;
                    if (!NativeMethods.GetWindowRect(window, out actual) || actual.Left != bounds.Left
                        || actual.Top != bounds.Top || actual.Width != bounds.Width || actual.Height != bounds.Height
                        || (ReadStyle(window) & FrameMask) != frame)
                        throw new InvalidOperationException("WoW did not accept the requested window size, position or title bar.");
                }
                catch (Exception failure)
                {
                    try
                    {
                        RestoreSnapshot(before, true);
                        if (!wasManaged) originals.Remove(window);
                    }
                    catch (Exception rollback)
                    {
                        throw new InvalidOperationException(failure.Message + " Restoring the previous placement also failed: " + rollback.Message, failure);
                    }
                    throw;
                }
            }
        }

        private static void RestoreSnapshot(Snapshot state, bool restoreFrame)
        {
            using (Process process = CompanionForm.OpenLiveClient(state.Client))
            {
                if (process == null) return; // The original window no longer exists.
                IntPtr window = state.Client.Handle;
                if (NativeMethods.IsHungAppWindow(window))
                    throw new InvalidOperationException("The WoW window is not responding.");
                if (restoreFrame)
                {
                    SetFrame(window, state.Frame);
                    const uint noSizeOrMove = 0x0001 | 0x0002;
                    if (!NativeMethods.SetWindowPos(window, IntPtr.Zero, 0, 0, 0, 0, FrameFlags | noSizeOrMove))
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not refresh the original title bar.");
                }
                var placement = state.Placement;
                if (!NativeMethods.SetWindowPlacement(window, ref placement))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not restore the original placement.");
            }
        }

        internal void Restore(WoWClientWindow client)
        {
            if (!HasChanges(client)) return;
            var state = originals[client.Handle];
            RestoreSnapshot(state, state.FrameChanged);
            originals.Remove(client.Handle);
        }

        internal void RestoreAll()
        {
            var failures = new List<string>();
            foreach (var state in new List<Snapshot>(originals.Values))
            {
                try { Restore(state.Client); }
                catch (Exception error) { failures.Add(state.Client + ": " + error.Message); }
            }
            if (failures.Count != 0) throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
        }

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        private static extern bool GetTracking(uint action, uint parameter, out int enabled, uint flags);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        private static extern bool SetTracking(uint action, uint parameter, IntPtr enabled, uint flags);

        internal static bool ReadHover()
        {
            int enabled;
            if (!GetTracking(0x1000, 0, out enabled, 0)) // SPI_GETACTIVEWINDOWTRACKING
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not read Windows hover activation.");
            return enabled != 0;
        }

        internal static void SetHover(bool enabled)
        {
            if (ReadHover() == enabled) return;
            // Windows takes a BOOL value in pvParam for SPI_SETACTIVEWINDOWTRACKING.
            // Persist only tracking; leave the user's raise-to-front and delay settings intact.
            if (!SetTracking(0x1001, 0, new IntPtr(enabled ? 1 : 0), 0x0001 | 0x0002))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows refused the hover activation change.");
            if (ReadHover() != enabled) throw new InvalidOperationException("Windows did not apply hover activation.");
        }
    }
}
