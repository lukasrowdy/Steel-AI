using Steel_AI;
using Xunit;

namespace SteelAI.Tests
{
    public class TrainerTests
    {
        private static readonly double[][] XorInputs = [[0, 0], [0, 1], [1, 0], [1, 1]];
        private static readonly double[][] XorTargets = [[0], [1], [1], [0]];

        [Fact]
        public void Learns_xor()
        {
            var network = NeuralNetwork.WithSeed(1, 2, 3, 1);

            double loss = Trainer.Train(network, XorInputs, XorTargets, epochs: 20000, learningRate: 0.5, shuffle: true, seed: 1);

            Assert.True(loss < 0.01, $"Loss was {loss}");
            for (int i = 0; i < XorInputs.Length; i++)
            {
                double output = Algorithm.ForwardPropagation(network.Layers, XorInputs[i])[0];
                Assert.Equal(XorTargets[i][0], Math.Round(output));
            }
        }

        [Fact]
        public void Same_seed_gives_the_exact_same_result()
        {
            // Build and train two networks the same way: they should match to the last digit.
            var a = NeuralNetwork.WithSeed(7, 2, 3, 1);
            var b = NeuralNetwork.WithSeed(7, 2, 3, 1);

            double lossA = Trainer.Train(a, XorInputs, XorTargets, 500, 0.5, shuffle: true, seed: 42);
            double lossB = Trainer.Train(b, XorInputs, XorTargets, 500, 0.5, shuffle: true, seed: 42);

            Assert.Equal(lossA, lossB);
            Assert.Equal(a.Layers[1].Neurons[0].Weights, b.Layers[1].Neurons[0].Weights);
        }

        [Fact]
        public void Different_shuffle_seeds_give_different_results()
        {
            var a = NeuralNetwork.WithSeed(7, 2, 3, 1);
            var b = NeuralNetwork.WithSeed(7, 2, 3, 1);

            Trainer.Train(a, XorInputs, XorTargets, 50, 0.5, shuffle: true, seed: 1);
            Trainer.Train(b, XorInputs, XorTargets, 50, 0.5, shuffle: true, seed: 2);

            Assert.NotEqual(a.Layers[1].Neurons[0].Weights, b.Layers[1].Neurons[0].Weights);
        }

        [Fact]
        public void Shuffle_keeps_every_sample_exactly_once()
        {
            int[] order = Enumerable.Range(0, 100).ToArray();

            Trainer.Shuffle(order, new Random(3));

            Assert.NotEqual(Enumerable.Range(0, 100), order);           // it moved things
            Assert.Equal(Enumerable.Range(0, 100), order.OrderBy(i => i)); // but lost nothing
        }

        [Fact]
        public void Mismatched_inputs_and_targets_are_rejected()
        {
            var network = new NeuralNetwork(2, 3, 1);

            Assert.Throws<ArgumentException>(() =>
                Trainer.Train(network, XorInputs, XorTargets.Take(3).ToArray(), 1, 0.5));
        }

        [Fact]
        public void Saved_model_loads_back_identical()
        {
            var network = NeuralNetwork.WithSeed(5, 2, 3, 1);
            string path = Path.Combine(Path.GetTempPath(), $"steel-ai-test-{Guid.NewGuid()}.json");

            try
            {
                NetworkState.SaveNetworkState(network, path);
                NeuralNetwork? loaded = NetworkState.LoadNetworkState(path);

                Assert.NotNull(loaded);
                Assert.Equal(
                    Algorithm.ForwardPropagation(network.Layers, [1, 0]),
                    Algorithm.ForwardPropagation(loaded!.Layers, [1, 0]));
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
