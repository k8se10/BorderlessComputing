// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

namespace BorderlessComputing.SecureDesktop
{
    /// <summary>
    /// Logs into the install folder (Program Files), which only administrators and SYSTEM can write. Never into a
    /// user-writable folder: a SYSTEM process writing there can be tricked into overwriting other files.
    /// Never logs input.
    /// </summary>
    internal static class Log
    {
        private static readonly object Gate = new();
        private static readonly string Path = System.IO.Path.Combine(AppContext.BaseDirectory, "Logs", "SecureDesktop.log");

        internal static void Write(string line)
        {
            try
            {
                lock (Gate)
                {
                    var dir = System.IO.Path.GetDirectoryName(Path)!;
                    if (!Directory.Exists(dir))
                    {
                        return; // created by the installer; never create it here
                    }

                    var info = new FileInfo(Path);
                    if (info.Exists && info.Length > 1_000_000)
                    {
                        info.Delete();
                    }

                    File.AppendAllText(Path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{Environment.ProcessId}] {line}{Environment.NewLine}");
                }
            }
            catch (Exception)
            {
                // logging must never break input
            }
        }
    }
}
