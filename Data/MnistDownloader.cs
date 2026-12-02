using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;

namespace Steel_AI.Data
{
    /// <summary>
    /// Downloads the MNIST handwritten digit dataset (70,000 labelled digits:
    /// 60,000 to train on, 10,000 to test with) into Data/mnist/.
    ///
    /// Files come from TensorFlow's public mirror of the original MNIST files.
    /// They're about 11 MB zipped, and the loader reads the .gz files directly,
    /// so there's nothing to unzip. Data/mnist/ is in .gitignore so the files
    /// never get committed.
    /// </summary>
    internal static class MnistDownloader
    {
        private const string BaseUrl = "https://storage.googleapis.com/cvdf-datasets/mnist/";

        private static readonly string[] Files =
        [
            "train-images-idx3-ubyte.gz",
            "train-labels-idx1-ubyte.gz",
            "t10k-images-idx3-ubyte.gz",
            "t10k-labels-idx1-ubyte.gz",
        ];

        public static async Task<int> RunAsync(Action<string>? log = null)
        {
            log ??= Console.WriteLine;
            string folder = DataPaths.MnistFolder;
            Directory.CreateDirectory(folder);

            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };

            foreach (string file in Files)
            {
                string target = Path.Combine(folder, file);
                if (File.Exists(target))
                {
                    log($"[SKIP] {file} is already downloaded.");
                    continue;
                }

                log($"[GET ] {BaseUrl}{file}");
                string partial = target + ".part";
                try
                {
                    using (var response = await http.GetAsync(BaseUrl + file, HttpCompletionOption.ResponseHeadersRead))
                    {
                        response.EnsureSuccessStatusCode();
                        await using var output = File.Create(partial);
                        await response.Content.CopyToAsync(output);
                    }
                    // Only give it the real name once it's complete, so a dropped
                    // connection never leaves a half file that looks finished.
                    File.Move(partial, target, overwrite: true);
                }
                catch (Exception ex)
                {
                    if (File.Exists(partial)) File.Delete(partial);
                    log($"[ERROR] Could not download {file}: {ex.Message}");
                    return 1;
                }
            }

            log("");
            log($"MNIST is ready in {folder}");
            log("Next: run 'digits' to train on it.");
            return 0;
        }
    }
}
