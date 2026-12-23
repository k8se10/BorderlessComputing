// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.ServiceProcess;

namespace BorderlessComputing.SecureDesktop
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--service")
            {
                ServiceBase.Run(new SecureDesktopService());
                return 0;
            }

            if (args.Length == 3 && args[0] == "--helper" && int.TryParse(args[1], out int session))
            {
                return Helper.Run(session, args[2]);
            }

            if (args.Length == 4 && args[0] == "--sign-in" && int.TryParse(args[1], out session) && int.TryParse(args[2], out int servicePid))
            {
                return SignInHost.Run(session, servicePid, args[3]);
            }

            return 2;
        }
    }
}
