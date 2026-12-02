using System.IO.Compression;
using Steel_AI;
using Steel_AI.Data;
using Xunit;

namespace SteelAI.Tests
{
    public class DigitDataTests
    {
        [Fact]
        public void Csv_loader_reads_rows_and_skips_the_header()
        {
            string path = TempFile(".csv");
            try
            {
                string pixels = string.Join(",", Enumerable.Repeat("255", 784));
                File.WriteAllLines(path, ["label," + string.Join(",", Enumerable.Range(0, 784)), "3," + pixels, "7," + pixels]);

                DigitDataset data = DigitDataset.LoadCsv(path);

                Assert.Equal(2, data.Count);
                Assert.Equal([3, 7], data.Labels);
                Assert.Equal(1.0, data.Inputs[0][0]);       // 255 became 1.0
                Assert.Equal(1.0, data.Targets[0][3]);      // one-hot: a 1 at position 3
                Assert.Equal(1.0, data.Targets[0].Sum());
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void Idx_loader_reads_mnist_format_including_gz()
        {
            // Build a tiny 2-image MNIST-format file pair by hand.
            string images = TempFile("-images.gz");
            string labels = TempFile("-labels");
            try
            {
                using (var gz = new GZipStream(File.Create(images), CompressionLevel.Fastest))
                {
                    gz.Write(BigEndian(2051, 2, 28, 28));
                    var pixels = new byte[784 * 2];
                    pixels[0] = 255;          // first pixel of image 0 fully white
                    pixels[784 + 1] = 51;     // second pixel of image 1 at 20%
                    gz.Write(pixels);
                }
                File.WriteAllBytes(labels, [.. BigEndian(2049, 2), 5, 9]);

                DigitDataset data = DigitDataset.LoadIdx(images, labels);

                Assert.Equal(2, data.Count);
                Assert.Equal([5, 9], data.Labels);
                Assert.Equal(1.0, data.Inputs[0][0]);
                Assert.Equal(0.2, data.Inputs[1][1], 3);
            }
            finally
            {
                File.Delete(images);
                File.Delete(labels);
            }
        }

        [Fact]
        public void Split_keeps_every_digit_in_both_halves()
        {
            var inputs = Enumerable.Range(0, 100).Select(_ => new double[784]).ToArray();
            var labels = Enumerable.Range(0, 100).Select(i => i % 10).ToArray();
            var data = new DigitDataset(inputs, labels);

            var (train, test) = data.Split(0.2, seed: 1);

            Assert.Equal(80, train.Count);
            Assert.Equal(20, test.Count);
            Assert.All(test.CountPerDigit(), count => Assert.Equal(2, count));
        }

        [Fact]
        public void Preprocessor_centers_a_small_digit_drawn_in_the_corner()
        {
            // A 30x30 white block in the top-left corner of a 280x280 canvas.
            var canvas = new double[280 * 280];
            for (int y = 10; y < 40; y++)
                for (int x = 10; x < 40; x++)
                    canvas[y * 280 + x] = 1.0;

            double[] result = DigitPreprocessor.ToMnistStyle(canvas, 280, 280);

            Assert.Equal(784, result.Length);
            Assert.Equal(1.0, result.Max());
            // It was scaled up to fill 20x20 and moved to the middle: rows 4-23, cols 4-23.
            Assert.Equal(1.0, result[14 * 28 + 14]);
            Assert.Equal(0.0, result[0]);
            int lit = result.Count(v => v > 0.5);
            Assert.InRange(lit, 380, 420); // about 20 x 20 = 400
        }

        [Fact]
        public void Preprocessor_leaves_a_blank_canvas_blank()
        {
            double[] result = DigitPreprocessor.ToMnistStyle(new double[280 * 280], 280, 280);

            Assert.All(result, v => Assert.Equal(0.0, v));
        }

        private static string TempFile(string suffix)
            => Path.Combine(Path.GetTempPath(), $"steel-ai-test-{Guid.NewGuid()}{suffix}");

        private static byte[] BigEndian(params int[] values)
            => values.SelectMany(v => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v }).ToArray();
    }
}
