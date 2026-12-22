// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

// Borderless Computing: short original sounds for connections, switching, the window and clipboard/files (v0.5.4).
// Synthesised here at startup (no audio files, nothing to license) and played asynchronously from memory with
// PlaySound, so a caller never waits on audio. Never call Play from an input hook: use it from timers, socket
// threads or the UI (hooks must stay fast, see HookSender).
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

using MouseWithoutBorders.Core;

namespace MouseWithoutBorders.Class
{
    internal enum SoundKind
    {
        Connected,
        Disconnected,
        Switch,
        ToggleOn,
        ToggleOff,
        Click,
        Success,
        Error,
        Clipboard,
        File,
    }

    internal static class Sounds
    {
        private const int Rate = 44100;
        private const uint SndAsync = 0x0001;
        private const uint SndNoDefault = 0x0002;
        private const uint SndMemory = 0x0004;

        private static readonly object Gate = new();
        private static readonly Dictionary<SoundKind, (GCHandle Handle, int Length)> Cache = new();
        private static readonly Dictionary<SoundKind, long> LastPlayed = new();

        /// <summary>Plays a sound if sounds are on for this PC. Quiet kinds are rate-limited so they never pile up.</summary>
        internal static void Play(SoundKind kind)
        {
            try
            {
                if (!Setting.Values.PlaySounds || Common.RunOnLogonDesktop || Common.RunOnScrSaverDesktop)
                {
                    return;
                }

                IntPtr data;
                lock (Gate)
                {
                    long now = Environment.TickCount64;
                    int gap = kind switch
                    {
                        SoundKind.Switch => 120,
                        SoundKind.Click or SoundKind.ToggleOn or SoundKind.ToggleOff => 40,
                        SoundKind.Clipboard or SoundKind.File => 400,
                        _ => 250,
                    };
                    if (LastPlayed.TryGetValue(kind, out long last) && now - last < gap)
                    {
                        return;
                    }

                    LastPlayed[kind] = now;
                    if (!Cache.TryGetValue(kind, out var entry))
                    {
                        byte[] wav = Wav(Render(kind));
                        entry = (GCHandle.Alloc(wav, GCHandleType.Pinned), wav.Length); // Pinned for good: PlaySound reads it after returning.
                        Cache[kind] = entry;
                    }

                    data = entry.Handle.AddrOfPinnedObject();
                }

                uint flags = SndAsync | SndNoDefault | SndMemory;
                _ = PlaySound(data, IntPtr.Zero, flags);
            }
            catch (Exception e)
            {
                Logger.Log($"Sound {kind} failed: {e.Message}");
            }
        }

        [DllImport("winmm.dll", SetLastError = true)]
        private static extern bool PlaySound(IntPtr sound, IntPtr module, uint flags);

        /// <summary>A note: start (ms), frequency (Hz, gliding to <c>To</c> if set), length (ms), level and decay (ms).</summary>
        private readonly record struct Note(double At, double Hz, double Ms, double Level, double Decay, double To = 0, double Bright = 0.3);

        private static float[] Render(SoundKind kind)
        {
            Note[] notes = kind switch
            {
                // Two bright bell notes rising a fifth: a PC is here.
                SoundKind.Connected => [new(0, 659.25, 360, 0.30, 140), new(85, 987.77, 420, 0.30, 170)],

                // The same, falling and softer: a PC left.
                SoundKind.Disconnected => [new(0, 783.99, 340, 0.22, 120), new(110, 523.25, 420, 0.22, 160)],

                // A tiny dry tick when the pointer crosses to another PC.
                SoundKind.Switch => [new(0, 2100, 45, 0.11, 9, Bright: 0.1), new(0, 1050, 45, 0.06, 12, Bright: 0)],

                SoundKind.ToggleOn => [new(0, 880, 70, 0.16, 30, To: 1320, Bright: 0.15)],
                SoundKind.ToggleOff => [new(0, 1100, 70, 0.14, 30, To: 740, Bright: 0.15)],
                SoundKind.Click => [new(0, 1500, 35, 0.09, 7, Bright: 0.1)],

                // A quick rising arpeggio: paired, saved, done.
                SoundKind.Success => [new(0, 1046.5, 260, 0.20, 110), new(70, 1318.5, 260, 0.20, 110), new(140, 1568, 380, 0.22, 160)],

                // Two low, slightly sour notes: something needs a look.
                SoundKind.Error => [new(0, 392, 200, 0.24, 90, Bright: 0.5), new(120, 369.99, 300, 0.24, 130, Bright: 0.5)],

                // A soft pop with a falling pitch: clipboard arrived.
                SoundKind.Clipboard => [new(0, 1500, 90, 0.18, 30, To: 820, Bright: 0.1)],

                // Pop plus a bell: a file arrived.
                SoundKind.File => [new(0, 1500, 90, 0.18, 30, To: 820, Bright: 0.1), new(90, 1174.66, 380, 0.20, 150)],
                _ => [],
            };

            double total = 0;
            foreach (Note n in notes)
            {
                total = Math.Max(total, n.At + n.Ms);
            }

            int length = (int)(Rate * (total + 30) / 1000);
            var mix = new float[length];
            foreach (Note n in notes)
            {
                int start = (int)(Rate * n.At / 1000);
                int count = Math.Min((int)(Rate * n.Ms / 1000), length - start);
                double phase = 0;
                for (int i = 0; i < count; i++)
                {
                    double t = (double)i / Rate;
                    double ms = t * 1000;
                    double hz = n.To > 0 ? n.Hz + ((n.To - n.Hz) * Math.Min(1, ms / n.Ms)) : n.Hz;
                    phase += 2 * Math.PI * hz / Rate;
                    double attack = Math.Min(1, ms / 4);                  // 4 ms attack: no click.
                    double release = Math.Min(1, (n.Ms - ms) / 12);       // 12 ms fade at the end.
                    double env = attack * release * Math.Exp(-ms / n.Decay);
                    double wave = Math.Sin(phase) + (n.Bright * Math.Sin(2 * phase)) + (n.Bright * 0.35 * Math.Sin(3 * phase));
                    mix[start + i] += (float)(n.Level * env * wave / (1 + (1.35 * n.Bright)));
                }
            }

            // A short, quiet echo gives the bell sounds some air.
            if (kind is SoundKind.Connected or SoundKind.Disconnected or SoundKind.Success or SoundKind.File)
            {
                int delay = Rate * 70 / 1000;
                for (int i = delay; i < length; i++)
                {
                    mix[i] += mix[i - delay] * 0.18f;
                }
            }

            return mix;
        }

        private static byte[] Wav(float[] samples)
        {
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            int dataBytes = samples.Length * 2;
            w.Write("RIFF"u8);
            w.Write(36 + dataBytes);
            w.Write("WAVEfmt "u8);
            w.Write(16);
            w.Write((short)1);      // PCM
            w.Write((short)1);      // mono
            w.Write(Rate);
            w.Write(Rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write("data"u8);
            w.Write(dataBytes);
            foreach (float s in samples)
            {
                w.Write((short)Math.Clamp(s * 32767, -32767, 32767));
            }

            w.Flush();
            return ms.ToArray();
        }
    }
}
