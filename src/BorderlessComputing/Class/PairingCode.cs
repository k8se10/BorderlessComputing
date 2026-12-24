// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Linq;

namespace MouseWithoutBorders.Class
{
    /// <summary>Borderless Computing: the shape of our own pairing codes, and tidying ones typed by hand.</summary>
    internal static class PairingCode
    {
        internal const int Length = 16;

        /// <summary>Upper-case letters and digits, without look-alikes (0/O, 1/I/L).</summary>
        internal const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

        /// <summary>
        /// Spaces never count. Dashes and letter case don't either, but only in our own codes: a key from Mouse Without
        /// Borders, or one someone made up, stays exactly as entered.
        /// </summary>
        internal static string Normalize(string code)
        {
            string compact = string.Concat((code ?? string.Empty).Where(c => !char.IsWhiteSpace(c)));
            string ours = compact.Replace("-", string.Empty).ToUpperInvariant();
            return ours.Length == Length && ours.All(Alphabet.Contains) ? ours : compact;
        }
    }
}
