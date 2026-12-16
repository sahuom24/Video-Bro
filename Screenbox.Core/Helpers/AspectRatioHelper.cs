using System;
using System.Collections.Generic;
using System.Globalization;
using Windows.Foundation;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Parses and cycles video aspect-ratio and crop presets.
/// </summary>
public static class AspectRatioHelper
{
    public static IReadOnlyList<string> CyclePresets { get; } = (string[])
    [
        "Fit",
        "Fill",
        "16:9",
        "21:9",
        "4:3"
    ];

    public static bool TryParse(string aspect, out Size size)
    {
        switch (aspect)
        {
            case "Fit":
                size = new Size(0, 0);
                return true;
            case "Fill":
                size = new Size(double.NaN, double.NaN);
                return true;
            default:
                string[] values = aspect.Split(':', StringSplitOptions.RemoveEmptyEntries);
                if (values.Length == 2 &&
                    double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double width) &&
                    double.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double height) &&
                    width > 0 && height > 0)
                {
                    size = new Size(width, height);
                    return true;
                }

                size = default;
                return false;
        }
    }
}
