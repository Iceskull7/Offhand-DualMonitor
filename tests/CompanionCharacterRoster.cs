using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Offhand.Companion
{
    internal static class CompanionCharacterRosterTest
    {
        private static void Expect(IEnumerable<string> actual, params string[] expected)
        {
            string[] results = actual.ToArray();
            if (!results.SequenceEqual(expected, StringComparer.OrdinalIgnoreCase))
                throw new Exception("Expected [" + string.Join(", ", expected)
                    + "] but read [" + string.Join(", ", results) + "].");
            if (results.Any(item => !item.IsNormalized(NormalizationForm.FormC)))
                throw new Exception("A roster label was not normalized to NFC.");
        }

        private static string AccountRoot(string install)
        {
            return Path.Combine(install, "WTF", "Account");
        }

        private static void Add(string install, string account, string realm, string name)
        {
            Directory.CreateDirectory(Path.Combine(AccountRoot(install), account, realm, name));
        }

        [DllImport("libc", EntryPoint = "symlink", SetLastError = true)]
        private static extern int Symlink(string target, string link);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool CreateSymbolicLinkW(string link, string target, int flags);

        private static bool TryDirectoryLink(string link, string target)
        {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                if (!CreateSymbolicLinkW(link, target, 3) && !CreateSymbolicLinkW(link, target, 1))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error != 1314) throw new System.ComponentModel.Win32Exception(error);
                    Console.WriteLine("SKIP: directory symlink fixtures require Windows symlink permission.");
                    return false;
                }
            }
            else if (Symlink(target, link) != 0)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            return true;
        }

        private static void CheckLinks(string scratch, string classic)
        {
            string linkedInstall = Path.Combine(scratch, "launcher-alias");
            if (!TryDirectoryLink(linkedInstall, classic)) return;
            try { Expect(CharacterRoster.ReadInstall(linkedInstall), "Classicchar \u2013 Sea"); }
            finally { Directory.Delete(linkedInstall); }

            string install = Path.Combine(scratch, "linked-account-install");
            string accounts = Directory.CreateDirectory(AccountRoot(install)).FullName;
            string link = Path.Combine(accounts, "LinkedAccount");
            if (!TryDirectoryLink(link, Path.Combine(AccountRoot(classic), "account1"))) return;
            try
            {
                Expect(CharacterRoster.ReadInstall(install));
                Console.WriteLine("PASS: reads a linked installation root and ignores a linked account pointing into another installation.");
            }
            finally { Directory.Delete(link); }
        }

        public static int Main()
        {
            string scratch = Path.Combine(Path.GetTempPath(), "OffhandRoster-" + Guid.NewGuid().ToString("N"));
            string retail = Path.Combine(scratch, "_retail_");
            string classic = Path.Combine(scratch, "_classic_");
            Directory.CreateDirectory(scratch);
            try
            {
                Expect(CharacterRoster.Read(null));
                Expect(CharacterRoster.ReadInstall(null));
                Expect(CharacterRoster.ReadInstall(""));
                Expect(CharacterRoster.ReadInstall("invalid\0path"));
                Expect(CharacterRoster.ReadInstall(retail));
                Directory.CreateDirectory(AccountRoot(retail));
                Expect(CharacterRoster.ReadInstall(retail));

                Add(retail, "account1", "Sea", "L\u00FAna");
                Add(retail, "account2", "sea", "LU\u0301NA");
                Add(retail, "account2", "Lake", "L\u00FAna");
                Add(retail, "account2", "The Shore", "Bryn");
                Add(classic, "account1", "Sea", "Classicchar");
                Add(retail, "account1", "savedVARIABLES", "FalseRealm");
                Add(retail, "account1", "Sea", "SavedVariables");
                Add(retail, "Blizzard_SavedSets", "Bogus", "Notachar");
                Add(retail, "account1", ".backup", "Oldchar");
                Add(retail, "account1", "Sea", new string('x', 80));
                Add(retail, "account1", "Sea", "Format\u202eMark");
                Directory.CreateDirectory(Path.Combine(AccountRoot(retail), "account1", "Sea", "L\u00FAna", "Nested"));
                File.WriteAllText(Path.Combine(AccountRoot(retail), "account1", "Sea", "config-cache.wtf"), "");

                Expect(CharacterRoster.ReadInstall(retail), "Bryn \u2013 The Shore", "L\u00FAna \u2013 Lake", "L\u00FAna \u2013 Sea");
                Expect(CharacterRoster.ReadInstall(classic), "Classicchar \u2013 Sea");
                Expect(CharacterRoster.ReadInstall(scratch));
                CheckLinks(scratch, classic);
                string large = Path.Combine(scratch, "large");
                for (int i = 0; i < 520; i++)
                    Add(large, "account", "Realm", "Character" + i);
                if (CharacterRoster.ReadInstall(large).Count != 512)
                    throw new Exception("Large installations must return at most 512 distinct suggestions.");
                Console.WriteLine("PASS: character roster uses this installation's account folders, keeps realms distinct, deduplicates normalized names and ignores metadata.");
                return 0;
            }
            finally
            {
                Directory.Delete(scratch, true);
            }
        }
    }
}
