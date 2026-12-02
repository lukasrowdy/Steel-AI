using Steel_AI.Data;

namespace Steel_AI
{
    /// <summary>
    /// Entry point for the console app. Usage:
    ///   SteelAI.Console                   XOR demo (same as "xor")
    ///   SteelAI.Console xor [--retrain] [--seed N]
    ///   SteelAI.Console digits [epochs] [hidden] [learnRate] [--seed N] ...
    ///   SteelAI.Console download-mnist
    ///
    /// In Visual Studio: set SteelAI.Console as the startup project and pick
    /// "XOR", "Digits" or "Download MNIST" from the run button's dropdown.
    /// From a terminal in the repo folder: dotnet run --project SteelAI.Console -- digits
    ///
    /// There's no "press any key" at the end on purpose. Visual Studio already keeps
    /// the window open after a console app finishes, and a pause would hang the
    /// automatic build check, which has nobody to press a key.
    /// </summary>
    internal static class ConsoleProgram
    {
        private static async Task<int> Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "xor";

            switch (mode)
            {
                case "xor":
                    return XorProgram.Run(args);
                case "digits":
                    return DigitsProgram.Run(args);
                case "download-mnist":
                    return await MnistDownloader.RunAsync();
                default:
                    Console.WriteLine($"Unknown mode '{args[0]}'. Use: xor, digits, or download-mnist.");
                    return 2;
            }
        }
    }
}
