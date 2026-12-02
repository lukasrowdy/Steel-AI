using System;
using System.IO;

namespace Steel_AI
{
    /// <summary>
    /// One place that decides where data and saved models live.
    ///
    /// Why this exists: "Data/my_custom_digits.csv" is a RELATIVE path, so it is
    /// relative to whatever folder the program happens to be running in. When you
    /// press F5, Visual Studio runs the program from bin\Debug\net8.0-windows\, so
    /// your drawings were being saved inside bin\ (and bin\Release\ got its own,
    /// different copy). bin\ is build output, so it's the wrong home for real data.
    ///
    /// Now we walk up from the running .exe until we find the folder that holds
    /// "Steel AI.csproj" (the repo root) and use its Data folder. If we can't find
    /// it (for example a published copy on another PC), we fall back to a Data
    /// folder next to the .exe.
    /// </summary>
    internal static class DataPaths
    {
        private const string ProjectFileName = "Steel AI.csproj";

        private static readonly Lazy<string> dataFolder = new(FindDataFolder);

        /// <summary>Folder for datasets: your drawings CSV and the MNIST files.</summary>
        public static string DataFolder => dataFolder.Value;

        /// <summary>Your hand-drawn digits, one drawing per line.</summary>
        public static string CustomDigitsCsv => Path.Combine(DataFolder, "my_custom_digits.csv");

        /// <summary>Where download-mnist puts the MNIST files.</summary>
        public static string MnistFolder => Path.Combine(DataFolder, "mnist");

        /// <summary>Trained models (generated files, ignored by git).</summary>
        public static string ModelsFolder => Path.Combine(DataFolder, "models");

        public static string DigitModelPath => Path.Combine(ModelsFolder, "digit_model.json");
        public static string XorModelPath => Path.Combine(ModelsFolder, "xor_model.json");

        private static string FindDataFolder()
        {
            DirectoryInfo? folder = new(AppContext.BaseDirectory);

            while (folder != null)
            {
                if (File.Exists(Path.Combine(folder.FullName, ProjectFileName)))
                {
                    return Path.Combine(folder.FullName, "Data");
                }
                folder = folder.Parent;
            }

            return Path.Combine(AppContext.BaseDirectory, "Data");
        }
    }
}
