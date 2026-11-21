using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using LQAUTO.Core;
using LQAUTO.Modules.CauCa;
using LQAUTO.FiveMServices;

namespace LQAUTO.Modules.CanhBao;

public static class CanhBaoRedLevelDetector
{

    public sealed record HudMeasurement(
        int? HealthPercent,
        int? ArmorPercent,
        int? FoodPercent,
        int? WaterPercent,
        int? OxygenPercent,
        int? StressPercent,
        int? BodyHealthPercent,
        ScreenRegion? HealthRegion,
        ScreenRegion? ArmorRegion,
        ScreenRegion? FoodRegion,
        ScreenRegion? WaterRegion,
        ScreenRegion? OxygenRegion,
        ScreenRegion? StressRegion,
        ScreenRegion? BodyHealthRegion);

    private sealed record SlantedBar(Rectangle Bounds, int PixelCount, double SlantPixels = 0);

    public static HudMeasurement? TryMeasureSlantedHud(string? hexColor = null, int tolerance = 46, string? armorHexColor = null, int armorTolerance = 54, int healthFullWidth = 0, int armorFullWidth = 0, bool calibrateFullBars = false)
    {
        try
        {
            FiveMWindowInfo? window = FiveMTargetService.ResolveWindow();
            if (window == null || !window.IsValid)
                return null;

            // Purely resolution-relative scan area. Do not cap at a fixed pixel
            // size: the HUD scales with the actual FiveM client resolution.
            int scanWidth = Math.Max(1, (int)Math.Round(window.ClientWidth * 0.36));
            int scanHeight = Math.Max(1, (int)Math.Round(window.ClientHeight * 0.58));
            scanWidth = Math.Min(scanWidth, window.ClientWidth);
            scanHeight = Math.Min(scanHeight, window.ClientHeight);

            ScreenRegion scanRegion = new()
            {
                X = window.ClientX,
                Y = window.ClientY + window.ClientHeight - scanHeight,
                Width = scanWidth,
                Height = scanHeight
            };

            // Graphics Capture may not have a frame ready immediately after the main
            // window is hidden. Retry briefly instead of treating that first blank or
            // incomplete frame as a failed HUD detection.
            for (int attempt = 0; attempt < 5; attempt++)
            {
                using Bitmap bitmap = ScreenCaptureService.CaptureRegion(scanRegion);
                HudMeasurement? measured = MeasureSlantedHud(bitmap, scanRegion.X, scanRegion.Y, hexColor, tolerance, armorHexColor, armorTolerance, healthFullWidth, armorFullWidth, calibrateFullBars);
                if (measured != null)
                    return measured;

                if (attempt < 4)
                    Thread.Sleep(140);
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    public static HudMeasurement? MeasureSlantedHud(Bitmap bitmap, int captureX = 0, int captureY = 0, string? hexColor = null, int tolerance = 46, string? armorHexColor = null, int armorTolerance = 54, int healthFullWidth = 0, int armorFullWidth = 0, bool calibrateFullBars = false)
    {
        List<SlantedBar> bars = FindSlantedRedBars(bitmap, hexColor, tolerance);
        int maximumTopBarWidth = Math.Max(4, (int)Math.Round(bitmap.Width * 0.20));
        double rowTolerance = Math.Max(2, bitmap.Height * 0.026);
        double minimumStep = Math.Max(3, bitmap.Width * 0.025);
        double maximumStep = Math.Max(minimumStep + 1, bitmap.Width * 0.30);
        List<SlantedBar>? topBars = FindBestFiveBarRow(bars, maximumTopBarWidth, rowTolerance, minimumStep, maximumStep);
        if (topBars == null && !string.IsNullOrWhiteSpace(hexColor))
        {
            // Lighting, recording filters and server-side HUD effects can shift the
            // saved RGB value. The geometry is distinctive enough to safely retry
            // with the generic saturated HUD-color classifier.
            bars = FindSlantedRedBars(bitmap, null, tolerance);
            topBars = FindBestFiveBarRow(bars, maximumTopBarWidth, rowTolerance, minimumStep, maximumStep);
        }

        if (topBars == null)
            return null;

        topBars = topBars.OrderBy(bar => bar.Bounds.Left).ToList();
        double step = MedianDouble(topBars.Zip(topBars.Skip(1), (left, right) => (double)(right.Bounds.Left - left.Bounds.Left)));
        if (step < minimumStep)
            return null;

        // Slot 3 is oxygen and is the canonical geometry supplied by the HUD.
        int topTrackWidth = Math.Max(8, topBars[2].Bounds.Width);
        int clusterLeft = topBars[0].Bounds.Left;
        int clusterRight = topBars[^1].Bounds.Left + topTrackWidth;
        // The long health/armor rails do not start at the first small meter's
        // left edge. On the slanted HUD they are inset by roughly 0.4 slot;
        // using the whole five-slot span made a visually full rail read 91-93%.
        int longTrackLeft = clusterLeft + (int)Math.Round(step * 0.40);
        int longTrackWidth = Math.Max(topTrackWidth * 3, clusterRight - longTrackLeft);
        int topCenterY = (int)Math.Round(topBars.Average(bar => bar.Bounds.Top + bar.Bounds.Height / 2.0));

        List<SlantedBar> healthBars = bars
            .Where(bar => bar.Bounds.Top + bar.Bounds.Height / 2.0 > topCenterY + Math.Max(8, topBars.Max(item => item.Bounds.Height)))
            .Where(bar => bar.Bounds.Width >= topTrackWidth * 1.45)
            .Where(bar => Math.Abs(bar.Bounds.Left - clusterLeft) <= Math.Max(24, (int)Math.Round(step)))
            .OrderBy(bar => bar.Bounds.Top + bar.Bounds.Height / 2.0)
            .Take(1)
            .ToList();

        List<SlantedBar> armorSegments = FindSlantedBlueBars(bitmap, armorHexColor, armorTolerance)
            .Where(bar => bar.Bounds.Top + bar.Bounds.Height / 2.0 > topCenterY + Math.Max(8, topBars.Max(item => item.Bounds.Height)))
            .Where(bar => bar.Bounds.Width >= topTrackWidth * 0.45)
            .Where(bar => bar.Bounds.Left < clusterLeft + longTrackWidth)
            .Where(bar => bar.Bounds.Right > clusterLeft - Math.Max(24, (int)Math.Round(step)))
            .OrderBy(bar => bar.Bounds.Top + bar.Bounds.Height / 2.0)
            .ToList();

        int? Percent(SlantedBar? bar, int fullWidth)
        {
            if (bar == null)
                return null;

            if (bar.PixelCount == 0 || bar.Bounds.Width == 0)
                return 0;

            // The new HUD is a slanted parallelogram. Its horizontal bounding width
            // includes the small skew at both ends, and that same skew is also present
            // at 100%, so the width ratio remains stable after clamping.
            int measured = Math.Clamp((int)Math.Round(bar.Bounds.Width * 100.0 / Math.Max(1, fullWidth)), 1, 100);
            // Anti-aliased slanted tips can remove the final 1-3% of colored
            // pixels even when the game reports a completely full rail.
            return measured >= 97 ? 100 : measured;
        }

        ScreenRegion RegionFor(SlantedBar? bar, int fullWidth, int fallbackLeft, int fallbackTop)
        {
            Rectangle bounds = bar?.Bounds ?? new Rectangle(fallbackLeft, fallbackTop, fullWidth, Math.Max(4, topBars.Max(item => item.Bounds.Height)));
            return new ScreenRegion
            {
                X = captureX + (bar?.Bounds.Left ?? fallbackLeft),
                Y = captureY + bounds.Top,
                Width = fullWidth,
                Height = Math.Max(4, bounds.Height),
                IsSlantedHud = true,
                HudSlantRatio = Math.Clamp(
                    (bar?.SlantPixels ?? Math.Max(2, bounds.Height * 0.45)) / Math.Max(4, bounds.Height),
                    0.12,
                    0.82)
            };
        }

        SlantedBar? health = healthBars.ElementAtOrDefault(0);
        SlantedBar? armor = MergeArmorSegments(armorSegments);
        int measuredHealthWidth = health?.Bounds.Width ?? longTrackWidth;
        int measuredArmorWidth = armor?.Bounds.Width ?? measuredHealthWidth;
        int healthTrackWidth = calibrateFullBars && health != null
            ? measuredHealthWidth
            : healthFullWidth > 0 ? healthFullWidth : longTrackWidth;
        int armorTrackWidth = calibrateFullBars && armor != null
            ? measuredArmorWidth
            : armorFullWidth > 0 ? armorFullWidth : healthTrackWidth;
        int bottomStartY = topCenterY + Math.Max(10, topBars.Max(item => item.Bounds.Height) * 2);

        // Oxy (slot 3 / index 2) is the stable full reference for all five
        // small meters. Never let each meter's current fill redefine its region.
        SlantedBar oxygenReference = topBars[2];
        int referenceHeight = Math.Max(4, oxygenReference.Bounds.Height);
        double rowStepY = MedianDouble(topBars.Zip(topBars.Skip(1), (left, right) =>
            (right.Bounds.Top + right.Bounds.Height / 2.0) - (left.Bounds.Top + left.Bounds.Height / 2.0)));
        ScreenRegion[] topRegions = Enumerable.Range(0, 5)
            .Select(index =>
            {
                int slotLeft = (int)Math.Round(clusterLeft + index * step);
                int slotTop = (int)Math.Round(
                    oxygenReference.Bounds.Top + (index - 2) * rowStepY);
                SlantedBar referenceSlot = new(
                    new Rectangle(slotLeft, slotTop, topTrackWidth, referenceHeight),
                    oxygenReference.PixelCount,
                    oxygenReference.SlantPixels);
                return RegionFor(referenceSlot, topTrackWidth, slotLeft, slotTop);
            })
            .ToArray();

        return new HudMeasurement(
            Percent(health, healthTrackWidth),
            Percent(armor, armorTrackWidth),
            Percent(topBars[0], topTrackWidth),
            Percent(topBars[1], topTrackWidth),
            Percent(topBars[2], topTrackWidth),
            Percent(topBars[3], topTrackWidth),
            Percent(topBars[4], topTrackWidth),
            health == null ? null : RegionFor(health, healthTrackWidth, health.Bounds.Left, bottomStartY),
            armor == null ? null : RegionFor(armor, armorTrackWidth, armor.Bounds.Left, bottomStartY + Math.Max(8, topBars.Max(item => item.Bounds.Height) + 3)),
            topRegions[0],
            topRegions[1],
            topRegions[2],
            topRegions[3],
            topRegions[4]);
    }

    private static List<SlantedBar> FindSlantedRedBars(Bitmap bitmap, string? hexColor, int tolerance)
        => FindSlantedBars(bitmap, pixel => IsHudSignalColor(pixel, hexColor, tolerance));

    private static List<SlantedBar> FindSlantedBlueBars(Bitmap bitmap, string? hexColor, int tolerance)
    {
        if (TryParseHexColor(hexColor, out Color target))
        {
            int strictTolerance = Math.Clamp(tolerance, 0, 120);
            return FindSlantedBars(bitmap, pixel =>
                ColorDistance(pixel, target) <= strictTolerance);
        }

        // Generic blue detection is a migration fallback only. Once the user
        // has picked an armor color, unrelated blue UI/world pixels must never
        // be allowed to create a fake armor bar.
        return FindSlantedBars(bitmap, IsArmorBlue);
    }

    private static double ColorDistance(Color left, Color right)
    {
        int dr = left.R - right.R;
        int dg = left.G - right.G;
        int db = left.B - right.B;
        return Math.Sqrt(dr * dr + dg * dg + db * db);
    }

    private static List<SlantedBar> FindSlantedBars(Bitmap bitmap, Func<Color, bool> isSignalColor)
    {
        int width = bitmap.Width;
        int height = bitmap.Height;
        // At 1440p the long health/armor parallelogram is commonly 28-34 px
        // tall. The previous fixed 24 px ceiling silently discarded it even
        // though the five small meters were found correctly.
        int minimumComponentWidth = Math.Max(3, (int)Math.Round(width * 0.006));
        int minimumComponentPixels = Math.Max(4, (int)Math.Round(width * height * 0.000012));
        int maximumBarHeight = Math.Max(4, (int)Math.Round(height * 0.13));
        bool[,] visited = new bool[width, height];
        int[] queueX = new int[width * height];
        int[] queueY = new int[width * height];
        List<SlantedBar> bars = new();

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (visited[x, y] || !isSignalColor(bitmap.GetPixel(x, y)))
                    continue;

                int head = 0;
                int tail = 0;
                int minX = x;
                int maxX = x;
                int minY = y;
                int maxY = y;
                visited[x, y] = true;
                queueX[tail] = x;
                queueY[tail++] = y;

                while (head < tail)
                {
                    int currentX = queueX[head];
                    int currentY = queueY[head++];
                    minX = Math.Min(minX, currentX);
                    maxX = Math.Max(maxX, currentX);
                    minY = Math.Min(minY, currentY);
                    maxY = Math.Max(maxY, currentY);

                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0)
                                continue;

                            int nextX = currentX + dx;
                            int nextY = currentY + dy;
                            if (nextX < 0 || nextY < 0 || nextX >= width || nextY >= height || visited[nextX, nextY])
                                continue;

                            if (!isSignalColor(bitmap.GetPixel(nextX, nextY)))
                                continue;

                            visited[nextX, nextY] = true;
                            queueX[tail] = nextX;
                            queueY[tail++] = nextY;
                        }
                    }
                }

                Rectangle bounds = Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
                if (tail < minimumComponentPixels || bounds.Width < minimumComponentWidth || bounds.Height < 2 || bounds.Height > maximumBarHeight)
                    continue;

                if (bounds.Width / (double)Math.Max(1, bounds.Height) < 1.65)
                    continue;

                double density = tail / (double)Math.Max(1, bounds.Width * bounds.Height);
                if (density < 0.18)
                    continue;

                int edgeSpan = Math.Max(2, bounds.Width / 5);
                long leftY = 0;
                long rightY = 0;
                int leftCount = 0;
                int rightCount = 0;
                for (int index = 0; index < tail; index++)
                {
                    if (queueX[index] < bounds.Left + edgeSpan)
                    {
                        leftY += queueY[index];
                        leftCount++;
                    }
                    if (queueX[index] >= bounds.Right - edgeSpan)
                    {
                        rightY += queueY[index];
                        rightCount++;
                    }
                }
                double slant = leftCount > 0 && rightCount > 0
                    ? leftY / (double)leftCount - rightY / (double)rightCount
                    : bounds.Height * 0.45;
                bars.Add(new SlantedBar(bounds, tail, Math.Clamp(slant, 1.0, bounds.Height * 0.9)));
            }
        }

        return bars;
    }

    private static List<SlantedBar>? FindBestFiveBarRow(
        List<SlantedBar> bars,
        int maximumTopBarWidth,
        double rowTolerance,
        double minimumStep,
        double maximumStep)
    {
        List<SlantedBar>? best = null;
        double bestScore = double.MinValue;

        foreach (SlantedBar anchor in bars)
        {
            int anchorCenterY = anchor.Bounds.Top + anchor.Bounds.Height / 2;
            List<SlantedBar> row = bars
                .Where(bar => Math.Abs((bar.Bounds.Top + bar.Bounds.Height / 2) - anchorCenterY) <= rowTolerance)
                .Where(bar => bar.Bounds.Width <= maximumTopBarWidth)
                .OrderBy(bar => bar.Bounds.Left)
                .ToList();

            for (int visibleCount = Math.Min(5, row.Count); visibleCount >= 4; visibleCount--)
            {
                for (int start = 0; start + visibleCount <= row.Count; start++)
                {
                    List<SlantedBar> visible = row.Skip(start).Take(visibleCount).ToList();
                    List<SlantedBar>? candidate = ExpandHudRowToFiveSlots(visible, minimumStep, maximumStep);
                    if (candidate == null)
                        continue;

                    double[] gaps = candidate.Zip(candidate.Skip(1), (left, right) => (double)(right.Bounds.Left - left.Bounds.Left)).ToArray();
                    double medianGap = MedianDouble(gaps);
                    double maxGapError = gaps.Max(gap => Math.Abs(gap - medianGap) / medianGap);
                    double ySpread = visible.Max(bar => bar.Bounds.Top + bar.Bounds.Height / 2.0) - visible.Min(bar => bar.Bounds.Top + bar.Bounds.Height / 2.0);
                    double score = visible.Sum(bar => bar.PixelCount) + visibleCount * 80.0 - maxGapError * 180.0 - ySpread * 5.0;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = candidate;
                    }
                }
            }
        }

        return best;
    }

    private static List<SlantedBar>? ExpandHudRowToFiveSlots(List<SlantedBar> visible, double minimumStep, double maximumStep)
    {
        visible = visible.OrderBy(bar => bar.Bounds.Left).ToList();
        if (visible.Count == 5)
        {
            double[] fiveGaps = visible.Zip(visible.Skip(1), (left, right) => (double)(right.Bounds.Left - left.Bounds.Left)).ToArray();
            double step = MedianDouble(fiveGaps);
            if (step < minimumStep || step > maximumStep || fiveGaps.Any(gap => Math.Abs(gap - step) / step > 0.42))
                return null;

            return visible;
        }

        if (visible.Count != 4)
            return null;

        double[] gaps = visible.Zip(visible.Skip(1), (left, right) => (double)(right.Bounds.Left - left.Bounds.Left)).ToArray();
        double stepEstimate = gaps.OrderBy(gap => gap).Take(2).Average();
        if (stepEstimate < minimumStep || stepEstimate > maximumStep)
            return null;

        int missingGapIndex = Array.FindIndex(gaps, gap => gap > stepEstimate * 1.55 && gap < stepEstimate * 2.45);
        if (missingGapIndex < 0)
        {
            // A 0% top meter has no colored component. Most commonly this is the
            // fifth (stress/body) slot, so four evenly spaced visible fills must
            // still be accepted and the empty trailing slot inferred.
            double regularStep = MedianDouble(gaps);
            if (regularStep < minimumStep || regularStep > maximumStep ||
                gaps.Any(gap => Math.Abs(gap - regularStep) / regularStep > 0.35))
                return null;

            SlantedBar last = visible[^1];
            int trailingLeft = (int)Math.Round(last.Bounds.Left + regularStep);
            int trailingTop = (int)Math.Round(visible.Average(bar => bar.Bounds.Top));
            int trailingHeight = Math.Max(2, (int)Math.Round(visible.Average(bar => bar.Bounds.Height)));
            visible.Add(new SlantedBar(new Rectangle(trailingLeft, trailingTop, 0, trailingHeight), 0));
            return visible;
        }

        if (gaps.Where((_, index) => index != missingGapIndex).Any(gap => Math.Abs(gap - stepEstimate) / stepEstimate > 0.35))
            return null;

        SlantedBar left = visible[missingGapIndex];
        SlantedBar right = visible[missingGapIndex + 1];
        int inferredLeft = (int)Math.Round(left.Bounds.Left + stepEstimate);
        int inferredTop = (int)Math.Round((left.Bounds.Top + right.Bounds.Top) / 2.0);
        int inferredHeight = Math.Max(2, (int)Math.Round((left.Bounds.Height + right.Bounds.Height) / 2.0));
        SlantedBar emptySlot = new(new Rectangle(inferredLeft, inferredTop, 0, inferredHeight), 0);

        List<SlantedBar> expanded = new(visible);
        expanded.Insert(missingGapIndex + 1, emptySlot);
        return expanded;
    }

    private static double MedianDouble(IEnumerable<double> values)
    {
        double[] sorted = values.OrderBy(value => value).ToArray();
        if (sorted.Length == 0)
            return 0;

        int middle = sorted.Length / 2;
        return sorted.Length % 2 == 0
            ? (sorted[middle - 1] + sorted[middle]) / 2.0
            : sorted[middle];
    }

    private static SlantedBar? MergeArmorSegments(List<SlantedBar> segments)
    {
        if (segments.Count == 0)
            return null;

        // The blue armor rail is visually one bar, but diagonal dark separators
        // split its colored fill into several disconnected components. Select the
        // strongest horizontal row and merge its segments before measuring width.
        List<SlantedBar>? bestRow = null;
        int bestPixels = 0;
        foreach (SlantedBar anchor in segments)
        {
            double centerY = anchor.Bounds.Top + anchor.Bounds.Height / 2.0;
            List<SlantedBar> row = segments
                .Where(item => Math.Abs((item.Bounds.Top + item.Bounds.Height / 2.0) - centerY) <= 30)
                .OrderBy(item => item.Bounds.Left)
                .ToList();
            int pixels = row.Sum(item => item.PixelCount);
            if (pixels > bestPixels)
            {
                bestPixels = pixels;
                bestRow = row;
            }
        }

        if (bestRow == null || bestRow.Count == 0)
            return null;

        int left = bestRow.Min(item => item.Bounds.Left);
        int top = bestRow.Min(item => item.Bounds.Top);
        int right = bestRow.Max(item => item.Bounds.Right);
        int bottom = bestRow.Max(item => item.Bounds.Bottom);
        SlantedBar first = bestRow[0];
        SlantedBar last = bestRow[^1];
        double rowRise = (first.Bounds.Top + first.Bounds.Height / 2.0) -
                         (last.Bounds.Top + last.Bounds.Height / 2.0);
        double slant = Math.Max(bestRow.Average(item => item.SlantPixels), rowRise);
        return new SlantedBar(
            Rectangle.FromLTRB(left, top, right, bottom),
            bestRow.Sum(item => item.PixelCount),
            Math.Clamp(slant, 1.0, Math.Max(1, bottom - top) * 0.9));
    }


    public static IReadOnlyList<ScreenRegion> DetectHudRegionsFromBottomFifth()
    {
        HudMeasurement hud = TryMeasureSlantedHud()
            ?? throw new InvalidOperationException("Không detect được HUD nghiêng mới ở góc trái dưới FiveM.");

        ScreenRegion?[] detected =
        [
            hud.HealthRegion,
            hud.ArmorRegion,
            hud.FoodRegion,
            hud.WaterRegion,
            hud.OxygenRegion,
            hud.StressRegion,
            hud.BodyHealthRegion
        ];

        // Giáp là tùy chọn và không được tạo vùng giả khi người chơi chưa mặc giáp.
        return detected
            .Where(region => region != null)
            .Select(region => FiveMTargetService.MakeRelativeIfTargetActive(region!))
            .ToList();
    }

    public static Color DetectHudFillColorFromClickPoint(int screenX, int screenY)
    {
        int captureSize = 24;
        int captureX = screenX - captureSize / 2;
        int captureY = screenY - captureSize / 2;
        using Bitmap bitmap = ScreenCaptureService.CaptureRegion(new ScreenRegion { X = captureX, Y = captureY, Width = captureSize, Height = captureSize });

        Color best = bitmap.GetPixel(Math.Clamp(screenX - captureX, 0, bitmap.Width - 1), Math.Clamp(screenY - captureY, 0, bitmap.Height - 1));
        int bestScore = -1;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                Color px = bitmap.GetPixel(x, y);
                int max = Math.Max(px.R, Math.Max(px.G, px.B));
                int min = Math.Min(px.R, Math.Min(px.G, px.B));
                int score = (max - min) + max;
                if (score > bestScore && max >= 70)
                {
                    best = px;
                    bestScore = score;
                }
            }
        }

        return best;
    }

    private static bool IsHudSignalColor(Color pixel)
    {
        int max = Math.Max(pixel.R, Math.Max(pixel.G, pixel.B));
        int min = Math.Min(pixel.R, Math.Min(pixel.G, pixel.B));
        bool saturated = max >= 115 && max - min >= 55;
        bool notWhiteUiText = !(pixel.R > 215 && pixel.G > 215 && pixel.B > 215);
        bool notDark = max >= 105;

        return saturated && notWhiteUiText && notDark;
    }

    private static bool IsArmorBlue(Color pixel)
    {
        // Armor uses a bright cyan-blue fill. Keep this deliberately separate
        // from the red HUD classifier so health and armor cannot swap when both
        // long bars are visible.
        return pixel.B >= 125 &&
               pixel.G >= 75 &&
               pixel.B - pixel.R >= 45 &&
               pixel.G - pixel.R >= 20;
    }

    private static bool IsHudSignalColor(Color pixel, string? hexColor, int tolerance)
    {
        if (TryParseHexColor(hexColor, out Color target))
        {
            tolerance = Math.Clamp(tolerance, 0, 120);
            int dr = pixel.R - target.R;
            int dg = pixel.G - target.G;
            int db = pixel.B - target.B;
            double distance = Math.Sqrt(dr * dr + dg * dg + db * db);
            return distance <= tolerance && Math.Max(pixel.R, Math.Max(pixel.G, pixel.B)) >= 45;
        }

        return IsHudSignalColor(pixel);
    }

    private static bool TryParseHexColor(string? hex, out Color color)
    {
        color = Color.Empty;
        if (string.IsNullOrWhiteSpace(hex))
            return false;
        string value = hex.Trim().TrimStart('#');
        if (value.Length != 6)
            return false;
        try
        {
            int r = Convert.ToInt32(value.Substring(0, 2), 16);
            int g = Convert.ToInt32(value.Substring(2, 2), 16);
            int b = Convert.ToInt32(value.Substring(4, 2), 16);
            color = Color.FromArgb(r, g, b);
            return true;
        }
        catch
        {
            return false;
        }
    }
}


