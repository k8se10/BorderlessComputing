// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.IO.Pipes;

namespace BorderlessComputing.SecureDesktop
{
    /// <summary>
    /// Decides whether the program at the other end of a pipe is the installed app, run by the signed-in user. The app is
    /// in Program Files next to this service, so only an administrator can put another program there.
    /// </summary>
    internal static class AppCheck
    {
        internal const string AppExe = "BorderlessComputing.exe";

        /// <summary>...\Borderless Computing\App\BorderlessComputing.exe, from ...\Borderless Computing\Secure Desktop\.</summary>
        internal static string AppPath(string serviceFolder) =>
            Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(serviceFolder))) ?? string.Empty, "App", AppExe);

        internal static bool IsApp(NamedPipeServerStream pipe, int session, string userSid, out string problem)
        {
            if (Native.SessionOfPipeClient(pipe.SafePipeHandle) != session)
            {
                problem = "it's in another session";
                return false;
            }

            if (!Native.TryDescribeProcess(Native.PidOfPipeClient(pipe.SafePipeHandle), out string path, out string sid))
            {
                problem = "its program couldn't be identified";
                return false;
            }

            problem = Judge(path, sid, AppPath(AppContext.BaseDirectory), userSid);
            return problem == null;
        }

        /// <summary>Null when it's the app, otherwise why not.</summary>
        internal static string Judge(string path, string sid, string appPath, string userSid)
        {
            if (string.IsNullOrEmpty(userSid) || !string.Equals(sid, userSid, StringComparison.OrdinalIgnoreCase))
            {
                return "it runs as another user";
            }

            return string.Equals(path, appPath, StringComparison.OrdinalIgnoreCase) ? null : "it isn't the installed Borderless Computing";
        }
    }
}
