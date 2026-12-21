// Copyright (c) Microsoft Corporation and Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.
// Borderless Computing: stand-in for a PowerToys component this fork no longer depends on.

using System;

namespace Microsoft.PowerToys.Telemetry.Events
{
    public enum PartA_PrivTags : ulong
    {
        None = 0,
        ProductAndServiceUsage = 0x0000000002000000,
        ProductAndServicePerformance = 0x0000000001000000,
    }

    public interface IEvent
    {
        PartA_PrivTags PartA_PrivTags { get; }
    }

    public class EventBase
    {
        public bool UTCReplace_AppSessionGuid => true;

        public string EventName { get; set; } = string.Empty;
    }
}

namespace Microsoft.PowerToys.Telemetry
{
    using Microsoft.PowerToys.Telemetry.Events;

    // Borderless Computing sends no telemetry. Every call does nothing.
    public sealed class PowerToysTelemetry
    {
        public static PowerToysTelemetry Log { get; } = new PowerToysTelemetry();

        public void WriteEvent<T>(T telemetryEvent)
            where T : EventBase, IEvent
        {
        }
    }
}
