namespace CommunityToolkit.Maui.Core
{
}

namespace CommunityToolkit.Maui.Core.Extensions
{
    internal static class ColorConversionExtensions
    {
        public static byte GetByteRed(this Microsoft.Maui.Graphics.Color color) => toByte(color.Red);

        public static byte GetByteGreen(this Microsoft.Maui.Graphics.Color color) => toByte(color.Green);

        public static byte GetByteBlue(this Microsoft.Maui.Graphics.Color color) => toByte(color.Blue);

        private static byte toByte(float channel) => (byte)Math.Round(Math.Clamp(channel, 0f, 1f) * 255f);
    }
}
