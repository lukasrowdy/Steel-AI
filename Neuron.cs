using static System.Math;

namespace Steel_AI
{
    [Serializable]
    internal class Neuron
    {
        public double Output { get; set; }
        public double Bias { get; set; }
        public double[] Weights { get; set; } = [];
        public double Gradient { get; set; }

        ///<summary>
        /// Parameterless constructor required for network state serialization.
        /// </summary>
        public Neuron()
        {
        }

        ///<summary>
        /// Initializes a neuron and sets up randomized weights and bias.
        /// </summary>
        /// <param name="previousLayerNeuronsNumber">Number of neurons in the preceding layer.</param>
        /// <param name="random">
        /// Where the random starting weights come from. The whole network shares ONE
        /// Random, so a network built with the same seed always starts with the same
        /// weights. If none is given we use Random.Shared (different every run).
        /// </param>
        public Neuron(int previousLayerNeuronsNumber, Random? random = null)
        {
            random ??= Random.Shared;

            if (previousLayerNeuronsNumber > 0)
            {
                Weights = new double[previousLayerNeuronsNumber];

                for (int i = 0; i < Weights.Length; i++)
                {
                    Weights[i] = InitializeRandom(random) / Sqrt(previousLayerNeuronsNumber);
                }

                Bias = InitializeRandom(random) / Sqrt(previousLayerNeuronsNumber);
            }
        }

        /// <summary>
        /// Generates Gaussian random numbers using the Box-Muller transform.
        /// </summary>
        private static double InitializeRandom(Random random)
        {
            double x1 = 1.0 - random.NextDouble();
            double x2 = 1.0 - random.NextDouble();
            return Sqrt(-2.0 * Log(x1)) * Cos(2.0 * PI * x2);
        }
    }
}
