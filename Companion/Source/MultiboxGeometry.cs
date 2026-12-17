using System;
using System.Collections.Generic;
using System.Drawing;

namespace Offhand.Companion
{
    internal enum PlannerFit { Fill, Wide, Classic }
    internal enum PlannerPreset { CenterSides, MainStrip }

    // All coordinates are desktop pixels, including the negative space left of and above
    // the primary monitor. The map and the window placement code share these rectangles.
    internal static class MultiboxGeometry
    {
        private const int MinimumEdge = 160;

        private static double Aspect(PlannerFit fit)
        {
            return fit == PlannerFit.Classic ? 4.0 / 3 : 16.0 / 9;
        }

        private static int Pixels(double length)
        {
            return Math.Max(1, (int)Math.Round(length, MidpointRounding.AwayFromZero));
        }

        internal static Rectangle Fit(Rectangle area, PlannerFit fit)
        {
            if (area.Width <= 0 || area.Height <= 0) return Rectangle.Empty;
            if (fit == PlannerFit.Fill) return area;
            double ratio = Aspect(fit);
            // Round once on the constrained axis, so moving a fitted rectangle can
            // never shrink it again by one pixel (for example 1919 × 1079).
            int height = Pixels(area.Width / ratio);
            int width = area.Width;
            if (height > area.Height)
            {
                height = area.Height;
                width = Pixels(height * ratio);
            }
            return new Rectangle(area.Left + (area.Width - width) / 2, area.Top + (area.Height - height) / 2,
                width, height);
        }

        // A monitor directly above the main one may be slightly offset. Only consider
        // screens with a shared vertical span, and prefer the closest facing edge.
        private static int[] SideDisplays(IList<Rectangle> areas, Rectangle main)
        {
            int[] sides = { -1, -1 };
            if (main.Width <= 0 || main.Height <= 0) return sides;
            for (int i = 0; i < areas.Count; i++)
            {
                var area = areas[i];
                if (area.Width <= 0 || area.Height <= 0 || area.Bottom <= main.Top || area.Top >= main.Bottom) continue;
                if (area.Right <= main.Left && (sides[0] < 0 || area.Right > areas[sides[0]].Right)) sides[0] = i;
                if (area.Left >= main.Right && (sides[1] < 0 || area.Left < areas[sides[1]].Left)) sides[1] = i;
            }
            return sides;
        }

        internal static Rectangle[] Preset(IList<Rectangle> areas, int center, int count,
            PlannerPreset preset, PlannerFit fit, Rectangle? spannedMain = null)
        {
            if (count < 0 || count > 10) throw new ArgumentOutOfRangeException("count");
            if (count == 0) return new Rectangle[0];
            if (center < 0 || center >= areas.Count || areas[center].Width < count || areas[center].Height < count)
                throw new InvalidOperationException("Choose an available main display for this layout.");
            var main = areas[center];
            var result = new Rectangle[count];
            // Offhand already owns the main slot. Keep the game display as the center
            // of the two stacks, even though its rectangle is reserved in areas.
            if (preset == PlannerPreset.CenterSides && spannedMain.HasValue &&
                AddSides(result, 0, areas, spannedMain.Value, fit)) return result;
            result[0] = Fit(main, fit);
            if (count == 1) return result;

            if (preset == PlannerPreset.MainStrip || !AddSides(result, 1, areas, main, fit))
                AddStrip(result, main, fit);
            return result;
        }

        private static bool AddSides(Rectangle[] result, int start, IList<Rectangle> areas, Rectangle main, PlannerFit fit)
        {
            var sides = SideDisplays(areas, main);
            if (sides[0] < 0 && sides[1] < 0) return false;
            int count = result.Length - start;
            int leftCount = (count + 1) / 2;
            if (sides[0] < 0) leftCount = 0;
            if (sides[1] < 0) leftCount = count;
            if (leftCount != 0) AddStack(result, start, leftCount, areas[sides[0]], fit, true);
            int rightCount = count - leftCount;
            if (rightCount != 0) AddStack(result, start + leftCount, rightCount, areas[sides[1]], fit, false);
            return true;
        }

        private static void AddStack(Rectangle[] result, int start, int count, Rectangle area,
            PlannerFit fit, bool onLeft)
        {
            var tiles = MultiboxWindows.Slots(area, count, MultiboxLayout.Rows);
            int height = 0;
            for (int i = 0; i < tiles.Length; i++)
            {
                tiles[i] = Fit(tiles[i], fit);
                height += tiles[i].Height;
            }
            // Pack inward even on portrait monitors where fitting each row separately
            // would leave a large gap between windows.
            int top = area.Top + (area.Height - height) / 2;
            for (int i = 0; i < tiles.Length; i++)
            {
                var tile = tiles[i];
                tile.X = onLeft ? area.Right - tile.Width : area.Left;
                tile.Y = top;
                result[start + i] = tile;
                top += tile.Height;
            }
        }

        private static void AddStrip(Rectangle[] result, Rectangle area, PlannerFit fit)
        {
            int count = result.Length - 1;
            int stripHeight = fit == PlannerFit.Fill ? Math.Max(1, area.Height / 3)
                : Math.Min(area.Height / 2, Pixels((double)area.Width / count / Aspect(fit)));
            int split = area.Bottom - stripHeight;
            var main = Fit(Rectangle.FromLTRB(area.Left, area.Top, area.Right, split), fit);
            main.Y = split - main.Height;
            result[0] = main;
            var strip = new Rectangle(area.Left, split, area.Width, stripHeight);
            var tiles = MultiboxWindows.Slots(strip, count, MultiboxLayout.Columns);
            int width = 0;
            for (int i = 0; i < count; i++)
            {
                tiles[i] = Fit(tiles[i], fit);
                width += tiles[i].Width;
            }
            int left = area.Left + (area.Width - width) / 2;
            for (int i = 0; i < count; i++)
            {
                var tile = tiles[i];
                tile.Location = new Point(left, split);
                result[i + 1] = tile;
                left += tile.Width;
            }
        }

        private static int Clamp(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(value, max));
        }

        // For a move, both edges can snap. For a resize, only the dragged edge moves
        // (length = 0). Reject snap candidates that would cross the axis constraints.
        private static int Snap(int position, int length, int min, int max, IEnumerable<int> lines, int threshold)
        {
            int best = position;
            int distance = threshold + 1;
            foreach (int line in lines)
            {
                int candidate = line;
                if (Math.Abs(line - length - position) < Math.Abs(line - position)) candidate -= length;
                int delta = Math.Abs(candidate - position);
                if (candidate < min || candidate > max || delta >= distance) continue;
                best = candidate;
                distance = delta;
            }
            return best;
        }

        private static IEnumerable<int> Lines(Rectangle area, IEnumerable<Rectangle> neighbors, bool horizontal)
        {
            yield return horizontal ? area.Left : area.Top;
            yield return horizontal ? area.Right : area.Bottom;
            foreach (var other in neighbors)
            {
                if (!other.IntersectsWith(area)) continue;
                yield return horizontal ? other.Left : other.Top;
                yield return horizontal ? other.Right : other.Bottom;
            }
        }

        internal static Rectangle Move(Rectangle proposed, Rectangle area, IEnumerable<Rectangle> neighbors,
            int threshold, PlannerFit fit)
        {
            var rect = Fit(new Rectangle(proposed.X, proposed.Y, Math.Min(proposed.Width, area.Width),
                Math.Min(proposed.Height, area.Height)), fit);
            if (rect.IsEmpty) return rect;
            int right = area.Right - rect.Width, bottom = area.Bottom - rect.Height;
            rect.X = Snap(Clamp(rect.X, area.Left, right), rect.Width, area.Left, right,
                Lines(area, neighbors, true), threshold);
            rect.Y = Snap(Clamp(rect.Y, area.Top, bottom), rect.Height, area.Top, bottom,
                Lines(area, neighbors, false), threshold);
            return rect;
        }

        internal static Rectangle Resize(Rectangle proposed, Rectangle area, IEnumerable<Rectangle> neighbors,
            int threshold, PlannerFit fit, bool left, bool top)
        {
            int x = left ? proposed.Right : proposed.Left, y = top ? proposed.Bottom : proposed.Top;
            int maxWidth = left ? x - area.Left : area.Right - x;
            int maxHeight = top ? y - area.Top : area.Bottom - y;
            if (maxWidth <= 0 || maxHeight <= 0) return Rectangle.Empty;
            int minWidth = Math.Min(MinimumEdge, maxWidth), minHeight = Math.Min(MinimumEdge, maxHeight);
            int width = Clamp(proposed.Width, minWidth, maxWidth);
            int height = Clamp(proposed.Height, minHeight, maxHeight);
            double ratio = Aspect(fit);
            if (fit != PlannerFit.Fill)
            {
                // Project the pointer onto the aspect-locked diagonal. Dragging along
                // either axis adjusts both dimensions while the opposite corner stays put.
                var limit = Fit(new Rectangle(0, 0, maxWidth, maxHeight), fit);
                maxHeight = limit.Height;
                maxWidth = limit.Width;
                minHeight = Math.Min(minHeight, maxHeight);
                minWidth = Math.Min(maxWidth, Pixels(minHeight * ratio));
                height = Clamp(Pixels((proposed.Width * ratio + proposed.Height) / (ratio * ratio + 1)),
                    minHeight, maxHeight);
                width = height == maxHeight ? maxWidth : Pixels(height * ratio);
            }
            int edgeX = left ? x - width : x + width, edgeY = top ? y - height : y + height;
            int snapX = Snap(edgeX, 0, left ? x - maxWidth : x + minWidth, left ? x - minWidth : x + maxWidth,
                Lines(area, neighbors, true), threshold);
            int snapY = Snap(edgeY, 0, top ? y - maxHeight : y + minHeight, top ? y - minHeight : y + maxHeight,
                Lines(area, neighbors, false), threshold);
            int snappedWidth = Math.Abs(x - snapX), snappedHeight = Math.Abs(y - snapY);
            if (fit != PlannerFit.Fill)
            {
                if (snapX != edgeX && (snapY == edgeY || Math.Abs(snapX - edgeX) < Math.Abs(snapY - edgeY) * ratio))
                    snappedHeight = Pixels(snappedWidth / ratio);
                else if (snapY != edgeY)
                    snappedWidth = snappedHeight == maxHeight ? maxWidth : Pixels(snappedHeight * ratio);
            }
            return new Rectangle(left ? x - snappedWidth : x, top ? y - snappedHeight : y, snappedWidth, snappedHeight);
        }
    }
}
