using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Steel_AI.Data
{
    /// <summary>
    /// Trains the handwritten digit network.
    ///
    /// The big change: it now learns in two stages.
    ///   Stage 1 - MNIST: 60,000 digits written by hundreds of people. This is where
    ///             the network learns what a "7" generally looks like.
    ///   Stage 2 - Your drawings: a short top-up on your own canvas drawings (mixed
    ///             with some MNIST so it doesn't forget stage 1), so it gets used to
    ///             how YOU draw on THAT canvas.
    /// With only one drawing per digit, the old version could memorise those ten
    /// pictures but had nothing to learn "a 7 in general" from.
    ///
    /// It also reports accuracy on drawings it never trained on (MNIST's 10,000 test
    /// digits, and 20% of your drawings once you have 50+). Accuracy on the training
    /// data itself mostly measures memory, not skill.
    ///
    /// Usage: digits [epochs] [hidden] [learnRate] [options]
    ///   --seed N            repeatable run (default 25)
    ///   --no-shuffle        visit samples in file order (to see why shuffling matters)
    ///   --mnist-limit N     only use the first N MNIST training digits (quick tests)
    ///   --custom-epochs N   epochs for stage 2 (default 10)
    ///   --custom-only       skip MNIST even if it's downloaded
    /// </summary>
    internal static class DigitsProgram
    {
        private const int MinDrawingsPerDigit = 20;

        public static int Run(string[] args, Action<string>? log = null)
        {
            log ??= Console.WriteLine;

            // Positional numbers still work like before: digits 20 64 0.05
            string[] positional = args.Skip(1).TakeWhile(a => !a.StartsWith("--")).ToArray();
            int? epochsArg = positional.Length > 0 && int.TryParse(positional[0], out int e) ? e : null;
            int hidden = positional.Length > 1 && int.TryParse(positional[1], out int h) ? h : 64;
            double? rateArg = positional.Length > 2
                && double.TryParse(positional[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double r) ? r : null;

            int seed = CommandLine.GetInt(args, "--seed") ?? 25;
            bool shuffle = !CommandLine.HasFlag(args, "--no-shuffle");
            int? mnistLimit = CommandLine.GetInt(args, "--mnist-limit");
            int customEpochs = CommandLine.GetInt(args, "--custom-epochs") ?? 10;
            bool customOnly = CommandLine.HasFlag(args, "--custom-only");

            log("===========================================");
            log(" STEEL AI: Handwritten Digits");
            log("===========================================");
            log("");

            // 1. Load whatever data we have.
            DigitDataset? mnistTrain = customOnly ? null : DigitDataset.TryLoadMnist(training: true, mnistLimit);
            DigitDataset? mnistTest = mnistTrain == null ? null : DigitDataset.TryLoadMnist(training: false);
            DigitDataset? custom = File.Exists(DataPaths.CustomDigitsCsv)
                ? DigitDataset.LoadCsv(DataPaths.CustomDigitsCsv)
                : null;

            if (mnistTrain == null && custom == null)
            {
                log("[ERROR] No training data found.");
                log(" -> Run 'download-mnist' (SteelAI.Console) to get the MNIST dataset, and/or");
                log($" -> open the canvas and Save some drawings to '{DataPaths.CustomDigitsCsv}'.");
                return 1;
            }

            log($"MNIST training digits: {mnistTrain?.Count.ToString() ?? "none (run download-mnist)"}");
            log($"MNIST test digits:     {mnistTest?.Count.ToString() ?? "none"}");
            log($"Your drawings:         {custom?.Count.ToString() ?? "none yet"}");

            // Hold back 20% of your drawings as a test set, once there are enough to spare.
            DigitDataset? customTrain = custom, customTest = null;
            if (custom != null && custom.Count >= 50)
            {
                (customTrain, customTest) = custom.Split(0.2, seed);
                log($"  -> {customTrain.Count} to train on, {customTest.Count} held back to test with");
            }
            log("");

            var network = NeuralNetwork.WithSeed(seed, DigitDataset.PixelCount, hidden, 10);
            log($"Network: 784 inputs -> {hidden} hidden -> 10 outputs, seed {seed}, shuffle {(shuffle ? "on" : "off")}");
            var totalTimer = Stopwatch.StartNew();

            // 2. Stage 1: MNIST.
            if (mnistTrain != null)
            {
                int epochs = epochsArg ?? 3;
                double rate = rateArg ?? 0.3;
                log("");
                log($"Stage 1: MNIST, {epochs} epochs, learning rate {rate}");
                TrainAndReport(network, mnistTrain, epochs, rate, shuffle, seed, mnistTest ?? mnistTrain, mnistTest != null ? "MNIST test" : "MNIST train", log);
            }

            // 3. Stage 2: your drawings.
            if (customTrain != null && customTrain.Count > 0)
            {
                DigitDataset stage2 = customTrain;
                int epochs = customEpochs;
                double rate = rateArg ?? 0.1;

                if (mnistTrain != null)
                {
                    // Mix in some MNIST so the network doesn't "forget" stage 1 while it
                    // adjusts to your drawings (people call this catastrophic forgetting).
                    int refresherCount = Math.Min(mnistTrain.Count, Math.Max(500, 5 * customTrain.Count));
                    int[] picks = Enumerable.Range(0, mnistTrain.Count).ToArray();
                    Trainer.Shuffle(picks, new Random(seed));
                    stage2 = DigitDataset.Combine(customTrain, mnistTrain.Take(picks.Take(refresherCount)));
                    log("");
                    log($"Stage 2: your drawings + {refresherCount} MNIST refreshers, {epochs} epochs, learning rate {rate}");
                }
                else
                {
                    epochs = epochsArg ?? 20;
                    log("");
                    log($"Training on your drawings only, {epochs} epochs, learning rate {rate}");
                }

                DigitDataset check = customTest ?? customTrain;
                TrainAndReport(network, stage2, epochs, rate, shuffle, seed, check, customTest != null ? "your held-back drawings" : "your drawings", log);
            }

            log("");
            log($"Total training time: {totalTimer.Elapsed.TotalSeconds:F1}s");

            // 4. Final report.
            if (mnistTest != null)
            {
                log($"MNIST test accuracy (10,000 unseen digits): {Accuracy(network, mnistTest):P2}");
            }
            if (custom != null)
            {
                if (customTest != null)
                {
                    log($"Accuracy on your held-back drawings: {Accuracy(network, customTest):P2}");
                }
                else
                {
                    log($"Accuracy on your drawings: {Accuracy(network, custom):P2}");
                    log("  (it trained on these exact drawings, so this mostly measures memory)");
                }
                PrintPerDigit(network, customTest ?? custom, custom.CountPerDigit(), log);
                ShowSamples(network, custom, Math.Min(3, custom.Count), log);
            }

            // 5. Save for the canvas.
            Directory.CreateDirectory(DataPaths.ModelsFolder);
            NetworkState.SaveNetworkState(network, DataPaths.DigitModelPath);
            log("");
            log($"Model saved to '{DataPaths.DigitModelPath}'.");
            return 0;
        }

        private static void TrainAndReport(
            NeuralNetwork network, DigitDataset train, int epochs, double rate,
            bool shuffle, int seed, DigitDataset check, string checkName, Action<string> log)
        {
            var epochTimer = Stopwatch.StartNew();
            Trainer.Train(network, train.Inputs, train.Targets, epochs, rate, shuffle, seed,
                onEpochEnd: (epoch, loss) =>
                {
                    log($"  Epoch {epoch,2}/{epochs} - loss {loss:F4} - accuracy on {checkName} {Accuracy(network, check):P2} - {epochTimer.Elapsed.TotalSeconds:F1}s");
                    epochTimer.Restart();
                });
        }

        /// <summary>The digit whose output neuron fired the strongest.</summary>
        public static int Predict(NeuralNetwork network, double[] input)
        {
            double[] output = Algorithm.ForwardPropagation(network.Layers, input);
            int best = 0;
            for (int i = 1; i < output.Length; i++)
            {
                if (output[i] > output[best]) best = i;
            }
            return best;
        }

        public static double Accuracy(NeuralNetwork network, DigitDataset data)
        {
            int correct = 0;
            for (int i = 0; i < data.Count; i++)
            {
                if (Predict(network, data.Inputs[i]) == data.Labels[i]) correct++;
            }
            return data.Count == 0 ? 0 : (double)correct / data.Count;
        }

        private static void PrintPerDigit(NeuralNetwork network, DigitDataset data, int[] drawingsPerDigit, Action<string> log)
        {
            var correct = new int[10];
            var total = new int[10];
            for (int i = 0; i < data.Count; i++)
            {
                int actual = data.Labels[i];
                total[actual]++;
                if (Predict(network, data.Inputs[i]) == actual) correct[actual]++;
            }

            log("");
            log("By digit (accuracy, and how many drawings you've saved):");
            for (int digit = 0; digit < 10; digit++)
            {
                double accuracy = total[digit] > 0 ? (double)correct[digit] / total[digit] : 0;
                string warning = drawingsPerDigit[digit] < MinDrawingsPerDigit
                    ? $"  <- needs {MinDrawingsPerDigit - drawingsPerDigit[digit]} more drawings"
                    : "";
                log($" {digit}: {accuracy,7:P1} ({correct[digit]}/{total[digit]})   saved: {drawingsPerDigit[digit]}{warning}");
            }
        }

        private static void ShowSamples(NeuralNetwork network, DigitDataset data, int count, Action<string> log)
        {
            log("");
            log("Some of your drawings as ASCII art:");
            for (int sample = 0; sample < count; sample++)
            {
                double[] image = data.Inputs[sample];
                log($"Label {data.Labels[sample]}, network says {Predict(network, image)}");
                for (int row = 0; row < 28; row += 2)
                {
                    var line = new StringBuilder();
                    for (int col = 0; col < 28; col++)
                    {
                        line.Append(image[row * 28 + col] > 0.5 ? '*' : ' ');
                    }
                    log(line.ToString());
                }
            }
        }
    }
}
