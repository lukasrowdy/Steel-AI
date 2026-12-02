namespace Steel_AI
{
    [Serializable]
    internal class NeuralNetwork
    {
        /// <summary>
        /// Array of layers representing the entire neural network structure.
        /// </summary>
        public Layer[] Layers { get; set; } = [];

        /// <summary>
        /// Parameterless constructor required for serialization.
        /// </summary>
        public NeuralNetwork()
        {
        }

        /// <summary>
        /// Initializes a neural network with specified layer dimensions.
        /// Starting weights are different every run.
        /// </summary>
        /// <param name="layersData">Array of neuron counts per layer (e.g., 784, 350, 10).</param>
        public NeuralNetwork(params int[] layersData)
            : this(null, layersData)
        {
        }

        /// <summary>
        /// Builds a network whose starting weights all come from one Random made from
        /// this seed. Same seed = same starting network, every time. That's half of
        /// what makes a training run repeatable (the other half is Trainer's shuffle seed).
        /// </summary>
        public static NeuralNetwork WithSeed(int seed, params int[] layersData)
            => new(new Random(seed), layersData);

        private NeuralNetwork(Random? random, int[] layersData)
        {
            if (layersData == null || layersData.Length == 0) return;

            random ??= Random.Shared;
            Layers = new Layer[layersData.Length];

            // First layer (Input Layer) has no incoming weight connections
            Layers[0] = new Layer(layersData[0], 0, random);

            // Construct hidden and output layers, connecting to the preceding layer size
            for (int i = 1; i < layersData.Length; i++)
            {
                Layers[i] = new Layer(layersData[i], layersData[i - 1], random);
            }
        }
    }
}
