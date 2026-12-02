namespace Steel_AI
{
    [Serializable]
    internal class Layer
    {
        /// <summary>
        /// Array of neurons belonging to this layer.
        /// </summary>
        public Neuron[] Neurons { get; set; } = [];

        /// <summary>
        /// Parameterless constructor required for serialization.
        /// </summary>
        public Layer()
        {
        }

        /// <summary>
        /// Initializes a network layer and populates it with neurons.
        /// </summary>
        /// <param name="neuronsNumber">Number of neurons in this layer.</param>
        /// <param name="previousLayerNeuronsNumber">Number of neurons in the preceding layer.</param>
        /// <param name="random">Shared random source for starting weights (see Neuron).</param>
        public Layer(int neuronsNumber, int previousLayerNeuronsNumber, Random? random = null)
        {
            Neurons = new Neuron[neuronsNumber];

            for (int i = 0; i < Neurons.Length; i++)
            {
                Neurons[i] = new Neuron(previousLayerNeuronsNumber, random);
            }
        }
    }
}
