using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Steel_AI.Data
{
    /// <summary>
    /// A set of labelled 28x28 digit images, ready for training.
    ///   Inputs[i]  = 784 pixel values, 0.0 to 1.0
    ///   Targets[i] = 10 values, all 0 except a 1 at the right digit ("one-hot")
    ///   Labels[i]  = the digit itself, 0-9 (handy for counting accuracy)
    ///
    /// It can load two formats:
    ///   CSV: "label,pixel0,...,pixel783" per line (your drawings, or Kaggle's MNIST CSV)
    ///   IDX: the original MNIST binary files (train-images-idx3-ubyte etc., .gz or not)
    /// </summary>
    internal sealed class DigitDataset
    {
        public const int PixelCount = 784;

        public double[][] Inputs { get; }
        public double[][] Targets { get; }
        public int[] Labels { get; }
        public int Count => Inputs.Length;

        public DigitDataset(double[][] inputs, int[] labels)
        {
            if (inputs.Length != labels.Length)
                throw new ArgumentException("Every image needs exactly one label.");

            Inputs = inputs;
            Labels = labels;
            Targets = labels.Select(OneHot).ToArray();
        }

        /// <summary>3 becomes [0,0,0,1,0,0,0,0,0,0]. The network has one output per digit.</summary>
        public static double[] OneHot(int label)
        {
            var target = new double[10];
            target[label] = 1.0;
            return target;
        }

        /// <summary>How many images of each digit (index 0-9).</summary>
        public int[] CountPerDigit()
        {
            var counts = new int[10];
            foreach (int label in Labels) counts[label]++;
            return counts;
        }

        /// <summary>A new dataset with just the images at these positions.</summary>
        public DigitDataset Take(IEnumerable<int> indices)
        {
            int[] picked = indices.ToArray();
            return new DigitDataset(
                picked.Select(i => Inputs[i]).ToArray(),
                picked.Select(i => Labels[i]).ToArray());
        }

        /// <summary>Glue several datasets into one.</summary>
        public static DigitDataset Combine(params DigitDataset[] sets)
            => new(
                sets.SelectMany(s => s.Inputs).ToArray(),
                sets.SelectMany(s => s.Labels).ToArray());

        /// <summary>
        /// Splits into a training part and a test part, keeping the same mix of digits
        /// in both. The test part is never trained on, so its accuracy is an honest
        /// answer to "does it work on drawings it hasn't seen?"
        /// </summary>
        public (DigitDataset train, DigitDataset test) Split(double testFraction, int seed)
        {
            var random = new Random(seed);
            var trainIdx = new List<int>();
            var testIdx = new List<int>();

            for (int digit = 0; digit < 10; digit++)
            {
                int[] ofThisDigit = Enumerable.Range(0, Count).Where(i => Labels[i] == digit).ToArray();
                Trainer.Shuffle(ofThisDigit, random);
                int testCount = (int)Math.Round(ofThisDigit.Length * testFraction);
                testIdx.AddRange(ofThisDigit.Take(testCount));
                trainIdx.AddRange(ofThisDigit.Skip(testCount));
            }

            return (Take(trainIdx), Take(testIdx));
        }

        // ------------------------------------------------------------------
        // Loading
        // ------------------------------------------------------------------

        /// <summary>
        /// Reads a CSV formatted as: label, pixel0, pixel1, ..., pixel783.
        /// Pixels can be 0-255 or 0.0-1.0. A header row starting with "label" is skipped.
        /// Bad rows are skipped, not fatal.
        /// </summary>
        public static DigitDataset LoadCsv(string path, int? limit = null)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException($"CSV dataset file not found: {Path.GetFullPath(path)}");

            var inputs = new List<double[]>();
            var labels = new List<int>();

            foreach (string line in File.ReadLines(path))
            {
                if (limit.HasValue && inputs.Count >= limit.Value) break;
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (line.StartsWith("label", StringComparison.OrdinalIgnoreCase)) continue;

                string[] tokens = line.Split(',');
                if (tokens.Length < PixelCount + 1) continue;
                if (!int.TryParse(tokens[0], out int label) || label < 0 || label > 9) continue;

                var input = new double[PixelCount];
                bool validRow = true;
                for (int p = 0; p < PixelCount; p++)
                {
                    if (!double.TryParse(tokens[p + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
                    {
                        validRow = false;
                        break;
                    }
                    input[p] = val > 1.0 ? val / 255.0 : val;
                }

                if (validRow)
                {
                    inputs.Add(input);
                    labels.Add(label);
                }
            }

            if (inputs.Count == 0)
                throw new InvalidOperationException($"No valid 784-pixel rows were found in '{path}'.");

            return new DigitDataset(inputs.ToArray(), labels.ToArray());
        }

        /// <summary>
        /// Reads the original MNIST binary ("IDX") files.
        /// Layout: a 4-byte "magic number", then the counts, then raw bytes.
        /// The numbers are stored big-endian (most significant byte first),
        /// which is the opposite of what Windows PCs use, so we read them by hand.
        /// </summary>
        public static DigitDataset LoadIdx(string imagesPath, string labelsPath, int? limit = null)
        {
            using var imageStream = new BinaryReader(OpenMaybeGzip(imagesPath));
            using var labelStream = new BinaryReader(OpenMaybeGzip(labelsPath));

            if (ReadBigEndianInt(imageStream) != 2051)
                throw new InvalidDataException($"'{imagesPath}' is not an MNIST image file (bad magic number).");
            if (ReadBigEndianInt(labelStream) != 2049)
                throw new InvalidDataException($"'{labelsPath}' is not an MNIST label file (bad magic number).");

            int imageCount = ReadBigEndianInt(imageStream);
            int rows = ReadBigEndianInt(imageStream);
            int cols = ReadBigEndianInt(imageStream);
            int labelCount = ReadBigEndianInt(labelStream);

            if (rows * cols != PixelCount)
                throw new InvalidDataException($"Expected 28x28 images but found {rows}x{cols}.");
            if (imageCount != labelCount)
                throw new InvalidDataException($"{imageCount} images but {labelCount} labels.");

            int count = Math.Min(imageCount, limit ?? imageCount);
            var inputs = new double[count][];
            var labels = new int[count];

            for (int i = 0; i < count; i++)
            {
                byte[] raw = imageStream.ReadBytes(PixelCount);
                if (raw.Length != PixelCount)
                    throw new EndOfStreamException($"'{imagesPath}' ended early at image {i}.");

                var input = new double[PixelCount];
                for (int p = 0; p < PixelCount; p++) input[p] = raw[p] / 255.0;

                inputs[i] = input;
                labels[i] = labelStream.ReadByte();
            }

            return new DigitDataset(inputs, labels);
        }

        /// <summary>
        /// Finds MNIST in a folder and loads it. Looks for the IDX files first
        /// (what download-mnist saves), then Kaggle-style mnist_train.csv / mnist_test.csv.
        /// Returns null if nothing is there.
        /// </summary>
        public static DigitDataset? TryLoadMnist(bool training, int? limit = null)
        {
            string prefix = training ? "train" : "t10k";
            string csvName = training ? "mnist_train.csv" : "mnist_test.csv";

            foreach (string folder in new[] { DataPaths.MnistFolder, DataPaths.DataFolder })
            {
                string? images = FindFile(folder, $"{prefix}-images-idx3-ubyte");
                string? labels = FindFile(folder, $"{prefix}-labels-idx1-ubyte");
                if (images != null && labels != null)
                    return LoadIdx(images, labels, limit);

                string csv = Path.Combine(folder, csvName);
                if (File.Exists(csv))
                    return LoadCsv(csv, limit);
            }

            return null;
        }

        private static string? FindFile(string folder, string baseName)
        {
            foreach (string name in new[] { baseName, baseName + ".gz" })
            {
                string path = Path.Combine(folder, name);
                if (File.Exists(path)) return path;
            }
            return null;
        }

        private static Stream OpenMaybeGzip(string path)
        {
            Stream file = File.OpenRead(path);
            return path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
                ? new GZipStream(file, CompressionMode.Decompress)
                : file;
        }

        private static int ReadBigEndianInt(BinaryReader reader)
        {
            byte[] b = reader.ReadBytes(4);
            if (b.Length != 4) throw new EndOfStreamException("File is too short to be MNIST.");
            return (b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3];
        }
    }
}
