// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Diagnostics;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using System.Security.Principal;

namespace Microsoft.PowerToys.Settings.UI.Library.Utilities
{
    public static class Helper
    {
        public static readonly IFileSystem FileSystem = new FileSystem();

        public static string UserLocalAppDataPath { get; set; } = string.Empty;


        public static IFileSystemWatcher GetFileWatcher(string path, Action onChangedCallback, IFileSystem fileSystem = null)
        {
            fileSystem ??= FileSystem;

            var dirPath = Path.GetDirectoryName(path);
            if (!fileSystem.Directory.Exists(dirPath))
            {
                return null;
            }

            var watcher = fileSystem.FileSystemWatcher.New();
            watcher.Path = dirPath;
            watcher.Filter = Path.GetFileName(path);
            watcher.NotifyFilter = NotifyFilters.LastWrite;
            watcher.EnableRaisingEvents = true;

            watcher.Changed += (o, e) => onChangedCallback();

            return watcher;
        }

        public static IFileSystemWatcher GetFileWatcher(string moduleName, string fileName, Action onChangedCallback, IFileSystem fileSystem = null)
        {
            fileSystem ??= FileSystem;

            var path = fileSystem.Path.Combine(LocalApplicationDataFolder(), $"BorderlessComputing\\{moduleName}");

            if (!fileSystem.Directory.Exists(path))
            {
                fileSystem.Directory.CreateDirectory(path);
            }

            var watcher = fileSystem.FileSystemWatcher.New();
            watcher.Path = path;
            watcher.Filter = fileName;
            watcher.NotifyFilter = NotifyFilters.LastWrite;
            watcher.EnableRaisingEvents = true;

            watcher.Changed += (o, e) => onChangedCallback();

            return watcher;
        }

        public static string LocalApplicationDataFolder()
        {
            WindowsIdentity currentUser = WindowsIdentity.GetCurrent();
            SecurityIdentifier currentUserSID = currentUser.User;

            SecurityIdentifier localSystemSID = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            if (currentUserSID.Equals(localSystemSID) && UserLocalAppDataPath != string.Empty)
            {
                return UserLocalAppDataPath;
            }
            else
            {
                return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            }
        }


        // Borderless Computing: key names via Win32 in place of PowerToys' native keyboard-layout map.
        public static string GetKeyName(uint key)
        {
            uint scanCode = NativeKeyMethods.MapVirtualKey(key, 0 /* MAPVK_VK_TO_VSC */);
            int lParam = (int)(scanCode << 16);

            // Keys that share scan codes with the numeric keypad need the "extended" bit.
            if (key is 0x21 or 0x22 or 0x23 or 0x24 or 0x25 or 0x26 or 0x27 or 0x28 or 0x2D or 0x2E or 0x6F or 0x90 or 0x5B or 0x5C or 0x5D or 0xA3 or 0xA5)
            {
                lParam |= 1 << 24;
            }

            var sb = new System.Text.StringBuilder(64);
            return NativeKeyMethods.GetKeyNameText(lParam, sb, sb.Capacity) > 0 ? sb.ToString() : $"VK_{key:X2}";
        }

        public static uint GetKeyValue(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return 0;
            }

            for (uint vk = 1; vk < 256; vk++)
            {
                if (string.Equals(GetKeyName(vk), key, StringComparison.OrdinalIgnoreCase))
                {
                    return vk;
                }
            }

            return 0;
        }

        public static int CompareVersions(string version1, string version2)
        {
            try
            {
                // Split up the version strings into int[]
                // Example: v10.0.2 -> {10, 0, 2};
                ArgumentNullException.ThrowIfNull(version1);
                ArgumentNullException.ThrowIfNull(version2);

                var v1 = version1.Substring(1).Split('.').Select(int.Parse).ToArray();
                var v2 = version2.Substring(1).Split('.').Select(int.Parse).ToArray();

                if (v1.Length != 3 || v2.Length != 3)
                {
                    throw new FormatException();
                }

                if (v1[0] - v2[0] != 0)
                {
                    return v1[0] - v2[0];
                }

                if (v1[1] - v2[1] != 0)
                {
                    return v1[1] - v2[1];
                }

                return v1[2] - v2[2];
            }
            catch (Exception)
            {
                throw new FormatException("Bad product version format");
            }
        }

        public static void CopyDirectory(string source_directory, string destination_directory, bool copy_recursively)
        {
            var current_directory_info = new DirectoryInfo(source_directory);

            DirectoryInfo[] source_subdirectories = current_directory_info.GetDirectories();

            Directory.CreateDirectory(destination_directory);

            foreach (FileInfo file in current_directory_info.GetFiles())
            {
                string destination_file_path = Path.Combine(destination_directory, file.Name);
                file.CopyTo(destination_file_path, true);
            }

            if (copy_recursively)
            {
                foreach (DirectoryInfo subdirectory in source_subdirectories)
                {
                    string newDestinationDir = Path.Combine(destination_directory, subdirectory.Name);
                    CopyDirectory(subdirectory.FullName, newDestinationDir, true);
                }
            }
        }

    }

    internal static class NativeKeyMethods
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        internal static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        internal static extern int GetKeyNameText(int lParam, System.Text.StringBuilder lpString, int cchSize);
    }
}
