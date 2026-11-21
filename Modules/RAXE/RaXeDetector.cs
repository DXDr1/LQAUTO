using System;
using System.Collections.Generic;
using System.Drawing;
using LQAUTO.FiveMServices;
using LQAUTO.Modules.CauCa;

namespace LQAUTO.Modules.RaXe;

public sealed class RaXeDetector
{
    private const int AngleBins = 360;
    private Color _redColor = Color.FromArgb(229, 38, 45);
    private double _redColorMatchThreshold = 0.96;

    public RaXeDetectionResult Detect(ScreenRegion? scanRegion, string redColorHex = "#E5262D", double redColorMatchThreshold = 0.96)
    {
        try
        {
            _redColor = ParseColor(redColorHex, Color.FromArgb(229, 38, 45));
            _redColorMatchThreshold = Math.Clamp(redColorMatchThreshold, 0.80, 1.00);

            ScreenRegion region = scanRegion ?? CreateDefaultScanRegion();
            using Bitmap bitmap = ScreenCaptureService.CaptureRegion(region);
            return DetectBitmap(bitmap, region);
        }
        catch (Exception ex)
        {
            return RaXeDetectionResult.NotFound(ex.Message);
        }
    }

    public RaXeDetectionResult DetectBitmap(Bitmap bitmap, ScreenRegion region)
    {
        if (bitmap.Width < 40 || bitmap.Height < 40)
            return RaXeDetectionResult.NotFound("Vùng quét quá nhỏ").WithRegion(region);

        CircleEstimate circle = EstimateCircle(bitmap);
        if (!circle.IsValid)
            return RaXeDetectionResult.NotFound("Không thấy vòng puzzle").WithRegion(region);

        if (!HasRingSupport(bitmap, circle)) { return RaXeDetectionResult.NotFound("Khong thay vong puzzle").WithRegion(region); } else if (!HasCenterPrompt(bitmap, circle))
            return RaXeDetectionResult.NotFound("Không thấy phím E").WithRegion(region);

        DetectionStats stats = BuildPolarStats(bitmap, circle);
        if (stats.RedPixelCount < 10)
            return RaXeDetectionResult.NotFound("Không thấy màu đỏ").WithRegion(region);

        if (stats.AllRedPixelCount > 0 && stats.RedPixelCount < stats.AllRedPixelCount * 0.55)
            return RaXeDetectionResult.NotFound("Mau do khong nam tren vong puzzle").WithRegion(region);

        int targetBins = CountTargetBins(stats);
        if (targetBins < 8 || targetBins > 140)
            return RaXeDetectionResult.NotFound("Vung do khong hop le").WithRegion(region);

        bool[] targetMask = BuildTargetArcMask(stats);
        TargetArcInfo targetInfo = GetTargetArcInfo(targetMask);
        int indicatorAngle = FindIndicatorAngle(stats);
        if (indicatorAngle < 0)
            return RaXeDetectionResult.NotFound("Chưa thấy kim đỏ").WithRegion(region);

        bool aligned = IsInsideTargetArc(targetMask, indicatorAngle);
        double confidence = ComputeConfidence(stats, indicatorAngle, aligned);
        int targetDistance = DistanceToMask(targetMask, indicatorAngle);

        return new RaXeDetectionResult(
            aligned,
            confidence,
            indicatorAngle,
            targetBins,
            stats.RedPixelCount,
            aligned ? "Kim đỏ nằm trong vùng đỏ" : "Kim đỏ chưa vào vùng đỏ",
            region,
            targetInfo.StartAngle,
            targetInfo.EndAngle,
            targetDistance);
    }

    private static ScreenRegion CreateDefaultScanRegion()
    {
        FiveMWindowInfo? window = FiveMTargetService.ResolveWindow();
        if (window == null || !window.IsValid || window.ClientWidth < 100 || window.ClientHeight < 100)
            throw new InvalidOperationException("Không tìm thấy cửa sổ FiveM.");

        int size = Math.Max(80, (int)Math.Round(Math.Min(window.ClientWidth, window.ClientHeight) * 0.22));
        int x = Math.Max(0, (window.ClientWidth - size) / 2);
        int y = Math.Max(0, (window.ClientHeight - size) / 2);

        return new ScreenRegion
        {
            X = window.ClientX + x,
            Y = window.ClientY + y,
            Width = Math.Min(size, window.ClientWidth),
            Height = Math.Min(size, window.ClientHeight),
            IsRelativeToFiveM = true,
            BaseClientWidth = window.ClientWidth,
            BaseClientHeight = window.ClientHeight,
            RelativeX = x / (double)window.ClientWidth,
            RelativeY = y / (double)window.ClientHeight,
            RelativeWidth = Math.Min(size, window.ClientWidth) / (double)window.ClientWidth,
            RelativeHeight = Math.Min(size, window.ClientHeight) / (double)window.ClientHeight
        };
    }

    private CircleEstimate EstimateCircle(Bitmap bitmap)
    {
        CircleEstimate fallback = new(
            bitmap.Width / 2.0,
            bitmap.Height / 2.0,
            Math.Min(bitmap.Width, bitmap.Height) * 0.48,
            Math.Min(bitmap.Width, bitmap.Height) >= 40);

        CircleEstimate redEstimate = EstimateCircleFromRedPixels(bitmap, fallback.X, fallback.Y);
        if (redEstimate.IsValid)
            return redEstimate;

        bool[,] mask = new bool[bitmap.Width, bitmap.Height];
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                Color c = bitmap.GetPixel(x, y);
                mask[x, y] = IsRingPixel(c);
            }
        }

        List<Component> components = FindComponents(mask, bitmap.Width, bitmap.Height, minArea: 35);
        double centerX = bitmap.Width / 2.0;
        double centerY = bitmap.Height / 2.0;
        Component? best = null;
        double bestScore = double.NegativeInfinity;

        foreach (Component component in components)
        {
            int width = component.Right - component.Left + 1;
            int height = component.Bottom - component.Top + 1;
            if (width < 34 || height < 34 || width > bitmap.Width * 1.05 || height > bitmap.Height * 1.05)
                continue;

            double aspect = Math.Min(width, height) / (double)Math.Max(width, height);
            if (aspect < 0.88)
                continue;

            double componentX = (component.Left + component.Right) / 2.0;
            double componentY = (component.Top + component.Bottom) / 2.0;
            double distance = Distance(componentX, componentY, centerX, centerY);
            double score = component.Area * aspect - distance * 5.0;
            if (score > bestScore)
            {
                bestScore = score;
                best = component;
            }
        }

        if (best == null)
            return fallback with { IsValid = false };

        double radius = ((best.Value.Right - best.Value.Left + 1) + (best.Value.Bottom - best.Value.Top + 1)) / 4.0;
        double maxSupportedRadius = Math.Min(bitmap.Width, bitmap.Height) * 0.38;
        if (radius < 10 || radius > maxSupportedRadius)
            return fallback with { IsValid = false };

        return new CircleEstimate(
            fallback.X,
            fallback.Y,
            radius,
            radius >= 18);
    }

    private CircleEstimate EstimateCircleFromRedPixels(Bitmap bitmap, double centerX, double centerY)
    {
        int maxRadius = Math.Max(1, (int)Math.Floor(Math.Min(bitmap.Width, bitmap.Height) * 0.38));
        int minRadius = Math.Max(8, (int)Math.Floor(Math.Min(bitmap.Width, bitmap.Height) * 0.08));
        int[] radiusBins = new int[maxRadius + 1];
        int candidatePixels = 0;

        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                Color c = bitmap.GetPixel(x, y);
                if (!IsRedPixel(c))
                    continue;

                double dx = x - centerX;
                double dy = y - centerY;
                int radius = (int)Math.Round(Math.Sqrt(dx * dx + dy * dy));
                if (radius < minRadius || radius > maxRadius)
                    continue;

                candidatePixels++;
                radiusBins[radius]++;
            }
        }

        int bestRadius = -1;
        int bestScore = 0;
        for (int radius = minRadius; radius <= maxRadius; radius++)
        {
            int score = 0;
            for (int offset = -2; offset <= 2; offset++)
            {
                int index = radius + offset;
                if (index >= minRadius && index <= maxRadius)
                    score += radiusBins[index];
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestRadius = radius;
            }
        }

        if (bestRadius < 0 || bestScore < 10 || bestScore < candidatePixels * 0.36)
            return new CircleEstimate(centerX, centerY, 0, false);

        int weightedPixels = 0;
        double weightedRadius = 0;
        for (int offset = -3; offset <= 3; offset++)
        {
            int index = bestRadius + offset;
            if (index < minRadius || index > maxRadius)
                continue;

            int pixels = radiusBins[index];
            weightedPixels += pixels;
            weightedRadius += index * pixels;
        }

        double radiusEstimate = weightedPixels > 0 ? weightedRadius / weightedPixels : bestRadius;
        return new CircleEstimate(centerX, centerY, radiusEstimate, radiusEstimate >= 10);
    }

    private DetectionStats BuildPolarStats(Bitmap bitmap, CircleEstimate circle)
    {
        DetectionStats stats = new();
        for (int i = 0; i < AngleBins; i++)
        {
            stats.MinRadius[i] = double.PositiveInfinity;
            stats.IndicatorMinRadius[i] = double.PositiveInfinity;
        }

        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                Color c = bitmap.GetPixel(x, y);
                if (!IsRedPixel(c))
                    continue;

                stats.AllRedPixelCount++;

                double dx = x - circle.X;
                double dy = y - circle.Y;
                double radius = Math.Sqrt(dx * dx + dy * dy);
                if (radius < circle.Radius * 0.16 || radius > circle.Radius * 1.34)
                    continue;

                int angle = NormalizeAngle((int)Math.Round(Math.Atan2(dy, dx) * 180.0 / Math.PI));
                stats.TotalByAngle[angle]++;
                stats.RedPixelCount++;
                stats.MinRadius[angle] = Math.Min(stats.MinRadius[angle], radius);
                stats.MaxRadius[angle] = Math.Max(stats.MaxRadius[angle], radius);

                // Vùng đỏ hợp lệ là cung đỏ nằm trên dải vòng ngoài trong vòng tròn.
                double normalizedRadius = radius / Math.Max(1, circle.Radius);

                if (normalizedRadius >= 0.78 && normalizedRadius <= 1.12)
                    stats.TargetArcByAngle[angle]++;

                // Indicator chạy trên vòng tròn và là một thanh mảnh có trải theo bán kính.
                if (normalizedRadius >= 0.55 && normalizedRadius <= 1.22)
                {
                    stats.IndicatorByAngle[angle]++;
                    stats.IndicatorMinRadius[angle] = Math.Min(stats.IndicatorMinRadius[angle], radius);
                    stats.IndicatorMaxRadius[angle] = Math.Max(stats.IndicatorMaxRadius[angle], radius);
                }
            }
        }

        stats.Radius = circle.Radius;
        return stats;
    }

    private static int FindIndicatorAngle(DetectionStats stats)
    {
        bool[] targetMask = BuildTargetArcMask(stats);
        bool[] indicatorMask = new bool[AngleBins];
        for (int angle = 0; angle < AngleBins; angle++)
        {
            double span = IndicatorMaxRadiusWindow(stats, angle, 1) - IndicatorMinRadiusWindow(stats, angle, 1);
            indicatorMask[angle] = SumWindow(stats.IndicatorByAngle, angle, 1) >= 3 &&
                                   span >= stats.Radius * 0.12;
        }

        int indicatorAngle = FindNarrowRunAngle(stats.IndicatorByAngle, indicatorMask, maxRunLength: 24, excludedMask: targetMask);
        if (indicatorAngle >= 0)
            return indicatorAngle;

        indicatorAngle = FindAdjacentTargetIndicatorAngle(stats, targetMask);
        if (indicatorAngle >= 0)
            return indicatorAngle;

        indicatorAngle = FindMergedTargetIndicatorAngle(stats, targetMask);
        if (indicatorAngle >= 0)
            return indicatorAngle;

        return -1;
    }

    private static bool IsInsideTargetArc(bool[] targetMask, int indicatorAngle)
    {
        return targetMask[indicatorAngle] && CountTargetRunAtAngle(targetMask, indicatorAngle) >= 6;
    }

    private static double ComputeConfidence(DetectionStats stats, int indicatorAngle, bool aligned)
    {
        bool[] targetMask = BuildTargetArcMask(stats);
        int indicatorPixels = SumWindow(stats.IndicatorByAngle, indicatorAngle, 1);
        double span = IndicatorMaxRadiusWindow(stats, indicatorAngle, 1) - IndicatorMinRadiusWindow(stats, indicatorAngle, 1);
        int targetRun = CountTargetRunAtAngle(targetMask, indicatorAngle);

        double radialScore = Math.Clamp(span / Math.Max(1, stats.Radius * 0.34), 0, 1);
        double indicatorScore = Math.Clamp(indicatorPixels / 9.0, 0, 1);
        double targetScore = Math.Clamp(targetRun / 14.0, 0, 1);
        double score = radialScore * 0.42 + indicatorScore * 0.28 + targetScore * 0.30;
        return aligned ? Math.Max(score, 0.92) : Math.Min(score, 0.62);
    }

    private static int CountTargetBins(DetectionStats stats)
    {
        bool[] targetMask = BuildTargetArcMask(stats);
        int count = 0;
        for (int angle = 0; angle < AngleBins; angle++)
        {
            if (targetMask[angle] && CountTargetRunAtAngle(targetMask, angle) >= 6)
                count++;
        }

        return count;
    }

    private static bool[] BuildTargetArcMask(DetectionStats stats)
    {
        bool[] outerMask = BuildOuterRedMask(stats);
        bool[] mask = new bool[AngleBins];
        for (int angle = 0; angle < AngleBins; angle++)
        {
            mask[angle] = outerMask[angle] && CountTargetRunAtAngle(outerMask, angle) >= 10;
        }

        return mask;
    }

    private static bool[] BuildOuterRedMask(DetectionStats stats)
    {
        bool[] mask = new bool[AngleBins];
        for (int angle = 0; angle < AngleBins; angle++)
            mask[angle] = SumWindow(stats.TargetArcByAngle, angle, 1) >= 2;
        return mask;
    }

    private static int FindNarrowRunAngle(int[] weights, bool[] mask, int maxRunLength, bool[]? excludedMask)
    {
        int bestAngle = -1;
        double bestScore = 0;
        bool[] visited = new bool[AngleBins];

        for (int start = 0; start < AngleBins; start++)
        {
            if (!mask[start] || visited[start])
                continue;

            List<int> run = new();
            int angle = start;
            while (mask[angle] && !visited[angle])
            {
                visited[angle] = true;
                run.Add(angle);
                angle = NormalizeAngle(angle + 1);
                if (angle == start)
                    break;
            }

            if (run.Count < 1 || run.Count > maxRunLength)
                continue;

            int totalPixels = 0;
            int excludedAngles = 0;
            double weighted = 0;
            foreach (int item in run)
            {
                if (excludedMask != null && excludedMask[item])
                    excludedAngles++;

                int pixels = weights[item];
                totalPixels += pixels;
                weighted += item * pixels;
            }

            if (excludedAngles > run.Count / 2)
                continue;

            if (totalPixels < 3)
                continue;

            double score = totalPixels / Math.Max(1.0, run.Count);
            if (score > bestScore)
            {
                bestScore = score;
                bestAngle = NormalizeAngle((int)Math.Round(weighted / Math.Max(1, totalPixels)));
            }
        }

        return bestAngle;
    }

    private static int FindAdjacentTargetIndicatorAngle(DetectionStats stats, bool[] targetMask)
    {
        bool[] outerMask = BuildOuterRedMask(stats);
        bool[] protrusionMask = new bool[AngleBins];

        for (int angle = 0; angle < AngleBins; angle++)
        {
            if (!outerMask[angle] || targetMask[angle])
                continue;

            double span = IndicatorMaxRadiusWindow(stats, angle, 1) - IndicatorMinRadiusWindow(stats, angle, 1);
            protrusionMask[angle] = SumWindow(stats.IndicatorByAngle, angle, 1) >= 3 &&
                                    span >= stats.Radius * 0.12 &&
                                    IsNearTargetMask(targetMask, angle, 8);
        }

        int protrusionAngle = FindNarrowRunAngle(stats.IndicatorByAngle, protrusionMask, maxRunLength: 8, excludedMask: null);
        if (protrusionAngle < 0)
            return -1;

        for (int offset = 0; offset <= 8; offset++)
        {
            int left = NormalizeAngle(protrusionAngle - offset);
            if (targetMask[left])
                return left;

            int right = NormalizeAngle(protrusionAngle + offset);
            if (targetMask[right])
                return right;
        }

        return -1;
    }

    private static bool IsNearTargetMask(bool[] targetMask, int angle, int maxOffset)
    {
        for (int offset = 0; offset <= maxOffset; offset++)
        {
            if (targetMask[NormalizeAngle(angle - offset)] || targetMask[NormalizeAngle(angle + offset)])
            {
                return true;
            }
        }

        return false;
    }

    private static int FindMergedTargetIndicatorAngle(DetectionStats stats, bool[] targetMask)
    {
        TargetArcInfo targetInfo = GetTargetArcInfo(targetMask);
        if (!targetInfo.IsValid || targetInfo.Length < 10 || targetInfo.Length > 140)
            return -1;

        List<int> angles = new();
        for (int offset = 0; offset < targetInfo.Length; offset++)
            angles.Add(NormalizeAngle(targetInfo.StartAngle + offset));

        double totalDensity = 0;
        double totalSpan = 0;
        int sampleCount = 0;
        foreach (int angle in angles)
        {
            int density = SumWindow(stats.IndicatorByAngle, angle, 1);
            double span = IndicatorMaxRadiusWindow(stats, angle, 1) - IndicatorMinRadiusWindow(stats, angle, 1);
            if (density <= 0 || span <= 0)
                continue;

            totalDensity += density;
            totalSpan += span;
            sampleCount++;
        }

        if (sampleCount < 8)
            return -1;

        double averageDensity = totalDensity / sampleCount;
        double averageSpan = totalSpan / sampleCount;
        int bestAngle = -1;
        double bestScore = 0;

        foreach (int angle in angles)
        {
            int density = SumWindow(stats.IndicatorByAngle, angle, 1);
            double span = IndicatorMaxRadiusWindow(stats, angle, 1) - IndicatorMinRadiusWindow(stats, angle, 1);
            double densityBoost = density - averageDensity;
            double spanBoost = span - averageSpan;
            if (density < 7)
                continue;

            if (span < stats.Radius * 0.18)
                continue;

            if (densityBoost < 2.0 && spanBoost < stats.Radius * 0.035)
                continue;

            double score = densityBoost * 2.0 + spanBoost / Math.Max(1, stats.Radius * 0.01);
            if (score > bestScore)
            {
                bestScore = score;
                bestAngle = angle;
            }
        }

        return bestAngle;
    }

    private static TargetArcInfo GetTargetArcInfo(bool[] targetMask)
    {
        int bestStart = -1;
        int bestLength = 0;
        int currentStart = -1;
        int currentLength = 0;

        for (int index = 0; index < AngleBins * 2; index++)
        {
            int angle = index % AngleBins;
            if (targetMask[angle])
            {
                if (currentLength == 0)
                    currentStart = index;

                currentLength++;
                int cappedLength = Math.Min(currentLength, AngleBins);
                if (cappedLength > bestLength)
                {
                    bestStart = index - cappedLength + 1;
                    bestLength = cappedLength;
                }
            }
            else
            {
                currentLength = 0;
            }
        }

        if (bestStart < 0 || bestLength <= 0)
            return new TargetArcInfo(-1, -1, 0);

        int start = NormalizeAngle(bestStart);
        int end = NormalizeAngle(bestStart + bestLength - 1);
        return new TargetArcInfo(start, end, bestLength);
    }

    private static int DistanceToMask(bool[] mask, int angle)
    {
        if (angle < 0)
            return 360;

        if (mask[NormalizeAngle(angle)])
            return 0;

        for (int offset = 1; offset < AngleBins / 2; offset++)
        {
            if (mask[NormalizeAngle(angle - offset)] || mask[NormalizeAngle(angle + offset)])
                return offset;
        }

        return 360;
    }

    private static int FindCoveredIndicatorAngle(DetectionStats stats, bool[] targetMask)
    {
        if (CountTargetBins(stats) < 30 || stats.RedPixelCount < 90)
            return -1;

        int bestAngle = -1;
        int bestPixels = 0;
        for (int angle = 0; angle < AngleBins; angle++)
        {
            if (!targetMask[angle])
                continue;

            int pixels = SumWindow(stats.TargetArcByAngle, angle, 2);
            if (pixels > bestPixels)
            {
                bestPixels = pixels;
                bestAngle = angle;
            }
        }

        return bestPixels >= 8 ? bestAngle : -1;
    }

    private static int CountTargetRunAtAngle(bool[] mask, int angle)
    {
        if (!mask[angle])
            return 0;

        int count = 1;
        for (int offset = 1; offset < AngleBins; offset++)
        {
            if (!mask[NormalizeAngle(angle - offset)])
                break;

            count++;
        }

        for (int offset = 1; offset < AngleBins; offset++)
        {
            if (!mask[NormalizeAngle(angle + offset)])
                break;

            count++;
        }

        return Math.Min(count, AngleBins);
    }

    private static int SumWindow(int[] values, int angle, int radius)
    {
        int sum = 0;
        for (int offset = -radius; offset <= radius; offset++)
            sum += values[NormalizeAngle(angle + offset)];
        return sum;
    }

    private static double MinRadiusWindow(DetectionStats stats, int angle, int radius)
    {
        double min = double.PositiveInfinity;
        for (int offset = -radius; offset <= radius; offset++)
            min = Math.Min(min, stats.MinRadius[NormalizeAngle(angle + offset)]);
        return double.IsPositiveInfinity(min) ? 0 : min;
    }

    private static double MaxRadiusWindow(DetectionStats stats, int angle, int radius)
    {
        double max = 0;
        for (int offset = -radius; offset <= radius; offset++)
            max = Math.Max(max, stats.MaxRadius[NormalizeAngle(angle + offset)]);
        return max;
    }

    private static double IndicatorMinRadiusWindow(DetectionStats stats, int angle, int radius)
    {
        double min = double.PositiveInfinity;
        for (int offset = -radius; offset <= radius; offset++)
            min = Math.Min(min, stats.IndicatorMinRadius[NormalizeAngle(angle + offset)]);
        return double.IsPositiveInfinity(min) ? 0 : min;
    }

    private static double IndicatorMaxRadiusWindow(DetectionStats stats, int angle, int radius)
    {
        double max = 0;
        for (int offset = -radius; offset <= radius; offset++)
            max = Math.Max(max, stats.IndicatorMaxRadius[NormalizeAngle(angle + offset)]);
        return max;
    }

    private static List<Component> FindComponents(bool[,] mask, int width, int height, int minArea)
    {
        bool[,] visited = new bool[width, height];
        List<Component> components = new();
        Queue<(int X, int Y)> queue = new();

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (!mask[x, y] || visited[x, y])
                    continue;

                Component component = new(x, y, x, y, 0);
                visited[x, y] = true;
                queue.Enqueue((x, y));

                while (queue.Count > 0)
                {
                    (int cx, int cy) = queue.Dequeue();
                    component.Area++;
                    component.Left = Math.Min(component.Left, cx);
                    component.Top = Math.Min(component.Top, cy);
                    component.Right = Math.Max(component.Right, cx);
                    component.Bottom = Math.Max(component.Bottom, cy);

                    for (int oy = -1; oy <= 1; oy++)
                    {
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            if (ox == 0 && oy == 0)
                                continue;

                            int nx = cx + ox;
                            int ny = cy + oy;
                            if (nx < 0 || ny < 0 || nx >= width || ny >= height || visited[nx, ny] || !mask[nx, ny])
                                continue;

                            visited[nx, ny] = true;
                            queue.Enqueue((nx, ny));
                        }
                    }
                }

                if (component.Area >= minArea)
                    components.Add(component);
            }
        }

        return components;
    }

    private bool HasRingSupport(Bitmap bitmap, CircleEstimate circle)
    {
        bool[] supportedAngles = new bool[AngleBins];
        int supportedCount = 0;

        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                Color c = bitmap.GetPixel(x, y);
                if (!IsGrayRingSupportPixel(c))
                    continue;

                double dx = x - circle.X;
                double dy = y - circle.Y;
                double radius = Math.Sqrt(dx * dx + dy * dy);
                double normalizedRadius = radius / Math.Max(1, circle.Radius);
                if (normalizedRadius < 0.82 || normalizedRadius > 1.18)
                    continue;

                int angle = NormalizeAngle((int)Math.Round(Math.Atan2(dy, dx) * 180.0 / Math.PI));
                if (supportedAngles[angle])
                    continue;

                supportedAngles[angle] = true;
                supportedCount++;
            }
        }

        return supportedCount >= 58 && LongestMaskRun(supportedAngles) >= 75;
    }

    private static int LongestMaskRun(bool[] mask)
    {
        int best = 0;
        int current = 0;
        for (int i = 0; i < mask.Length * 2; i++)
        {
            if (mask[i % mask.Length])
            {
                current++;
                best = Math.Max(best, Math.Min(current, mask.Length));
            }
            else
            {
                current = 0;
            }
        }

        return best;
    }

    private static bool HasCenterPrompt(Bitmap bitmap, CircleEstimate circle)
    {
        int halfSize = Math.Max(8, (int)Math.Round(circle.Radius * 0.32));
        int left = Math.Max(0, (int)Math.Round(circle.X) - halfSize);
        int right = Math.Min(bitmap.Width - 1, (int)Math.Round(circle.X) + halfSize);
        int top = Math.Max(0, (int)Math.Round(circle.Y) - halfSize);
        int bottom = Math.Min(bitmap.Height - 1, (int)Math.Round(circle.Y) + halfSize);
        int brightNeutralPixels = 0;
        int darkPromptPixels = 0;
        int brightLeft = bitmap.Width;
        int brightRight = -1;
        int brightTop = bitmap.Height;
        int brightBottom = -1;
        double weightedX = 0;
        double weightedY = 0;

        for (int y = top; y <= bottom; y++)
        {
            for (int x = left; x <= right; x++)
            {
                Color c = bitmap.GetPixel(x, y);
                int max = Math.Max(c.R, Math.Max(c.G, c.B));
                int min = Math.Min(c.R, Math.Min(c.G, c.B));
                if (max <= 72 && max - min <= 44)
                    darkPromptPixels++;

                if (c.R >= 96 && c.G >= 96 && c.B >= 96 && max - min <= 46)
                {
                    brightNeutralPixels++;
                    brightLeft = Math.Min(brightLeft, x);
                    brightRight = Math.Max(brightRight, x);
                    brightTop = Math.Min(brightTop, y);
                    brightBottom = Math.Max(brightBottom, y);
                    weightedX += x;
                    weightedY += y;
                }
            }
        }

        if (brightNeutralPixels < 6 || brightNeutralPixels > 90)
            return false;

        int brightWidth = brightRight - brightLeft + 1;
        int brightHeight = brightBottom - brightTop + 1;
        if (brightWidth < 3 || brightHeight < 4 || brightWidth > circle.Radius * 0.36 || brightHeight > circle.Radius * 0.46)
            return false;

        double centerDistance = Distance(weightedX / brightNeutralPixels, weightedY / brightNeutralPixels, circle.X, circle.Y);
        if (centerDistance > Math.Max(4, circle.Radius * 0.14))
            return false;

        int area = (right - left + 1) * (bottom - top + 1);
        return darkPromptPixels >= Math.Max(18, area * 0.18);
    }

    private bool IsGrayRingSupportPixel(Color c)
    {
        if (IsRedPixel(c))
            return false;

        int max = Math.Max(c.R, Math.Max(c.G, c.B));
        int min = Math.Min(c.R, Math.Min(c.G, c.B));
        return c.R >= 24 &&
               c.G >= 24 &&
               c.B >= 24 &&
               max <= 150 &&
               max - min <= 58;
    }

    private bool IsRingPixel(Color c)
    {
        return IsRedPixel(c) || (c.R >= 50 && c.R <= 150 &&
                                c.G >= 50 && c.G <= 150 &&
                                c.B >= 50 && c.B <= 150 &&
                                Math.Abs(c.R - c.G) <= 28 &&
                                Math.Abs(c.R - c.B) <= 34 &&
                                Math.Abs(c.G - c.B) <= 28);
    }

    private bool IsRedPixel(Color c)
    {
        return GetRedColorMatch(c) >= _redColorMatchThreshold;
    }

    private double GetRedColorMatch(Color c)
    {
        double dr = c.R - _redColor.R;
        double dg = c.G - _redColor.G;
        double db = c.B - _redColor.B;
        double distance = Math.Sqrt(dr * dr + dg * dg + db * db);
        double maxDistance = Math.Sqrt(255.0 * 255.0 * 3.0);
        return Math.Clamp(1.0 - distance / maxDistance, 0.0, 1.0);
    }

    private static Color ParseColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback;

        string value = hex.Trim();
        if (value.StartsWith("#", StringComparison.Ordinal))
            value = value[1..];

        if (value.Length != 6)
            return fallback;

        try
        {
            int r = Convert.ToInt32(value[0..2], 16);
            int g = Convert.ToInt32(value[2..4], 16);
            int b = Convert.ToInt32(value[4..6], 16);
            return Color.FromArgb(r, g, b);
        }
        catch
        {
            return fallback;
        }
    }

    private static int NormalizeAngle(int angle)
    {
        int value = angle % 360;
        return value < 0 ? value + 360 : value;
    }

    private static double Distance(double x1, double y1, double x2, double y2)
    {
        double dx = x1 - x2;
        double dy = y1 - y2;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static bool Never()
    {
        return DateTime.UtcNow.Ticks < 0;
    }

    private readonly record struct TargetArcInfo(int StartAngle, int EndAngle, int Length)
    {
        public bool IsValid => StartAngle >= 0 && EndAngle >= 0 && Length > 0;
    }

    private readonly record struct CircleEstimate(double X, double Y, double Radius, bool IsValid);

    private struct Component
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Area;

        public Component(int left, int top, int right, int bottom, int area)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
            Area = area;
        }
    }

    private sealed class DetectionStats
    {
        public readonly int[] TotalByAngle = new int[AngleBins];
        public readonly int[] TargetArcByAngle = new int[AngleBins];
        public readonly int[] IndicatorByAngle = new int[AngleBins];
        public readonly double[] MinRadius = new double[AngleBins];
        public readonly double[] MaxRadius = new double[AngleBins];
        public readonly double[] IndicatorMinRadius = new double[AngleBins];
        public readonly double[] IndicatorMaxRadius = new double[AngleBins];
        public int RedPixelCount;
        public int AllRedPixelCount;
        public double Radius;
    }
}

public readonly record struct RaXeDetectionResult(
    bool ShouldPress,
    double Confidence,
    int IndicatorAngle,
    int TargetAngleBins,
    int RedPixels,
    string Reason,
    ScreenRegion? ScanRegion,
    int TargetStartAngle,
    int TargetEndAngle,
    int TargetDistanceDegrees)
{
    public static RaXeDetectionResult NotFound(string reason)
    {
        return new(false, 0, -1, 0, 0, reason, null, -1, -1, 360);
    }

    public RaXeDetectionResult WithRegion(ScreenRegion region)
    {
        return this with { ScanRegion = region };
    }
}
