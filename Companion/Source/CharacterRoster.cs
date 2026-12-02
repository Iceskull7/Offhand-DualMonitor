using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security;

namespace Offhand.Companion
{
    internal static class CharacterRoster
    {
        private const int MaxEntries = 8192;
        private const int MaxSuggestions = 512;

        internal static List<string> Read(WoWClientWindow client)
        {
            try
            {
                using (Process process = CompanionForm.OpenLiveClient(client))
                {
                    if (process != null)
                    {
                        string path = ProcessPathResolver.Get(process);
                        if (!string.IsNullOrEmpty(path) && CompanionForm.IsLiveClient(process, client))
                            return ReadInstall(Path.GetDirectoryName(path));
                    }
                }
            }
            catch (Exception e)
            {
                if (!IsPathError(e) && !(e is InvalidOperationException) && !(e is System.ComponentModel.Win32Exception)) throw;
            }
            return new List<string>();
        }

        // Folder names provide suggestions. The install may be shared by multiple
        // live windows, so the roster never identifies who is logged into a window.
        internal static List<string> ReadInstall(string installDir)
        {
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(installDir))
            {
                try
                {
                    // The running executable identifies the install itself, which can live
                    // below a launcher junction. Only follow real directories within it.
                    var wtf = new DirectoryInfo(Path.Combine(installDir, "WTF"));
                    var accounts = new DirectoryInfo(Path.Combine(wtf.FullName, "Account"));
                    if (wtf.Exists && Include(wtf) && accounts.Exists && Include(accounts))
                    {
                        int remaining = MaxEntries;
                        Collect(accounts, 0, names, ref remaining);
                    }
                }
                catch (Exception e) { if (!IsPathError(e)) throw; }
            }
            return new List<string>(names);
        }

        private static bool IsPathError(Exception e)
        {
            return e is IOException || e is UnauthorizedAccessException || e is SecurityException ||
                e is ArgumentException || e is NotSupportedException;
        }

        private static void Collect(DirectoryInfo parent, int depth, SortedSet<string> names, ref int remaining)
        {
            try
            {
                foreach (var entry in parent.EnumerateFileSystemInfos())
                {
                    if (remaining <= 0 || names.Count >= MaxSuggestions) break;
                    remaining--;
                    var folder = entry as DirectoryInfo;
                    if (folder == null || !Include(folder)) continue;
                    if (depth == 2)
                    {
                        string label = (folder.Name + " \u2013 " + parent.Name).Normalize();
                        if (CharacterNames.IsLabel(label, CharacterNames.MaximumNameLength)) names.Add(label);
                    }
                    else Collect(folder, depth + 1, names, ref remaining);
                }
            }
            catch (Exception e) { if (!IsPathError(e)) throw; }
        }

        private static bool Include(DirectoryInfo directory)
        {
            string name = directory.Name;
            if (name.StartsWith(".", StringComparison.Ordinal) ||
                name.StartsWith("Blizzard_", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("SavedVariables", StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                const FileAttributes excluded = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System;
                return (directory.Attributes & excluded) == 0;
            }
            catch (Exception e)
            {
                if (!IsPathError(e)) throw;
                return false;
            }
        }
    }
}
