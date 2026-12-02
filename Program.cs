using Steel_AI.Data;
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Steel_AI
{
    /// <summary>
    /// Entry point for the Windows app (Steel AI.exe).
    ///
    /// This project is a WinExe: Windows starts it WITHOUT a console window, which
    /// is what you want for the drawing canvas. But XOR mode wrote to the console and
    /// then called Console.ReadKey(), and ReadKey throws when there's no console to
    /// read from. That's the "press any key" crash.
    ///
    /// Two fixes:
    ///   1. The everyday way to run XOR and digit training is now the separate
    ///      console app, SteelAI.Console (a normal Exe, always has a console).
    ///   2. If you still start THIS app with "xor" or "digits", it asks Windows for
    ///      a console window first (AllocConsole), so nothing crashes.
    ///
    /// Modes: (none) or canvas = drawing window; xor; digits; download-mnist
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "canvas";

            switch (mode)
            {
                case "xor":
                    return RunInConsoleWindow(() => XorProgram.Run(args));
                case "digits":
                    return RunInConsoleWindow(() => DigitsProgram.Run(args));
                case "download-mnist":
                    return RunInConsoleWindow(() => MnistDownloader.RunAsync().GetAwaiter().GetResult());
                default:
                    ApplicationConfiguration.Initialize();
                    Application.Run(new CanvasForm());
                    return 0;
            }
        }

        /// <summary>
        /// Opens a console window for this GUI app, runs the job, then waits for a key
        /// so the window doesn't vanish before you can read it.
        /// </summary>
        private static int RunInConsoleWindow(Func<int> job)
        {
            if (AllocConsole())
            {
                // Point Console.Out at the new window.
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            }

            int exitCode = job();

            Console.WriteLine();
            Console.WriteLine("Press any key to exit...");
            try
            {
                Console.ReadKey();
            }
            catch (InvalidOperationException)
            {
                // No keyboard to read from (input redirected). Just exit.
            }
            return exitCode;
        }

        // A Windows function (in kernel32.dll) that gives this process a console window.
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllocConsole();
    }
}
