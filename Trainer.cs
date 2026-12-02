using System;

namespace Steel_AI
{
    /// <summary>
    /// The one training loop for every Steel AI network.
    /// XOR and digits both call Trainer.Train, so a fix or upgrade
    /// here helps every model at once.
    /// </summary>
    internal static class Trainer
    {
        /// <summary>
        /// Trains the network for a number of passes (epochs) over the data.
        /// Returns the average loss of the last epoch.
        /// </summary>
        /// <param name="shuffle">
        /// Visit the samples in a new random order every epoch. With plain SGD
        /// (one update per sample) the order matters: if all the 0s come first and all
        /// the 9s come last, the network "forgets" the 0s by the end of every epoch.
        /// Shuffling mixes them so each update pulls in a different direction.
        /// </param>
        /// <param name="seed">
        /// Makes the shuffle order repeatable. Same seed = same order every run, so
        /// you can change one thing (learning rate, hidden size) and know any change
        /// in the result came from that, not from luck. Null = different every run.
        /// To make the WHOLE run repeatable, also build the network with
        /// NeuralNetwork.WithSeed.
        /// </param>
        /// <param name="onEpochEnd">Called after each epoch with (epoch number, average loss).</param>
        public static double Train(
            NeuralNetwork network,
            double[][] inputs,
            double[][] targets,
            int epochs,
            double learningRate,
            bool shuffle = false,
            int? seed = null,
            Action<int, double>? onEpochEnd = null)
        {
            if (inputs.Length == 0)
                throw new ArgumentException("No training samples were given.", nameof(inputs));

            if (inputs.Length != targets.Length)
                throw new ArgumentException(
                    $"There are {inputs.Length} inputs but {targets.Length} targets.",
                    nameof(targets));

            // order[k] = which sample we visit k-th. We shuffle this list of
            // positions instead of the data itself, so inputs and targets
            // can never get out of step with each other.
            int[] order = new int[inputs.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;

            Random random = seed.HasValue ? new Random(seed.Value) : new Random();

            double averageLoss = 0.0;

            for (int epoch = 0; epoch < epochs; epoch++)
            {
                if (shuffle)
                {
                    Shuffle(order, random);
                }

                double totalLoss = 0.0;

                foreach (int i in order)
                {
                    double[] predictions =
                        Algorithm.ForwardPropagation(network.Layers, inputs[i]);

                    Algorithm.CalculateGradients(network.Layers, targets[i]);

                    Algorithm.UpdateParameters(network.Layers, learningRate);

                    for (int output = 0; output < predictions.Length; output++)
                    {
                        double difference = targets[i][output] - predictions[output];
                        totalLoss += difference * difference;
                    }
                }

                averageLoss = totalLoss / inputs.Length;
                onEpochEnd?.Invoke(epoch + 1, averageLoss);
            }
            return averageLoss;
        }

        /// <summary>
        /// Fisher-Yates shuffle: walk backward through the array and swap each
        /// spot with a random spot at or before it. Every order is equally likely.
        /// </summary>
        internal static void Shuffle(int[] order, Random random)
        {
            for (int i = order.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
        }
    }
}
