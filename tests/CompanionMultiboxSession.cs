using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Offhand.Companion
{
    internal static class CompanionMultiboxSessionTest
    {
        private const string Original = "v1|0|1|-1|-1|-1|-1|10|20|810|620|0|0|800|600|1|0";

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static WoWClientWindow Window(int id)
        {
            return new WoWClientWindow(id, 638555000000000000L + id, new IntPtr(id + 100), "WoW", "Wow");
        }

        private static void VerifyPersistence(string path)
        {
            const string own = "sessionA", foreign = "sessionB", keepKey = "MultiboxKeepLayoutOnExit";
            var live = Window(101);
            var waiting = Window(102);
            var closed = Window(103);
            var otherSession = Window(104);
            var invalid = Window(105);
            string liveKey = MultiboxWindows.OriginalKey(live), waitingKey = MultiboxWindows.OriginalKey(waiting);
            string closedKey = MultiboxWindows.OriginalKey(closed), foreignKey = MultiboxWindows.OriginalKey(otherSession);
            string invalidKey = MultiboxWindows.OriginalKey(invalid);
            var settings = new Dictionary<string, string> {
                { keepKey, "True" }, { "MultiboxOriginalHover", "1|30|0" },
                { liveKey, own + "|" + Original }, { waitingKey, own + "|" + Original },
                { closedKey, own + "|" + Original }, { foreignKey, foreign + "|" + Original },
                { invalidKey, own + "|invalid-original" }
            };
            PreferenceFile.Write(path, settings);
            byte[] initial = File.ReadAllBytes(path);
            var windows = new MultiboxWindows();
            var session = new MultiboxSession(windows, own);
            session.Read(settings, new WoWClientWindow[0], null);
            Check(session.HasPending && windows.ExportOriginals().Count == 0,
                "Incomplete discovery must preserve originals without touching any windows.");
            session.Read(settings, new[] { live, otherSession, invalid },
                new HashSet<int> { live.Pid, waiting.Pid, otherSession.Pid, invalid.Pid });
            Check(windows.HasChanges(live), "The matching live window must recover its original placement.");
            Check(!windows.HasChanges(waiting) && !windows.HasChanges(closed) && !windows.HasChanges(otherSession) && !windows.HasChanges(invalid),
                "Only a live window confirmed in the current session may be managed.");

            settings["UnrelatedPreference"] = "value\nwith newline";
            var beforeFailure = new Dictionary<string, string>(settings);
            bool failed = false;
            try { session.Write(path, settings, false); }
            catch (InvalidDataException) { failed = true; }
            Check(failed, "Multiline preference values cannot be published.");
            Check(settings.Count == beforeFailure.Count, "A failed save changed the settings count.");
            foreach (var pair in beforeFailure)
                Check(settings.ContainsKey(pair.Key) && settings[pair.Key] == pair.Value, "Failed write changed " + pair.Key);
            Check(File.ReadAllBytes(path).SequenceEqual(initial),
                "A failed write damaged the last published settings.");

            settings.Remove("UnrelatedPreference");
            session.Write(path, settings, true);
            var saved = PreferenceFile.Read(path);
            Check(saved[liveKey] == own + "|" + Original, "Retry lost the active baseline.");
            Check(saved[waitingKey] == own + "|" + Original, "Temporary absence of an HWND discarded the original.");
            Check(!saved.ContainsKey(closedKey) && !saved.ContainsKey(invalidKey), "A stale or invalid original was retained.");
            Check(saved[foreignKey] == foreign + "|" + Original, "Another session's original was changed.");
            Check(saved["MultiboxOriginalHover"] == "1|30|0", "Saving window placement modified hover preferences.");

            var reopened = new MultiboxWindows();
            var next = new MultiboxSession(reopened, own);
            next.Read(saved, new[] { waiting }, new HashSet<int> { waiting.Pid });
            Check(reopened.HasChanges(waiting), "The waiting client's original was lost before rediscovery.");
            Check(!reopened.HasChanges(live), "An exited client was imported after reopening.");
            reopened.ForgetOriginal(waitingKey);
            next.Read(saved, new[] { waiting }, new HashSet<int> { waiting.Pid });
            Check(!reopened.HasChanges(waiting), "Polling reattached a consumed original before its cleanup write.");
            next.Write(path, saved, true);
            Check(!PreferenceFile.Read(path).ContainsKey(waitingKey), "The consumed original must be removed from disk.");
            Console.WriteLine("PASS: live, pending, expired and foreign originals, unrelated settings, failed save and retry.");
        }

        public static int Main()
        {
            string directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "Offhand-session-" +
                Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                VerifyPersistence(Path.Combine(directory, "preferences.ini"));
                return 0;
            }
            finally { Directory.Delete(directory, true); }
        }
    }
}
