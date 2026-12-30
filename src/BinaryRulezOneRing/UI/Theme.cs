using System.Drawing;

namespace BinaryRulezOneRing.UI
{
    /// <summary>The colours of the other BinaryRulez windows, with the gold of the ring.</summary>
    internal static class Theme
    {
        public static readonly Color Back = Color.FromArgb(24, 27, 36), Card = Color.FromArgb(38, 43, 56), CardHover = Color.FromArgb(52, 58, 75),
            Track = Color.FromArgb(60, 66, 84), Fore = Color.FromArgb(240, 242, 247), Muted = Color.FromArgb(170, 176, 190), Off = Color.FromArgb(115, 121, 137),
            Accent = Color.FromArgb(255, 190, 60), AccentHover = Color.FromArgb(255, 208, 110), Good = Color.FromArgb(110, 210, 130),
            Warning = Color.FromArgb(255, 160, 80), Bad = Color.FromArgb(255, 110, 100);

        /// <param name="points">At 100 % scaling.</param>
        public static Font Font(float points, float scale, bool bold = false) =>
            new Font(bold ? "Segoe UI Semibold" : "Segoe UI", points * scale * 96 / 72, GraphicsUnit.Pixel);
    }
}
