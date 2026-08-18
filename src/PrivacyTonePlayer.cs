using System;
using System.IO;
using System.Media;
using System.Threading;

namespace LenovoQuickControl
{
    internal static class PrivacyTonePlayer
    {
        private const int SampleRate = 22050;

        internal static void Play(bool enabled)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    using (MemoryStream wave = BuildWave(enabled))
                    using (SoundPlayer player = new SoundPlayer(wave))
                    {
                        player.PlaySync();
                    }
                }
                catch
                {
                    // A sound failure must never prevent a privacy switch.
                }
            });
        }

        private static MemoryStream BuildWave(bool enabled)
        {
            const int firstMilliseconds = 65;
            const int secondMilliseconds = 80;
            int firstFrequency = enabled ? 720 : 590;
            int secondFrequency = enabled ? 1040 : 390;
            short[] samples = new short[
                SamplesFor(firstMilliseconds) + SamplesFor(secondMilliseconds)];

            WriteTone(samples, 0, SamplesFor(firstMilliseconds), firstFrequency);
            WriteTone(samples, SamplesFor(firstMilliseconds), SamplesFor(secondMilliseconds), secondFrequency);

            MemoryStream stream = new MemoryStream(44 + samples.Length * 2);
            BinaryWriter writer = new BinaryWriter(stream);
            int dataLength = samples.Length * 2;
            writer.Write(new[] { 'R', 'I', 'F', 'F' });
            writer.Write(36 + dataLength);
            writer.Write(new[] { 'W', 'A', 'V', 'E' });
            writer.Write(new[] { 'f', 'm', 't', ' ' });
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(SampleRate);
            writer.Write(SampleRate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(new[] { 'd', 'a', 't', 'a' });
            writer.Write(dataLength);
            foreach (short sample in samples) writer.Write(sample);
            writer.Flush();
            stream.Position = 0;
            return stream;
        }

        private static int SamplesFor(int milliseconds)
        {
            return SampleRate * milliseconds / 1000;
        }

        private static void WriteTone(short[] samples, int offset, int count, int frequency)
        {
            int fadeSamples = Math.Max(1, SamplesFor(8));
            for (int index = 0; index < count; index++)
            {
                double envelope = 1.0;
                if (index < fadeSamples) envelope = (double)index / fadeSamples;
                else if (index >= count - fadeSamples)
                    envelope = (double)(count - index - 1) / fadeSamples;
                double phase = 2.0 * Math.PI * frequency * index / SampleRate;
                samples[offset + index] = (short)(Math.Sin(phase) * 5200 * envelope);
            }
        }
    }
}
