using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Web.Script.Serialization;

namespace Offhand.Companion
{
    internal static class SquadClasses
    {
        // The first five also define the initial launch order for a new squad.
        internal static readonly string[] Names = {
            "Paladin", "Priest", "Mage", "Warlock", "Hunter", "Death Knight", "Demon Hunter",
            "Druid", "Evoker", "Monk", "Rogue", "Shaman", "Warrior"
        };

        private static readonly int[] Colors = {
            0xF48CBA, 0xFFFFFF, 0x3FC7EB, 0x8788EE, 0xAAD372, 0xC41E3A, 0xA330C9,
            0xFF7C0A, 0x33937F, 0x00FF98, 0xFFF468, 0x0070DD, 0xC69B6D
        };

        internal static string Default(int index) { return Names[index % Names.Length]; }

        // Preserve the exact swatch and stripe. Lighten only the darker
        // class labels against the navy fields and map tiles.
        internal static Color TextColor(Color color)
        {
            if (color.IsEmpty || color.R * 299 + color.G * 587 + color.B * 114 >= 125000) return color;
            return Color.FromArgb((color.R + 255) / 2, (color.G + 255) / 2, (color.B + 255) / 2);
        }

        internal static Color ColorFor(string name)
        {
            int index = Array.IndexOf(Names, name);
            return index < 0 ? Color.Empty : Color.FromArgb(unchecked((int)0xFF000000) | Colors[index]);
        }
    }

    // One record per squad in the existing settings file. Array index = launch
    // position. Window handles, PIDs and session-specific names never belong here.
    internal sealed class MultiboxSquad
    {
        internal const string Prefix = "MultiboxSquad.";
        internal const string Last = "MultiboxActiveSquad";
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { RecursionLimit = 12 };

        public int Version;
        public string Name;
        public MultiboxLayout Layout;
        public PlannerPreset? Preset;
        public PlannerFit Fit;
        public bool Custom, FullMonitor, Borderless, Span;
        // Zero-based launch index. Older squads omitted it and always used the first launch.
        public int OffhandIndex;
        public Screen Main, Mainhand, Workspace;
        public Member[] Members;

        internal sealed class Screen
        {
            public string Device, Identity;

            internal static Screen Of(MonitorSelection.Display display)
            {
                return display == null ? null : new Screen { Device = display.DeviceName, Identity = display.StableId };
            }

            internal MonitorSelection.Display Reference()
            {
                return new MonitorSelection.Display { DeviceName = Device, StableId = Identity };
            }
        }

        internal sealed class Member
        {
            public string Character { get; set; } // Only used to identify slots from the original squad editor.
            public string ClassName;
            public int Order;
            public Screen Monitor;
            // Relative edges, not desktop coordinates. Rounding each shared edge
            // once keeps snapped windows flush if the display changes resolution.
            public int Left, Top, Right, Bottom, Width, Height;

            internal void Place(Rectangle tile, Rectangle area)
            {
                if (!area.Contains(tile)) throw new InvalidDataException("Review the window positions before saving.");
                Left = tile.Left - area.Left;
                Top = tile.Top - area.Top;
                Right = tile.Right - area.Left;
                Bottom = tile.Bottom - area.Top;
                Width = area.Width;
                Height = area.Height;
            }

            internal Rectangle? Restore(Rectangle area)
            {
                if (Width == 0 || area.Width < 1 || area.Height < 1) return null;
                int left = Math.Min(area.Width - 1, Scale(Left, Width, area.Width));
                int top = Math.Min(area.Height - 1, Scale(Top, Height, area.Height));
                return Rectangle.FromLTRB(area.Left + left, area.Top + top,
                    area.Left + Math.Max(left + 1, Scale(Right, Width, area.Width)),
                    area.Top + Math.Max(top + 1, Scale(Bottom, Height, area.Height)));
            }

            private static int Scale(int value, int from, int to)
            {
                return (int)Math.Round((double)value * to / from, MidpointRounding.AwayFromZero);
            }

            internal bool Valid(int version)
            {
                if (version == 1) {
                    if (!CharacterNames.IsLabel(Character, CharacterNames.MaximumNameLength)) return false;
                }
                else if (SquadClasses.ColorFor(ClassName).IsEmpty) return false;
                if (Width == 0 && Height == 0) return Left == 0 && Top == 0 && Right == 0 && Bottom == 0;
                return Monitor != null && Left >= 0 && Top >= 0 && Right > Left && Bottom > Top &&
                    Right <= Width && Bottom <= Height;
            }
        }

        private bool Valid()
        {
            if ((Version != 1 && Version != 2) || !CharacterNames.IsLabel(Name, 64) || Members == null ||
                Members.Length < 1 || Members.Length > 10 || OffhandIndex < 0 || OffhandIndex >= Members.Length ||
                !Enum.IsDefined(typeof(MultiboxLayout), Layout) ||
                !Enum.IsDefined(typeof(PlannerFit), Fit) || (Preset.HasValue &&
                (Custom || !Enum.IsDefined(typeof(PlannerPreset), Preset.Value)))) return false;
            var order = new HashSet<int>();
            foreach (var member in Members)
                if (member == null || !member.Valid(Version) || member.Order < 0 || member.Order >= Members.Length ||
                    !order.Add(member.Order)) return false;
            return true;
        }

        internal string Encode()
        {
            if (!Valid()) throw new InvalidDataException("Check the squad name, classes and window layout.");
            return Json.Serialize(this);
        }

        internal static MultiboxSquad Read(string record)
        {
            // Leave damaged or newer records untouched when editing another squad.
            if (string.IsNullOrEmpty(record) || record.Length > 65536) return null;
            try {
                var squad = Json.Deserialize<MultiboxSquad>(record);
                return squad != null && squad.Valid() ? squad : null;
            }
            catch (Exception ex) {
                // .NET Framework's BaseNumberConverter wraps overflow and format
                // errors in System.Exception. Mono reports the conversion error directly.
                var cause = ex.GetBaseException();
                if (ex is ArgumentException || ex is InvalidOperationException ||
                    cause is FormatException || cause is OverflowException || cause is InvalidCastException)
                    return null;
                throw;
            }
        }
    }
}
