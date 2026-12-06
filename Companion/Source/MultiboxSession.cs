using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Offhand.Companion
{
    internal sealed class MultiboxSession
    {
        internal const string Option = "MultiboxKeepLayoutOnExit";
        private readonly MultiboxWindows windows;
        private readonly string scopePrefix;
        // A successful restore consumes an original. Even if its file cleanup fails, polling
        // must never re-import it and apply it again. A later write retries the cleanup.
        private readonly HashSet<string> owned = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> obsolete = new HashSet<string>(StringComparer.Ordinal);
        internal bool HasPending { get; private set; }

        internal MultiboxSession(MultiboxWindows windows, string scope)
        {
            this.windows = windows;
            scopePrefix = string.IsNullOrEmpty(scope) ? null : scope + "|";
        }

        internal static string CurrentScope(int sessionId)
        {
            // The profile-local file is additionally scoped to this machine, Windows user
            // and desktop session. A matching live process creation time and HWND are
            // required for each import, so the record cannot follow a game across reboots.
            try
            {
                string identityText = string.Join("\n", new[] { Environment.MachineName,
                    Environment.UserDomainName, Environment.UserName,
                    sessionId.ToString(System.Globalization.CultureInfo.InvariantCulture) });
                using (var sha = SHA256.Create())
                    return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(identityText)));
            }
            catch (InvalidOperationException) { return null; }
            catch (PlatformNotSupportedException) { return null; }
            catch (System.Security.SecurityException) { return null; }
        }

        internal static bool IsEnabled(IDictionary<string, string> settings)
        {
            string value;
            bool enabled;
            return settings.TryGetValue(Option, out value) && bool.TryParse(value, out enabled) && enabled;
        }

        private bool InScope(string key, string value)
        {
            return scopePrefix != null && key.StartsWith(MultiboxWindows.OriginalPrefix, StringComparison.Ordinal) &&
                value != null && value.StartsWith(scopePrefix, StringComparison.Ordinal);
        }

        internal bool HasSavedOriginals(IDictionary<string, string> settings)
        {
            foreach (var pair in settings)
                if (InScope(pair.Key, pair.Value)) return true;
            return false;
        }

        internal bool NeedsCleanup(WoWClientWindow client)
        {
            return client != null && owned.Contains(MultiboxWindows.OriginalKey(client)) && !windows.HasChanges(client);
        }

        // Clients come from same-session game-window discovery. An unseen PID in an incomplete
        // scan (or a known process without an accessible window) is not evidence that it exited.
        internal void Read(IDictionary<string, string> settings, IList<WoWClientWindow> clients, ISet<int> observedPids)
        {
            HasPending = false;
            foreach (var pair in settings)
            {
                if (!InScope(pair.Key, pair.Value)) continue;
                HasPending = true;
                int pid; long started; IntPtr hwnd;
                if (!MultiboxWindows.TryOriginalIdentity(pair.Key, out pid, out started, out hwnd))
                { obsolete.Add(pair.Key); continue; }
                WoWClientWindow current = null;
                foreach (var client in clients)
                    if (client.Pid == pid) { current = client; break; }
                if (current == null && (observedPids == null || observedPids.Contains(pid))) continue;
                if (current == null || current.StartedUtcTicks != started || current.Handle != hwnd)
                {
                    windows.ForgetOriginal(pair.Key);
                    obsolete.Add(pair.Key);
                    continue;
                }
                if (obsolete.Contains(pair.Key) || owned.Contains(pair.Key)) continue;
                if (windows.ImportOriginal(current, pair.Key, pair.Value.Substring(scopePrefix.Length))) owned.Add(pair.Key);
                else obsolete.Add(pair.Key);
            }
        }

        internal void Write(string path, Dictionary<string, string> settings, bool keep)
        {
            Save(path, settings, keep, false, false);
        }

        private void Save(string path, Dictionary<string, string> settings, bool keep, bool saveAll, bool force)
        {
            var active = windows.ExportOriginals();
            if (keep && scopePrefix == null && active.Count != 0)
                throw new InvalidOperationException("Windows could not identify this sign-in for saving the layout.");
            var next = new Dictionary<string, string>(settings);
            if (keep != IsEnabled(settings)) next[Option] = keep.ToString();
            foreach (var key in obsolete) next.Remove(key);
            foreach (var key in owned)
                if (!active.ContainsKey(key)) next.Remove(key);
            foreach (var original in active)
            {
                if (scopePrefix == null || obsolete.Contains(original.Key)) continue;
                if (keep || saveAll || owned.Contains(original.Key))
                    next[original.Key] = scopePrefix + original.Value;
            }

            bool changed = next.Count != settings.Count;
            foreach (var pair in next)
            {
                string previous;
                if (!settings.TryGetValue(pair.Key, out previous) || previous != pair.Value) { changed = true; break; }
            }
            if (changed || force)
            {
                PreferenceFile.Write(path, next);
                settings.Clear();
                foreach (var pair in next) settings.Add(pair.Key, pair.Value);
            }
            owned.Clear();
            foreach (var key in active.Keys)
                if (next.ContainsKey(key) && InScope(key, next[key])) owned.Add(key);
            obsolete.Clear();
            HasPending = HasSavedOriginals(next);
        }

        internal void Restore(string path, Dictionary<string, string> settings)
        {
            bool keep = IsEnabled(settings);
            try { windows.RestoreAll(); }
            catch (Exception restore)
            {
                try { Save(path, settings, keep, true, false); }
                catch (Exception save)
                {
                    throw new IOException(restore.Message + " The remaining original placements could not be saved: " + save.Message, save);
                }
                throw;
            }
            Write(path, settings, keep);
            if (HasPending) throw new InvalidOperationException(
                "Some saved WoW windows are currently unavailable. Their original placements are kept for another attempt.");
        }

        internal void Exit(string path, Dictionary<string, string> settings, bool keep)
        {
            if (keep)
                Save(path, settings, true, true, windows.ExportOriginals().Count != 0 || HasPending);
            else Restore(path, settings);
        }
    }

    public partial class CompanionForm
    {
        private MultiboxSession multiboxSession;
        private MultiboxSession RetainedMultibox
        {
            get {
                if (multiboxSession == null)
                    multiboxSession = new MultiboxSession(multiboxWindows, MultiboxSession.CurrentScope(currentSessionId));
                return multiboxSession;
            }
        }

        internal bool KeepMultiboxLayoutOnExit { get { return MultiboxSession.IsEnabled(appSettings); } }
        internal bool MultiboxRestorePending { get { return multiboxSession != null && multiboxSession.HasPending; } }

        internal void SetKeepMultiboxLayoutOnExit(bool keep)
        {
            RetainedMultibox.Write(configPath, appSettings, keep);
        }

        internal void SaveRetainedMultiboxChanges()
        {
            if (KeepMultiboxLayoutOnExit || MultiboxRestorePending)
                RetainedMultibox.Write(configPath, appSettings, KeepMultiboxLayoutOnExit);
        }

        private void RestoreMultiboxSession()
        {
            int count;
            DiscoverClients(out count);
            RetainedMultibox.Restore(configPath, appSettings);
        }

        private void RestoreMultiboxClient(WoWClientWindow client)
        {
            if (multiboxWindows.HasChanges(client)) multiboxWindows.Restore(client);
            else if (multiboxSession == null || !multiboxSession.NeedsCleanup(client)) return;
            SaveRetainedMultiboxChanges();
        }

        private void PrepareMultiboxExit()
        {
            if (RetainedMultibox.HasSavedOriginals(appSettings))
            {
                int count;
                DiscoverClients(out count);
            }
            RetainedMultibox.Exit(configPath, appSettings, KeepMultiboxLayoutOnExit);
        }
    }
}
