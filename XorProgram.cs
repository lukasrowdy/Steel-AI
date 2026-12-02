using System;
using System.IO;

namespace Steel_AI
{
    /// <summary>
    /// The XOR demo: train a 2-3-1 network to learn XOR, save it, and check it.
    ///
    /// This used to live inside Program.Main. It moved here so two different
    /// entry points can run it: the Windows app (Steel AI) and the console app
    /// (SteelAI.Console). It no longer calls Console.ReadKey: a "press any key"
    /// pause crashes when there is no console window (that was the WinExe crash),
    /// so pausing is now the caller's job.
    ///
    /// Options: --retrain (ignore the saved model), --seed N, --epochs N, --rate X
    /// Returns 0 if every prediction lands on the right side of 0.5, otherwise 1.
    /// </summary>
    internal static class XorProgram
    {
        public static int Run(string[] args, Action<string>? log = null)
        {
            log ??= Console.WriteLine;

            log("===========================================");
            log(" STEEL AI: Model Persistence Test (XOR) ");
            log("===========================================");
            log("");

            string modelPath = DataPaths.XorModelPath;
            bool retrain = CommandLine.HasFlag(args, "--retrain");
            int? seed = CommandLine.GetInt(args, "--seed");
            int epochs = CommandLine.GetInt(args, "--epochs") ?? 20000;
            double learningRate = CommandLine.GetDouble(args, "--rate") ?? 0.5;

            // 1. Define XOR Dataset
            double[][] inputs =
            [
                [0, 0],
                [0, 1],
                [1, 0],
                [1, 1]
            ];

            double[][] targets =
            [
                [0],
                [1],
                [1],
                [0]
            ];

            NeuralNetwork? network = null;

            // 2. Check if Saved Model Exists
            if (!retrain && File.Exists(modelPath))
            {
                log($"[INFO] Found saved model at '{modelPath}'. Loading weights from disk...");
                network = NetworkState.LoadNetworkState(modelPath);
            }

            // 3. If No Saved Model Found, Train New Network and Save
            if (network == null)
            {
                log("[INFO] Training a new network...");
                log("");

                network = seed.HasValue
                    ? NeuralNetwork.WithSeed(seed.Value, 2, 3, 1)
                    : new NeuralNetwork(2, 3, 1);

                // The shared Trainer does the epoch loop now. Same math as the old
                // loop in Program.cs, but one copy for XOR and digits.
                Trainer.Train(
                    network, inputs, targets, epochs, learningRate,
                    shuffle: true,
                    seed: seed,
                    onEpochEnd: (epoch, loss) =>
                    {
                        if (epoch % 4000 == 0)
                        {
                            log($"Epoch {epoch}/{epochs} - Loss: {loss:F6}");
                        }
                    });

                log("");
                log("Saving trained model state to disk...");
                Directory.CreateDirectory(Path.GetDirectoryName(modelPath)!);
                NetworkState.SaveNetworkState(network, modelPath);
            }

            // 4. Verify Model Predictions
            log("");
            log("-------------------------------------------");
            log(" MODEL PREDICTIONS VERIFICATION ");
            log("-------------------------------------------");

            bool allCorrect = true;
            for (int i = 0; i < inputs.Length; i++)
            {
                double[] output = Algorithm.ForwardPropagation(network.Layers, inputs[i]);
                bool correct = (output[0] >= 0.5) == (targets[i][0] >= 0.5);
                allCorrect &= correct;
                log($"Input: [{inputs[i][0]}, {inputs[i][1]}] => Output: {output[0]:F4} | Target: {targets[i][0]}");
            }

            if (!allCorrect)
            {
                log("");
                log("[WARN] Not all four came out right. A 2-3-1 net sometimes gets stuck;");
                log("       run again with --retrain, or try a different --seed.");
            }

            log("");
            log("Steel AI is a production of SteelAI Development");
            return allCorrect ? 0 : 1;
        }
    }
}
