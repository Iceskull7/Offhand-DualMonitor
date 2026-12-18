using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace Offhand.Companion
{
    internal static class ClientSelectionTest
    {
        private static int checks;

        private static void Check(bool value, string label)
        {
            if (!value) throw new Exception(label);
            checks++;
        }

        private static WoWClientWindow Client(int pid, long started, int handle, string title)
        {
            return new WoWClientWindow(pid, started, new IntPtr(handle), title, "Wow");
        }

        private sealed class TestWindow : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        internal static void ShowTestWindow()
        {
            using (var form = new TestWindow { Text = Environment.GetEnvironmentVariable("OFFHAND_FIXTURE_CLIENT_TITLE") ?? "World of Warcraft" })
                Application.Run(form);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--drain") >= 0) Thread.Sleep(3000);
        }

        private static WoWClientWindow StartWindow(System.Collections.Generic.List<Process> children, string processName, string executable = null, string title = null, bool drain = false)
        {
            var start = new ProcessStartInfo(executable ?? Assembly.GetExecutingAssembly().Location, drain ? "--test-client-window --drain" : "--test-client-window")
                { UseShellExecute = false, CreateNoWindow = true };
            if (title != null) start.EnvironmentVariables["OFFHAND_FIXTURE_CLIENT_TITLE"] = title;
            var child = Process.Start(start);
            children.Add(child);
            var timer = Stopwatch.StartNew();
            while (child.MainWindowHandle == IntPtr.Zero && !child.HasExited && timer.ElapsedMilliseconds < 10000)
            {
                Thread.Sleep(50);
                child.Refresh();
            }
            Check(!child.HasExited && child.MainWindowHandle != IntPtr.Zero, "Test client opened a real window");
            return new WoWClientWindow(child.Id, child.StartTime.ToUniversalTime().Ticks, child.MainWindowHandle,
                child.MainWindowTitle, processName ?? child.ProcessName);
        }

        private static void NativeCharacterAssignments(List<Process> children, string directory)
        {
            const string title = "Lúmina雪 - World of Warcraft";
            Directory.CreateDirectory(directory);
            string executable = Path.Combine(directory, "Wow.exe");
            File.Copy(Assembly.GetExecutingAssembly().Location, executable);
            Check(CharacterNames.ReadClient(children[0]) == null, "A foreign process with the same generic WoW title is rejected");
            var first = StartWindow(children, null, executable, title);
            var firstProcess = children[children.Count - 1];
            var second = StartWindow(children, null, executable, "World of Warcraft");
            var secondProcess = children[children.Count - 1];
            var a = CharacterNames.ReadClient(firstProcess);
            var b = CharacterNames.ReadClient(secondProcess);
            Check(first.SameWindow(a) && a.Title == title && a.DisplayName == "Lúmina雪",
                "ReadClient uses the Unicode caption from the recognized window with the correct PID, start time and HWND");
            Check(second.SameWindow(b) && string.IsNullOrEmpty(b.TitleCharacterName) && b.DisplayName.Contains(b.Pid.ToString()),
                "ReadClient keeps a PID fallback on a recognized process with a generic title");
            var preferences = new Dictionary<string, string>();
            CharacterNames.Assign(a, "Arthas", preferences);
            CharacterNames.Assign(b, "Arthas", preferences);
            var fresh = new[] { CharacterNames.ReadClient(secondProcess), CharacterNames.ReadClient(firstProcess) };
            CharacterNames.Apply(fresh, preferences);
            Check(a.SameWindow(fresh[1]) && b.SameWindow(fresh[0]) && fresh[0].CharacterLabel == "Arthas"
                && fresh[1].CharacterLabel == "Arthas" && fresh[0].DisplayName != fresh[1].DisplayName,
                "Same-name real windows remain distinct after discovery");
            foreach (var client in fresh)
                using (var live = CompanionForm.OpenLiveClient(client))
                    Check(live != null && live.MainWindowHandle == client.Handle && live.Id == client.Pid,
                        "The named entry still resolves the exact live window");
        }

        // This read-only test reopens only processes launched by the fixture. It never starts the Companion dashboard.
        internal static void NativeResolution()
        {
            var children = new List<Process>();
            string directory = Path.Combine(Path.GetTempPath(), "Offhand-named-window-" + Guid.NewGuid().ToString("N"));
            try
            {
                var clients = new WoWClientWindow[2];
                for (int i = 0; i < clients.Length; i++)
                    clients[i] = StartWindow(children, null);
                var selection = new WoWClientSelection();
                selection.Select(clients[1]);
                var chosen = selection.Resolve(clients, true);
                var replacement = new WoWClientWindow(chosen.Pid, chosen.StartedUtcTicks,
                    clients[0].Handle, chosen.Title, chosen.ProcessName);
                Check(chosen.SameProcess(replacement) && !chosen.SameWindow(replacement),
                    "A changed handle identifies a replacement window in the same client process");
                var reusedPid = new WoWClientWindow(chosen.Pid, chosen.StartedUtcTicks + 1,
                    chosen.Handle, chosen.Title, chosen.ProcessName);
                Check(!chosen.SameProcess(reusedPid), "A reused PID is a different client process");
                using (var live = CompanionForm.OpenLiveClient(chosen))
                    Check(live != null && live.Id == children[1].Id && live.MainWindowHandle == clients[1].Handle,
                        "Companion reopens exactly the selected process and window");
                using (var wrong = CompanionForm.OpenLiveClient(new WoWClientWindow(chosen.Pid, chosen.StartedUtcTicks,
                    clients[0].Handle, chosen.Title, chosen.ProcessName)))
                    Check(wrong == null, "Companion refuses a window belonging to another running PID");
                using (var wrong = CompanionForm.OpenLiveClient(new WoWClientWindow(chosen.Pid, chosen.StartedUtcTicks + 1,
                    chosen.Handle, chosen.Title, chosen.ProcessName)))
                    Check(wrong == null, "Companion refuses a PID with another creation time");
                var restored = new WoWClientWindow(chosen.Pid, chosen.StartedUtcTicks, chosen.Handle, chosen.Title, "Ascension");
                selection.Select(restored);
                selection.WatchCoARelaunch();
                var ambiguous = new WoWClientSelection();
                ambiguous.Select(restored);
                ambiguous.WatchCoARelaunch();
                var deselected = new WoWClientSelection();
                deselected.Select(restored);
                deselected.WatchCoARelaunch();
                deselected.Select(null);
                children[1].CloseMainWindow();
                Check(children[1].WaitForExit(5000), "Selected test client exited");
                using (var stale = CompanionForm.OpenLiveClient(chosen))
                    Check(stale == null && !children[0].HasExited, "Companion never returns the sibling after the selected client exits");
                selection.Resolve(new WoWClientWindow[0], false);
                var sibling = new WoWClientWindow(clients[0].Pid, clients[0].StartedUtcTicks, clients[0].Handle, "", "Ascension");
                Check(selection.FollowCoARelaunch(new[] { sibling }, 1) == null, "An overlapping instance is not a relaunch");
                string executable = Assembly.GetExecutingAssembly().Location;
                var otherInstall = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(executable), "other"));
                string otherExe = System.IO.Path.Combine(otherInstall.FullName, System.IO.Path.GetFileName(executable));
                System.IO.File.Copy(executable, otherExe);
                var different = StartWindow(children, "Ascension", otherExe);
                Check(selection.FollowCoARelaunch(new[] { different }, 1) == null, "The same executable name in another install is not followed");
                children[2].CloseMainWindow();
                Check(children[2].WaitForExit(5000), "Other install exited");
                var launch = StartWindow(children, "Ascension");
                ambiguous.Resolve(new[] { launch }, true);
                Check(ambiguous.FollowCoARelaunch(new[] { launch }, 2) == null
                    && ambiguous.FollowCoARelaunch(new[] { launch }, 1) == null, "Ambiguous launches require a choice even after a sibling closes");
                Check(deselected.FollowCoARelaunch(new[] { launch }, 1) == null, "Explicit deselection cancels following");
                Check(selection.Resolve(new[] { launch }, true) == null && launch.SameWindow(selection.FollowCoARelaunch(new[] { launch }, 1)),
                    "A fresh launch of the restored executable becomes the selected window");
                NativeCharacterAssignments(children, directory);
                Console.WriteLine("PASS: native client identity, Unicode character captions, same-name assignments and same-install CoA relaunch checks");
                ForeverWindows(children, executable, otherExe);
            }
            finally
            {
                foreach (var child in children)
                {
                    using (child)
                    {
                        if (!child.HasExited && (!child.CloseMainWindow() || !child.WaitForExit(3000))) child.Kill();
                        child.WaitForExit();
                    }
                }
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static void CharacterLabelCases()
        {
            var tank = Client(100, 1, 50, "WoW - Lúmina");
            var healer = Client(200, 2, 60, "World of Warcraft");
            var other = Client(300, 3, 70, "Sylva - World of Warcraft");
            var settings = new Dictionary<string, string> { { "UnrelatedPreference", "keep" } };
            CharacterNames.Apply(new[] { tank, healer, other }, settings);
            Check(tank.TitleCharacterName == "Lúmina" && tank.CharacterLabel == "Lúmina" && tank.DisplayName == "Lúmina",
                "A character-bearing title supplies the label without a PID");
            Check(other.TitleCharacterName == "Sylva" && other.DisplayName == "Sylva",
                "A game suffix is removed from the title");
            Check(string.IsNullOrEmpty(healer.CharacterLabel) && healer.DisplayName.Contains("200"),
                "A generic game title keeps a PID fallback");

            CharacterNames.Assign(healer, "LÚMINA", settings);
            CharacterNames.Apply(new[] { healer, tank }, settings);
            Check(tank.DisplayName.Contains("100") && healer.DisplayName.Contains("200") && healer.AssignedCharacterName == "LÚMINA",
                "A manually chosen duplicate title is disambiguated case-insensitively");
            CharacterNames.Apply(new[] { tank }, settings);
            Check(tank.DisplayName == "Lúmina", "Unique names lose the PID suffix when a duplicate disappears");

            string directory = Path.Combine(Path.GetTempPath(), "Offhand-character-labels-" + Guid.NewGuid().ToString("N"));
            try
            {
                string path = Path.Combine(directory, "settings.ini");
                PreferenceFile.Write(path, settings);
                var restored = PreferenceFile.Read(path);
                var freshHealer = Client(200, 2, 60, "World of Warcraft");
                var freshTank = Client(100, 1, 50, "WoW - Lúmina");
                CharacterNames.Apply(new[] { freshHealer, freshTank }, restored);
                Check(freshHealer.AssignedCharacterName == "LÚMINA" && freshHealer.DisplayName.Contains("200")
                    && freshTank.DisplayName.Contains("100") && restored["UnrelatedPreference"] == "keep",
                    "Restarting Companion recovers the assignment for the same running window after a missed scan");
                CharacterNames.Assign(freshHealer, "Mira", restored);
                CharacterNames.Apply(new[] { freshTank, freshHealer }, restored);
                Check(freshHealer.DisplayName == "Mira" && freshTank.DisplayName == "Lúmina",
                    "Relabeling one running client updates its entry and the former duplicate");
                CharacterNames.Assign(freshHealer, "", restored);
                CharacterNames.Apply(new[] { freshHealer }, restored);
                Check(string.IsNullOrEmpty(freshHealer.AssignedCharacterName) && freshHealer.DisplayName.Contains("200")
                    && restored.Count == 1, "Clearing an assignment restores the fallback and preserves unrelated preferences");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

            foreach (var replacement in new[] {
                Client(200, 9, 60, "World of Warcraft"), Client(200, 2, 61, "World of Warcraft"),
                Client(201, 9, 60, "World of Warcraft")
            })
            {
                var old = new Dictionary<string, string>();
                CharacterNames.Assign(healer, "My healer", old);
                CharacterNames.Apply(new[] { replacement }, old);
                Check(string.IsNullOrEmpty(replacement.AssignedCharacterName), "A recycled PID or HWND cannot inherit a character");
            }
            var presence = new Dictionary<string, string>();
            CharacterNames.Assign(healer, "Mira", presence);
            Check(!CharacterNames.Apply(new WoWClientWindow[0], presence, new HashSet<int> { healer.Pid })
                && presence.Count == 1, "A still-running process with a temporarily missing window keeps its assignment");
            Check(CharacterNames.Apply(new WoWClientWindow[0], presence, new HashSet<int>()) && presence.Count == 0,
                "A complete process scan drops assignments for exited clients");
            var invalid = new Dictionary<string, string>();
            foreach (string malformed in new[] { "invalid saved record", "1", "{}", "[{},{}]" })
            {
                CharacterNames.Assign(tank, "Tank", invalid);
                foreach (string key in new List<string>(invalid.Keys)) invalid[key] = malformed;
                Check(CharacterNames.Apply(new[] { tank }, invalid) && invalid.Count == 0 && tank.DisplayName == "Lúmina",
                    "Corrupt saved labels are discarded without hiding a useful window title");
            }
            bool rejected = false;
            try { CharacterNames.Assign(healer, "First\nSecond", invalid); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected && invalid.Count == 0, "A multiline assignment cannot corrupt the preference file");
            CharacterNames.Assign(other, "My tank", settings);
            var unreadable = Client(300, 3, 70, "");
            Check(!CharacterNames.Apply(new[] { unreadable }, settings) && string.IsNullOrEmpty(unreadable.AssignedCharacterName),
                "A temporarily unreadable character title hides the assignment without deleting it");
            CharacterNames.Apply(new[] { other }, settings);
            Check(other.DisplayName == "My tank", "A recognized title recovers its assignment when the caption becomes readable");
            var differentCharacter = Client(300, 3, 70, "Arthas");
            Check(CharacterNames.Apply(new[] { differentCharacter }, settings) && differentCharacter.DisplayName == "Arthas"
                && string.IsNullOrEmpty(differentCharacter.AssignedCharacterName),
                "A different meaningful title on the same live window invalidates the old assignment");
        }

        private static void ForeverWindows(System.Collections.Generic.List<Process> children, string source, string other)
        {
            string directory = System.IO.Path.GetDirectoryName(source);
            string testDir = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(directory, "_forever_")).FullName;
            string exe = System.IO.Path.Combine(testDir, System.IO.Path.GetFileName(source));
            System.IO.File.Copy(source, exe);
            var first = StartWindow(children, "Wow", exe, drain: true);
            var process = children[children.Count - 1];
            var hidden = Client(first.Pid, first.StartedUtcTicks, 0, "");
            var empty = new WoWClientWindow[0];
            var normal = new WoWClientSelection();
            var late = new WoWClientSelection();
            var different = new WoWClientSelection();
            var deselected = new WoWClientSelection();
            var disabled = new WoWClientSelection();
            var manual = new WoWClientSelection();
            var unspanned = new WoWClientSelection();
            var changedMode = new WoWClientSelection();
            foreach (var test in new[] { manual, unspanned, changedMode })
            {
                test.Resolve(new[] { first }, true);
                if (test == manual) test.Pin();
                test.FollowForeverRelaunch(new[] { first }, true, test == manual, true);
                Check(test.WatchingForever, "Manual mode tracks a single verified Forever installation");
            }
            foreach (var test in new[] { normal, late, different, deselected, disabled })
            {
                test.Resolve(new[] { first }, true);
                test.Pin();
                test.FollowForeverRelaunch(new[] { first }, true, true);
            }
            deselected.Select(null);
            disabled.FollowForeverRelaunch(new[] { first }, false, true);
            Check(process.CloseMainWindow(), "Close the first Forever test window");
            uint owner;
            var timer = Stopwatch.StartNew();
            while (NativeMethods.GetWindowThreadProcessId(first.Handle, out owner) != 0 && timer.ElapsedMilliseconds < 2000) Thread.Sleep(20);
            Check(!process.HasExited, "Window destroyed before process shutdown");
            normal.Resolve(empty, true);
            normal.FollowForeverRelaunch(new[] { hidden }, true, false);
            manual.Resolve(empty, true);
            manual.FollowForeverRelaunch(new[] { hidden }, true, false, true);
            Thread.Sleep(40);
            var next = StartWindow(children, "Wow", exe);
            Check(!process.HasExited && normal.Resolve(new[] { next }, true) == null &&
                !normal.FollowForeverRelaunch(new[] { hidden, next }, true, false), "Wait through overlapping process shutdown");
            Check(process.WaitForExit(5000), "Old process fully exited");
            Check(manual.Resolve(new[] { next }, true) == null &&
                manual.FollowForeverRelaunch(new[] { next }, true, false, true) &&
                next.SameWindow(manual.Current) && !manual.PendingForever,
                "A manual span refreshes only the picker after verified exit");
            Check(normal.FollowForeverRelaunch(new[] { next }, true, false) && normal.PendingForever &&
                next.SameWindow(normal.Current), "Only follow after verified teardown");
            normal.FollowForeverRelaunch(new[] { next, hidden }, true, false);
            Check(normal.Current == null && normal.Resolve(new[] { next }, true) == null,
                "A windowless sibling during the delay cancels the automatic choice");
            var wrong = StartWindow(children, "Wow", other);
            different.Resolve(new[] { wrong }, true);
            Check(!different.FollowForeverRelaunch(new[] { wrong }, true, false), "Reject another installation");
            var fresh = StartWindow(children, "Wow", exe);
            unspanned.Resolve(new[] { fresh }, true);
            Check(unspanned.FollowForeverRelaunch(new[] { fresh }, true, false, true) &&
                fresh.SameWindow(unspanned.Current) && !unspanned.PendingForever,
                "Manual selection recovers a missed stop before the first span");
            changedMode.Resolve(new[] { fresh }, true);
            Check(!changedMode.FollowForeverRelaunch(new[] { fresh }, true, false) &&
                changedMode.Current == null && !changedMode.PendingForever,
                "A manual watch never authorizes an automatic handoff");
            late.Resolve(new[] { fresh }, true);
            Check(late.FollowForeverRelaunch(new[] { fresh }, true, false) && fresh.SameWindow(late.Current),
                "Retained process exit time verifies a missed zero-process poll");
            late.Pin();
            Check(!late.PendingForever, "A successful pin ends the pending check");
            foreach (var test in new[] { different, deselected, disabled })
            {
                test.Resolve(new[] { fresh }, true);
                Check(!test.FollowForeverRelaunch(new[] { fresh }, true, false) && test.Current == null,
                    "Rejected or cancelled watches cannot revive");
            }
            Console.WriteLine("PASS: Forever window shutdown, exit, launch, cancellation and installation identity");
        }

        private static void ForeverCases()
        {
            var old = Client(100, 10, 50, "WoW");
            var closing = Client(100, 10, 0, "");
            var next = Client(200, 30, 60, "WoW");
            var sibling = Client(300, 31, 70, "WoW");
            var wait = ForeverRelaunch.Decision.Wait;
            var cancel = ForeverRelaunch.Decision.Cancel;
            var follow = ForeverRelaunch.Decision.Follow;
            Func<ForeverRelaunch> watch = () => new ForeverRelaunch(old, "test");
            Check(watch().Observe(null, 0, 0) == cancel, "Incomplete discovery is ambiguous");
            Check(watch().Observe(new[] { old, next }, 0, 0) == cancel, "Two live windows cannot hand off");
            Check(watch().Observe(new[] { closing, next }, 0, 0) == cancel, "Require a witnessed gap");
            Check(watch().Observe(new[] { next }, 0, 30) == cancel, "Equal timestamps are ambiguous");
            Check(watch().Observe(new[] { next }, 0, 31) == cancel, "Existing sibling cannot inherit");
            Check(watch().Observe(new[] { next }, 0, 29) == follow, "Fresh launch after full exit");
            Check(watch().Observe(new[] { next, sibling }, 0, 25) == cancel, "Two new clients require selection");
            foreach (var invalid in new[] {
                Client(100, 30, 60, ""), Client(200, 30, 50, ""), Client(100, 10, 60, ""),
                new WoWClientWindow(200, 30, new IntPtr(60), "", "WowClassic"),
                new WoWClientWindow(200, 30, new IntPtr(60), "", "Wow", true)
            }) Check(watch().Observe(new[] { invalid }, 0, 29) == cancel, "Reject reused identifiers and other clients");
            var test = watch();
            Check(test.Observe(new[] { closing }, 20, 0) == wait &&
                test.Observe(new[] { old }, 0, 0) == cancel, "Returning old window cancels");
            test = watch();
            Check(test.Observe(new[] { closing }, 20, 0) == wait &&
                test.Observe(new[] { next, closing }, 0, 0) == wait &&
                test.Observe(new[] { sibling }, 0, 40) == cancel, "Never substitute a different late launch");
            test = watch();
            Check(test.Observe(new[] { closing }, 20, 0) == wait &&
                test.Observe(new[] { closing, Client(200, 30, 0, "") }, 0, 0) == wait &&
                test.Observe(new[] { next }, 0, 40) == follow, "Delayed window after witnessed teardown");
        }

        internal static void Main()
        {
            CharacterLabelCases();
            ForeverCases();
            var first = Client(100, 1, 50, "World of Warcraft");
            var second = Client(200, 2, 60, "World of Warcraft");
            var third = Client(300, 3, 70, "World of Warcraft");
            var none = new WoWClientWindow[0];
            var selection = new WoWClientSelection();
            Check(selection.Resolve(none, false) == null, "No window before any client starts");
            Check(first.SameWindow(selection.Resolve(new[] { first }, true)), "A single client can be used automatically");
            Check(selection.Resolve(new[] { first, second }, true) == null, "A second client requires an explicit choice");

            selection = new WoWClientSelection();
            selection.Resolve(new[] { first }, true);
            selection.Pin();
            Check(first.SameWindow(selection.Resolve(new[] { third, first, second }, true)),
                "A client spanned before its siblings launch stays pinned");
            Check(selection.Resolve(new[] { second, third }, true) == null, "A missing pinned client has no replacement");
            Check(selection.Resolve(new[] { third }, true) == null, "The last remaining sibling cannot inherit a pinned span");

            selection = new WoWClientSelection();
            selection.Resolve(new[] { first }, true);
            Check(selection.Resolve(new[] { second }, true) == null, "A different sole client cannot inherit an automatic selection");
            selection.Select(null);
            Check(selection.Resolve(new[] { first }, true) == null, "An explicit deselection stays empty");
            selection.Resolve(none, false);
            Check(selection.Resolve(new[] { first }, true) == null, "An explicit deselection survives a zero-client interval");

            selection = new WoWClientSelection();
            Check(selection.Resolve(new[] { first, second, third }, true) == null, "Three identical titles cannot pick a target");
            selection.Select(second);
            var renamed = Client(200, 2, 60, "WoW - Main");
            Check(renamed.SameWindow(selection.Resolve(new[] { third, renamed, first }, true)),
                "The chosen client survives reorder and title changes");
            Check(selection.Resolve(new[] { first }, true) == null, "Closing the chosen client never switches to the remaining client");

            foreach (var replacement in new[] {
                Client(201, 2, 60, "World of Warcraft"), // HWND in a different process
                Client(200, 4, 60, "World of Warcraft"), // recycled PID and HWND
                Client(200, 2, 61, "World of Warcraft")  // new window in the same process
            })
            {
                selection.Select(second);
                Check(selection.Resolve(new[] { replacement }, true) == null, "Reused identities require a new selection");
                selection.Select(replacement);
                Check(replacement.SameWindow(selection.Resolve(new[] { first, replacement }, true)),
                    "An explicitly reselected replacement can be used");
            }

            selection = new WoWClientSelection();
            selection.Resolve(new[] { first }, true);
            selection.Pin();
            Check(selection.Resolve(none, true) == null, "Closing the pinned window while its process exits waits before auto-selecting");
            Check(selection.Resolve(none, false) == null, "No window remains once every WoW process exits");
            Check(second.SameWindow(selection.Resolve(new[] { second }, true)),
                "A fresh sole launch auto-selects after all WoW processes previously exited");
            selection.Resolve(none, false);
            Check(selection.Resolve(new[] { second, third }, true) == null,
                "Two simultaneous launches after a zero-process reset still require an explicit choice");

            // A fast restart can look like an existing second client outliving the first.
            // The launch delay alone cannot resolve that ambiguity.
            selection = new WoWClientSelection();
            selection.Resolve(new[] { first }, true);
            selection.Pin();
            selection.Resolve(none, true);
            for (int poll = 0; poll < 10; poll++)
                Check(selection.Resolve(new[] { second }, true) == null,
                    "Without an observed stop, repeated polls cannot transfer the pinned selection");
            selection.Select(second);
            Check(second.SameWindow(selection.Resolve(new[] { second }, true)),
                "Choosing the replacement manually clears the wait");
            selection.Pin();
            selection.Resolve(none, true);
            selection.Resolve(none, false);
            Check(third.SameWindow(selection.Resolve(new[] { third }, true)),
                "An observed stop resets a manually chosen and pinned client for the next launch");

            selection = new WoWClientSelection();
            selection.Select(first);
            Check(selection.Resolve(none, false) == null, "An explicitly selected client clears once all WoW processes exit");
            Check(second.SameWindow(selection.Resolve(new[] { second }, true)),
                "A fresh sole launch auto-selects after an explicitly selected client exited completely");
            selection.Select(second);
            selection.Resolve(none, false);
            Check(selection.Resolve(new[] { second, third }, true) == null,
                "Two launches after an explicitly selected client exited still require an explicit choice");

            var shown = WoWClientSelection.NextShownClient(null, first, true);
            Check(first.SameWindow(shown), "NextShownClient remembers the active selected client");
            var shownWhileExiting = WoWClientSelection.NextShownClient(shown, null, true);
            Check(first.SameWindow(shownWhileExiting),
                "NextShownClient retains the closed client while another or exiting WoW process remains");
            Check(WoWClientSelection.PickerPrompt(none, null, shownWhileExiting) == "Wow · PID 100 closed · choose a client",
                "PickerPrompt reports a closed client while another WoW process remains");
            var shownWhenStopped = WoWClientSelection.NextShownClient(shownWhileExiting, null, false);
            Check(shownWhenStopped == null, "NextShownClient clears lastShownClient once no WoW process remains");
            Check(WoWClientSelection.PickerPrompt(none, null, shownWhenStopped) == "Waiting for a WoW window…",
                "PickerPrompt returns to Waiting for a WoW window once no WoW process remains");
            var replacedFirst = Client(100, 1, 51, "World of Warcraft");
            Check(WoWClientSelection.PickerPrompt(new[] { replacedFirst }, null, shown)
                == "Window replaced · select Wow · PID 100 to span again",
                "PickerPrompt identifies a replaced window handle on the same running process");
            Check(WoWClientSelection.PickerPrompt(new[] { first, second }, null, null)
                == "Choose a WoW client (2 available)",
                "PickerPrompt lists available client count when multiple clients exist with no prior selection");
            Check(WoWClientSelection.PickerPrompt(new[] { first }, first, shown) == "No client selected",
                "PickerPrompt uses No client selected as the index 0 option while a client is selected");

            Console.WriteLine("PASS: " + checks + " WoW client selection checks");
        }
    }
}
