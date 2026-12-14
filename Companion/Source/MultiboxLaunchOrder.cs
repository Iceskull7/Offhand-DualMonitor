using System;
using System.Collections.Generic;

namespace Offhand.Companion
{
    // One matcher belongs to one active launch plan. Window discovery can be out
    // of order while WoW starts, and a process can replace its top-level window.
    internal sealed class MultiboxLaunchOrder
    {
        private WoWClientWindow[] owners;
        private bool[] occupied;
        private WoWClientWindow latestLaunch;
        private WoWClientWindow pinnedThrough;

        internal MultiboxLaunchOrder(int count)
        {
            Resize(count);
        }

        internal void Resize(int count)
        {
            if (count < 0 || count > 10) throw new ArgumentOutOfRangeException("count");
            Array.Resize(ref owners, count);
            Array.Resize(ref occupied, count);
        }

        private static int CompareLaunch(WoWClientWindow a, WoWClientWindow b)
        {
            int order = a.StartedUtcTicks.CompareTo(b.StartedUtcTicks);
            return order != 0 ? order : a.Pid.CompareTo(b.Pid);
        }

        internal WoWClientWindow[] Match(IList<WoWClientWindow> clients)
        {
            if (clients == null) throw new ArgumentNullException("clients");
            var live = new List<WoWClientWindow>(clients.Count);
            foreach (var client in clients)
                if (client != null) live.Add(client);
            live.Sort(CompareLaunch);
            for (int i = live.Count - 1; i > 0; --i)
                if (live[i].SameProcess(live[i - 1])) live.RemoveAt(i);

            var matches = new WoWClientWindow[owners.Length];
            if (live.Count == 0)
            {
                Array.Clear(owners, 0, owners.Length);
                Array.Clear(occupied, 0, occupied.Length);
                latestLaunch = pinnedThrough = null;
                return matches;
            }

            // A new gap pins all surviving clients. Include spares in this cutoff
            // so that an already open extra window cannot take the missing place.
            for (int i = 0; i < owners.Length; ++i)
            {
                if (owners[i] == null) continue;
                matches[i] = live.Find(owners[i].SameProcess);
                if (occupied[i] && matches[i] == null) pinnedThrough = latestLaunch;
            }

            // The initial launches and each batch of replacements can appear out
            // of order. Rebuild only this batch, leaving the pinned positions alone.
            for (int i = 0; i < matches.Length; ++i)
                if (matches[i] != null && IsNewLaunch(matches[i])) matches[i] = null;
            int next = 0;
            foreach (var client in live)
            {
                if (!IsNewLaunch(client)) continue;
                while (next < matches.Length && matches[next] != null) next++;
                if (next == matches.Length) break;
                matches[next++] = client;
            }

            // Retain a missing slot's owner until replacement so a recreated
            // window can return to it. Only this scan's live windows are returned.
            for (int i = 0; i < matches.Length; ++i)
            {
                occupied[i] = matches[i] != null;
                if (occupied[i]) owners[i] = matches[i];
            }
            var newest = live[live.Count - 1];
            if (latestLaunch == null || CompareLaunch(newest, latestLaunch) > 0) latestLaunch = newest;
            return matches;
        }

        private bool IsNewLaunch(WoWClientWindow client)
        {
            return pinnedThrough == null || CompareLaunch(client, pinnedThrough) > 0;
        }
    }
}
