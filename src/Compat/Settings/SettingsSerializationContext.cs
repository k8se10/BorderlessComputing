// Copyright (c) Microsoft Corporation and Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.
// Borderless Computing: stand-in for a PowerToys component this fork no longer depends on.

using System.Text.Json.Serialization;

namespace Microsoft.PowerToys.Settings.UI.Library
{
    // Source-generated JSON metadata for the settings types this app uses (trimmed from PowerToys' larger context).
    [JsonSourceGenerationOptions(WriteIndented = true, IncludeFields = true)]
    [JsonSerializable(typeof(MouseWithoutBordersSettings))]
    [JsonSerializable(typeof(MouseWithoutBordersProperties))]
    [JsonSerializable(typeof(BoolProperty))]
    [JsonSerializable(typeof(IntProperty))]
    [JsonSerializable(typeof(StringProperty))]
    [JsonSerializable(typeof(HotkeySettings))]
    public partial class SettingsSerializationContext : JsonSerializerContext
    {
    }
}
