// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MouseWithoutBorders.Class
{
    /// <summary>
    /// Borderless Computing: on the first start, takes over the settings of PowerToys' Mouse Without Borders: the security
    /// key, the PC layout and every option. The file format is the same, and Windows' encryption of the key is per user, so
    /// it still opens. PowerToys' own file isn't changed.
    /// </summary>
    internal static class MwbImport
    {
        internal static string PowerToysFile(string localAppData) => Path.Combine(localAppData, "Microsoft", "PowerToys", "MouseWithoutBorders", "settings.json");

        internal static string OurFile(string localAppData) => Path.Combine(localAppData, "BorderlessComputing", "MouseWithoutBorders", "settings.json");

        /// <summary>True when settings were imported. Never replaces settings we already have.</summary>
        internal static bool Run(string localAppData)
        {
            string from = PowerToysFile(localAppData), to = OurFile(localAppData);
            if (File.Exists(to) || !File.Exists(from))
            {
                return false;
            }

            string temporary = to + "." + Guid.NewGuid().ToString("N") + ".import";
            try
            {
                if (Convert(File.ReadAllText(from)) is not string json)
                {
                    return false;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.WriteAllText(temporary, json);
                File.Move(temporary, to); // fails if another copy of the app was faster, which is fine
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                return false;
            }
            finally
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
            }
        }

        /// <summary>Null when this isn't a settings file with a key worth taking over.</summary>
        internal static string Convert(string json)
        {
            if (JsonNode.Parse(json) is not JsonObject root || root["properties"] is not JsonObject properties
                || properties["SecurityKey"] is not JsonObject key || key["value"] is not JsonValue value
                || !value.TryGetValue(out string code) || string.IsNullOrWhiteSpace(code))
            {
                return null;
            }

            // Ours differ here: the service is a separate one, the window is always ours, and setup is done.
            foreach (string name in new[] { "UseService", "ShowOriginalUI", "FirstRun" })
            {
                properties.Remove(name);
            }

            return root.ToJsonString();
        }
    }
}
