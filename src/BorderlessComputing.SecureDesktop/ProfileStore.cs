// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace BorderlessComputing.SecureDesktop
{
    /// <summary>
    /// Keeps the sign-in profile in the install folder (Program Files), encrypted with DPAPI for LocalSystem, in a
    /// folder only SYSTEM and administrators can open. LocalSystem's DPAPI keys work before anyone signs in.
    /// </summary>
    internal sealed class ProfileStore
    {
        private readonly string directory;
        private readonly Func<byte[], byte[]> protect;
        private readonly Func<byte[], byte[]> unprotect;
        private readonly bool restrictFolder;

        internal ProfileStore(string directory, Func<byte[], byte[]> protect, Func<byte[], byte[]> unprotect, bool restrictFolder)
        {
            this.directory = directory;
            this.protect = protect;
            this.unprotect = unprotect;
            this.restrictFolder = restrictFolder;
        }

        internal static ProfileStore ForThisPC() => new(
            Path.Combine(AppContext.BaseDirectory, "Data"),
            plain => ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser),
            cipher => ProtectedData.Unprotect(cipher, null, DataProtectionScope.CurrentUser),
            restrictFolder: true);

        /// <summary>Also holds the agent's own P2P identity.</summary>
        internal string DirectoryPath => directory;

        private string FilePath => Path.Combine(directory, "sign-in.bin");

        internal bool Exists => File.Exists(FilePath);

        /// <summary>Creates the folder, or resets its permissions, so ordinary users can't read or change anything in it.</summary>
        internal void PrepareFolder()
        {
            if (!restrictFolder)
            {
                Directory.CreateDirectory(directory);
                return;
            }

            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            foreach (WellKnownSidType who in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
            {
                security.AddAccessRule(new FileSystemAccessRule(
                    new SecurityIdentifier(who, null), FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            }

            var info = new DirectoryInfo(directory);
            if (info.Exists)
            {
                info.SetAccessControl(security);
            }
            else
            {
                info.Create(security);
            }
        }

        internal void Save(SignInProfile profile)
        {
            PrepareFolder();
            byte[] plain = profile.Serialize();
            try
            {
                string temp = FilePath + ".new";
                File.WriteAllBytes(temp, protect(plain));
                File.Move(temp, FilePath, overwrite: true);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plain);
            }
        }

        internal void Delete()
        {
            if (Exists)
            {
                File.Delete(FilePath);
            }
        }

        /// <summary>The stored profile, or null when there is none or it can't be used.</summary>
        internal SignInProfile Load(out string problem)
        {
            problem = "none stored";
            if (!Exists)
            {
                return null;
            }

            byte[] plain = null;
            try
            {
                plain = unprotect(File.ReadAllBytes(FilePath));
                return SignInProfile.Parse(plain, out problem);
            }
            catch (Exception e) when (e is CryptographicException or IOException or UnauthorizedAccessException)
            {
                problem = e.GetType().Name;
                return null;
            }
            finally
            {
                if (plain != null)
                {
                    CryptographicOperations.ZeroMemory(plain);
                }
            }
        }
    }
}
