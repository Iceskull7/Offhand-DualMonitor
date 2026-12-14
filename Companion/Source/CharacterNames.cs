using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Offhand.Companion
{
    internal static class CharacterNames
    {
        internal const int MaximumNameLength = 64;
        private const string Prefix = "MultiboxCharacter.";
        private const string GameTitle = @"(?:World of Warcraft|WoW)(?: Classic(?: Era)?)?";
        private const string Separator = @"\s+[-–—]\s+";
        private static readonly Regex NamedTitle = new Regex(@"^(?:" + GameTitle + Separator + @"(?<name>.+?)|(?<name>.+?)" + Separator + GameTitle + ")$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex GenericEdition = new Regex(@"^(?:(?:World of Warcraft|WoW)(?:\s*[:–—-]\s*|\s+))?(?:Classic(?: Era)?|Retail|PTR|Beta|Anniversary|Hardcore|Season of Discovery|Burning Crusade(?: Classic)?|The Burning Crusade(?: Classic)?|Wrath of the Lich King(?: Classic)?|Cataclysm(?: Classic)?|Mists of Pandaria(?: Classic)?|The War Within|Midnight|Forever)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        internal static bool IsLabel(string text, int limit)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > limit) return false;
            foreach (char c in text)
                if (char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format
                    || c == '\u2028' || c == '\u2029') return false;
            return true;
        }

        private static bool IsGeneric(string text, string processName)
        {
            string caption = text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? text.Substring(0, text.Length - 4) : text;
            if (caption.Equals(processName, StringComparison.OrdinalIgnoreCase)
                || caption.Equals("World of Warcraft", StringComparison.OrdinalIgnoreCase)
                || caption.Equals("Project Ascension", StringComparison.OrdinalIgnoreCase)
                || caption == "魔兽世界" || caption == "魔獸世界" || caption == "월드 오브 워크래프트"
                || GenericEdition.IsMatch(caption)) return true;
            return Array.Exists(WoWClientWindow.ProcessNames,
                name => string.Equals(caption, name, StringComparison.OrdinalIgnoreCase));
        }

        internal static string FromTitle(string title, string processName)
        {
            if (!IsLabel(title, 256)) return "";
            string label = title.Trim();
            if (IsGeneric(label, processName)) return "";
            Match match = NamedTitle.Match(label);
            if (match.Success) label = match.Groups["name"].Value.Trim();
            if (!IsLabel(label, 128) || IsGeneric(label, processName)) return "";
            return label;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetWindowTextW(IntPtr window, StringBuilder caption, int capacity);

        internal static WoWClientWindow ReadClient(Process process)
        {
            string processName = process.ProcessName;
            bool? wrathWindow = WoWClientWindow.MatchWrathWindow(processName,
                string.Equals(processName, "Wow", StringComparison.OrdinalIgnoreCase) ? ProcessPathResolver.Get(process) : null);
            IntPtr gameWindow;
            return ReadClient(process, wrathWindow, out gameWindow);
        }

        internal static WoWClientWindow ReadClient(Process process, bool? wrathWindow, out IntPtr gameWindow)
        {
            gameWindow = IntPtr.Zero;
            string processName = process.ProcessName;
            if (!Array.Exists(WoWClientWindow.ProcessNames,
                name => string.Equals(name, processName, StringComparison.OrdinalIgnoreCase))) return null;
            // Windows can return an overlay as the main window for Wrath and Ascension.
            gameWindow = NativeMethods.GameWindowHandle(process, wrathWindow == true);
            uint owner;
            if (gameWindow == IntPtr.Zero || NativeMethods.GetWindowThreadProcessId(gameWindow, out owner) == 0
                || owner != process.Id) return null;
            var caption = new StringBuilder(258);
            int length = GetWindowTextW(gameWindow, caption, caption.Capacity);
            var client = new WoWClientWindow(process.Id, process.StartTime.ToUniversalTime().Ticks,
                gameWindow, length > 0 && length <= 256 ? caption.ToString() : "", processName, wrathWindow);
            return CompanionForm.IsLiveClient(process, client) ? client : null;
        }

        private static string Key(WoWClientWindow client)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}{1}.{2}.{3:X}", Prefix, client.Pid, client.StartedUtcTicks, client.Handle.ToInt64());
        }

        internal static void Assign(WoWClientWindow client, string name, IDictionary<string, string> settings)
        {
            if (client == null || client.Pid <= 0 || client.StartedUtcTicks <= 0 || client.Handle == IntPtr.Zero)
                throw new InvalidOperationException("Choose a running WoW window.");
            string key = Key(client);
            if (string.IsNullOrEmpty(name) || name.Trim(' ').Length == 0) { settings.Remove(key); return; }
            if (!IsLabel(name, MaximumNameLength))
                throw new ArgumentException("Enter a single-line name of up to " + MaximumNameLength + " characters.");
            settings[key] = Json.Serialize(new string[] { client.TitleCharacterName, name.Trim() });
        }

        private static bool TryRecord(string value, out string baseline, out string name)
        {
            baseline = name = "";
            if (string.IsNullOrEmpty(value) || value.Length > 2048) return false;
            try
            {
                var fields = Json.DeserializeObject(value) as object[];
                if (fields == null || fields.Length != 2) return false;
                string originalTitle = fields[0] as string, assignedName = fields[1] as string;
                if (originalTitle == null || (originalTitle.Length != 0 && !IsLabel(originalTitle, 128))
                    || !IsLabel(assignedName, MaximumNameLength)) return false;
                baseline = originalTitle;
                name = assignedName;
                return true;
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        // A missing window can be transient. Only discard an absent record when a
        // complete process enumeration proved its PID gone or a live identity replaced it.
        internal static bool Apply(IList<WoWClientWindow> clients, IDictionary<string, string> settings,
            ISet<int> observedProcesses = null)
        {
            var liveKeys = new Dictionary<string, WoWClientWindow>();
            var livePids = new HashSet<int>();
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var client in clients)
            {
                liveKeys[Key(client)] = client;
                livePids.Add(client.Pid);
                client.AssignedCharacterName = "";
            }
            var invalid = new List<string>();
            foreach (var pair in settings)
            {
                if (!pair.Key.StartsWith(Prefix, StringComparison.Ordinal)) continue;
                string[] identity = pair.Key.Substring(Prefix.Length).Split('.');
                int pid; long started; ulong handle;
                string baseline, name;
                if (identity.Length != 3 || !int.TryParse(identity[0], NumberStyles.None, CultureInfo.InvariantCulture, out pid) || pid <= 0
                    || !long.TryParse(identity[1], NumberStyles.None, CultureInfo.InvariantCulture, out started) || started <= 0
                    || !ulong.TryParse(identity[2], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out handle) || handle == 0
                    || !TryRecord(pair.Value, out baseline, out name))
                { invalid.Add(pair.Key); continue; }
                WoWClientWindow client;
                if (liveKeys.TryGetValue(pair.Key, out client))
                {
                    if (string.Equals(baseline, client.TitleCharacterName, StringComparison.OrdinalIgnoreCase))
                        client.AssignedCharacterName = name;
                    // A temporarily unreadable caption cannot establish that the character changed.
                    else if (client.Title.Length != 0) invalid.Add(pair.Key);
                }
                else if (livePids.Contains(pid) || (observedProcesses != null && !observedProcesses.Contains(pid)))
                    invalid.Add(pair.Key);
            }
            foreach (string key in invalid) settings.Remove(key);
            foreach (var client in clients)
            {
                int count;
                counts.TryGetValue(client.CharacterLabel, out count);
                counts[client.CharacterLabel] = count + 1;
            }
            foreach (var client in clients) client.DuplicateLabel = counts[client.CharacterLabel] > 1;
            return invalid.Count != 0;
        }
    }

    public partial class CompanionForm
    {
        private bool characterNamesNeedSave;

        internal void SetClientCharacterName(WoWClientWindow client, string name)
        {
            int count;
            var live = client == null ? null : DiscoverClients(out count).Find(client.SameWindow);
            using (var process = OpenLiveClient(live))
            {
                if (process == null) throw new InvalidOperationException("This WoW window has closed or changed. Choose a running client again.");
                if (!string.Equals(client.TitleCharacterName, live.TitleCharacterName, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The window title changed. Check the current character before naming this window.");
                var next = new Dictionary<string, string>(appSettings);
                CharacterNames.Assign(live, name, next);
                PreferenceFile.Write(configPath, next);
                appSettings = next;
                characterNamesNeedSave = false;
            }
            bool any;
            RefreshClientSelection(out any);
        }
    }
}
