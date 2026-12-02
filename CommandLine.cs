using System;
using System.Globalization;

namespace Steel_AI
{
    /// <summary>
    /// Tiny helpers for reading options like "--seed 42" or "--retrain" from args.
    /// </summary>
    internal static class CommandLine
    {
        /// <summary>True if the flag (e.g. "--retrain") appears anywhere in args.</summary>
        public static bool HasFlag(string[] args, string flag)
            => Array.Exists(args, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

        /// <summary>Reads the number after an option, e.g. "--seed 42" gives 42.</summary>
        public static int? GetInt(string[] args, string option)
        {
            string? text = GetValue(args, option);
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                ? value
                : null;
        }

        /// <summary>Reads a decimal number after an option, e.g. "--rate 0.1".</summary>
        public static double? GetDouble(string[] args, string option)
        {
            string? text = GetValue(args, option);
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                ? value
                : null;
        }

        private static string? GetValue(string[] args, string option)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], option, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }
            return null;
        }
    }
}
