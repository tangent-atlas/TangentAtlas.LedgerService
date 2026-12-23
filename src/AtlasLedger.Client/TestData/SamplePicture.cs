// <copyright file="SamplePicture.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.TestData
{
    using System;
    using AtlasLedger.Model;

    /// <summary>Draws a made-up person's picture: a sun over hills in colors of their own, so no two look alike.</summary>
    public static class SamplePicture
    {
        private const int Side = 256;

        /// <summary>Draws one.</summary>
        /// <param name="number">The person's number.</param>
        /// <returns>The PNG, the same every time.</returns>
        public static byte[] Draw(int number)
        {
            var hue = (number * 137.5) % 360;   // the golden angle keeps neighbors apart
            var (skyTop, skyLow, sun) = (Color(hue, 0.45, 0.55), Color(hue + 30, 0.60, 0.85), Color(45, 0.35, 1));
            var hills = new[] { Color(hue + 180, 0.30, 0.60), Color(hue + 190, 0.40, 0.42), Color(hue + 200, 0.45, 0.26) };
            var (sunX, sunY, radius) = (70 + ((number * 47) % 116), 62 + ((number * 29) % 40), 24 + ((number * 11) % 14));
            var pixels = new byte[Side * Side * 4];
            for (var y = 0; y < Side; y++)
            {
                for (var x = 0; x < Side; x++)
                {
                    var up = y / (Side - 1.0);
                    var color = Mix(skyTop, skyLow, up);
                    color = Mix(color, sun, Math.Clamp(radius - Math.Sqrt(((x - sunX) * (x - sunX)) + ((y - sunY) * (y - sunY))) + 0.5, 0, 1));
                    for (var hill = 0; hill < hills.Length; hill++)
                    {
                        var ridge = 138 + (hill * 34) + ((20 - (hill * 4)) * Math.Sin((x / (34.0 + (hill * 13))) + (number * 1.7) + (hill * 2.1)));
                        color = Mix(color, hills[hill], Math.Clamp(y - ridge + 0.5, 0, 1));
                    }

                    var at = ((y * Side) + x) * 4;
                    (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = ((byte)(color.Red * 255), (byte)(color.Green * 255), (byte)(color.Blue * 255), 255);
                }
            }

            return new PngPicture(Side, Side, pixels).Encode();
        }

        private static (double Red, double Green, double Blue) Mix((double Red, double Green, double Blue) from, (double Red, double Green, double Blue) to, double share) =>
            (from.Red + ((to.Red - from.Red) * share), from.Green + ((to.Green - from.Green) * share), from.Blue + ((to.Blue - from.Blue) * share));

        private static (double Red, double Green, double Blue) Color(double hue, double saturation, double value)
        {
            double Part(double offset)
            {
                var k = (offset + ((hue % 360) / 60)) % 6;
                return value - (value * saturation * Math.Clamp(Math.Min(k, 4 - k), 0, 1));
            }

            return (Part(5), Part(3), Part(1));
        }
    }
}
