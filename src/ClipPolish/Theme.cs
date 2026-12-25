using System.Windows;
using System.Windows.Media;

namespace ClipPolish;

/// <summary>明るい・暗いの色と、ガラスの濃さ。色は画面モックと同じ。</summary>
internal static class Theme
{
    public static void Apply(ResourceDictionary resources, bool dark, double glass)
    {
        void Put(string key, byte alpha, uint rgb)
        {
            var brush = new SolidColorBrush(Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            brush.Freeze();
            resources[key] = brush;
        }

        var g = (byte)Math.Round(Math.Clamp(glass, 0, 1) * 255);
        if (dark)
        {
            Put("Ink", 255, 0xEAF3F1);
            Put("Sub", 255, 0xB3C6C4);
            Put("Line", 33, 0xFFFFFF);
            Put("Glass", g, 0x142225);
            Put("Edge", 51, 0xFFFFFF);
            Put("Clear", 33, 0xFFFFFF);
            Put("Field", 66, 0x000000);
            Put("Accent", 255, 0x7FD6CD);
            Put("OnAccent", 255, 0x06282B);
            Put("Coral", 255, 0xFF9478);
            Put("Mark", 87, 0xFF9478);
            Put("Stage", 92, 0x000000);
            Put("Menu", 250, 0x1D2628);
        }
        else
        {
            Put("Ink", 255, 0x14282B);
            Put("Sub", 255, 0x40575A);
            Put("Line", 36, 0x103236);
            Put("Glass", g, 0xF6FBF9);
            Put("Edge", 217, 0xFFFFFF);
            Put("Clear", 204, 0xFFFFFF);
            Put("Field", 158, 0xFFFFFF);
            Put("Accent", 255, 0x0B6468);
            Put("OnAccent", 255, 0xFFFFFF);
            Put("Coral", 255, 0xD2492C);
            Put("Mark", 87, 0xD2492C);
            Put("Stage", 51, 0x14363A);
            Put("Menu", 250, 0xFFFFFF);
        }
    }
}
