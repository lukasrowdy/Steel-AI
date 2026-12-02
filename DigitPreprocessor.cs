using System;

namespace Steel_AI
{
    /// <summary>
    /// Makes a drawing look like an MNIST digit before the network sees it.
    ///
    /// Why: MNIST digits are not just "the picture shrunk to 28x28". Each one was
    /// cropped to the ink, scaled so its longer side is 20 pixels, then placed in
    /// the 28x28 square so its center of mass sits in the middle. A network trained
    /// on MNIST has only ever seen digits laid out that way. If you draw a small 3
    /// in the corner of the canvas and just shrink the whole canvas, the network
    /// sees something it has never seen and guesses badly.
    ///
    /// So both the canvas Save and Predict run the drawing through here first.
    /// It's pure math on an array (no Windows code), so it can be unit tested.
    /// </summary>
    internal static class DigitPreprocessor
    {
        public const int Size = 28;       // final image is 28x28
        private const int Box = 20;       // the digit itself fits in 20x20
        private const double InkThreshold = 0.1;

        /// <param name="pixels">Brightness 0.0 (black) to 1.0 (white ink), row by row.</param>
        /// <returns>784 values, 0.0 to 1.0, laid out like MNIST.</returns>
        public static double[] ToMnistStyle(double[] pixels, int width, int height)
        {
            if (pixels.Length != width * height)
                throw new ArgumentException($"Expected {width * height} pixels but got {pixels.Length}.", nameof(pixels));

            var result = new double[Size * Size];

            // 1. Find the bounding box of the ink.
            int minX = width, minY = height, maxX = -1, maxY = -1;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (pixels[y * width + x] > InkThreshold)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            if (maxX < 0) return result; // blank canvas

            int boxW = maxX - minX + 1;
            int boxH = maxY - minY + 1;

            // 2. Scale so the longer side is 20 pixels, keeping the shape (a "1" stays thin).
            double scale = (double)Box / Math.Max(boxW, boxH);
            int newW = Math.Clamp((int)Math.Round(boxW * scale), 1, Box);
            int newH = Math.Clamp((int)Math.Round(boxH * scale), 1, Box);

            var small = new double[newW * newH];
            for (int ty = 0; ty < newH; ty++)
            {
                for (int tx = 0; tx < newW; tx++)
                {
                    // The patch of the original image this one small pixel covers.
                    double x0 = minX + tx / scale, x1 = minX + (tx + 1) / scale;
                    double y0 = minY + ty / scale, y1 = minY + (ty + 1) / scale;
                    small[ty * newW + tx] = scale < 1
                        ? AreaAverage(pixels, width, height, x0, x1, y0, y1)   // shrinking: average the patch
                        : Bilinear(pixels, width, height, (x0 + x1) / 2 - 0.5, (y0 + y1) / 2 - 0.5); // growing: blend neighbours
                }
            }

            // 3. Center of mass of the small image (where the "weight" of the ink is).
            double mass = 0, comX = 0, comY = 0;
            for (int y = 0; y < newH; y++)
            {
                for (int x = 0; x < newW; x++)
                {
                    double v = small[y * newW + x];
                    mass += v;
                    comX += v * (x + 0.5);
                    comY += v * (y + 0.5);
                }
            }
            comX = mass > 0 ? comX / mass : newW / 2.0;
            comY = mass > 0 ? comY / mass : newH / 2.0;

            // Shift so the center of mass lands at the middle (14, 14), but never off the edge.
            int offX = Math.Clamp((int)Math.Round(Size / 2.0 - comX), 0, Size - newW);
            int offY = Math.Clamp((int)Math.Round(Size / 2.0 - comY), 0, Size - newH);

            double max = 0;
            for (int y = 0; y < newH; y++)
            {
                for (int x = 0; x < newW; x++)
                {
                    double v = small[y * newW + x];
                    result[(y + offY) * Size + (x + offX)] = v;
                    if (v > max) max = v;
                }
            }

            // 4. Stretch so the brightest ink is 1.0, like MNIST's 255.
            if (max > 0)
            {
                for (int i = 0; i < result.Length; i++) result[i] = Math.Round(result[i] / max, 4);
            }

            return result;
        }

        /// <summary>Average brightness over a rectangle, counting partly covered pixels by how much is covered.</summary>
        private static double AreaAverage(double[] p, int w, int h, double x0, double x1, double y0, double y1)
        {
            double sum = 0, weight = 0;
            for (int sy = (int)Math.Floor(y0); sy < (int)Math.Ceiling(y1); sy++)
            {
                if (sy < 0 || sy >= h) continue;
                double wy = Math.Min(sy + 1, y1) - Math.Max(sy, y0);
                for (int sx = (int)Math.Floor(x0); sx < (int)Math.Ceiling(x1); sx++)
                {
                    if (sx < 0 || sx >= w) continue;
                    double wx = Math.Min(sx + 1, x1) - Math.Max(sx, x0);
                    sum += p[sy * w + sx] * wx * wy;
                    weight += wx * wy;
                }
            }
            return weight > 0 ? sum / weight : 0;
        }

        /// <summary>Brightness at a point between pixels, blended from the 4 nearest.</summary>
        private static double Bilinear(double[] p, int w, int h, double x, double y)
        {
            x = Math.Clamp(x, 0, w - 1);
            y = Math.Clamp(y, 0, h - 1);
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            int x1 = Math.Min(x0 + 1, w - 1), y1 = Math.Min(y0 + 1, h - 1);
            double fx = x - x0, fy = y - y0;
            double top = p[y0 * w + x0] * (1 - fx) + p[y0 * w + x1] * fx;
            double bottom = p[y1 * w + x0] * (1 - fx) + p[y1 * w + x1] * fx;
            return top * (1 - fy) + bottom * fy;
        }
    }
}
