using System.Buffers.Binary;
using Kiwi.Core.Models;

namespace Kiwi.Storage;

/// <summary>
/// The binary format of one append and of a summary. Every blob starts with a version byte, so that the
/// format can change. Times are stored as the difference from the previous record of the same blob.
/// </summary>
internal static class Blobs
{
    // Version 2 added memory: two more values in a sensor sample, one more at the end of a summary.
    // A sample of version 1 reads as one of version 2 without them.
    private const byte Version = 2;
    private const int SensorValues = 8;

    // PresentMon writes milliseconds with four decimals. A frame time that survives the trip through an
    // integer of that precision takes 2 or 3 bytes instead of 8; any other is kept as the raw double.
    private const double Scale = 10_000;

    public static byte[] EncodeFrames(ReadOnlySpan<Frame> frames)
    {
        var writer = new Writer(frames.Length, maxRecordSize: 20);
        long time = 0, frameTime = 0;
        foreach (var frame in frames)
        {
            var scaled = Math.Round(frame.FrameTimeMs * Scale);
            var exact = Math.Abs(scaled) < 1e15
                && BitConverter.DoubleToInt64Bits((long)scaled / Scale) == BitConverter.DoubleToInt64Bits(frame.FrameTimeMs);
            var flags = (exact ? 2UL : 0) | (frame.AfterGap ? 1UL : 0);
            writer.Unsigned((ZigZag(frame.Time.Ticks - time) << 2) | flags);
            time = frame.Time.Ticks;
            if (exact)
            {
                writer.Unsigned(ZigZag((long)scaled - frameTime));
                frameTime = (long)scaled;
            }
            else
            {
                writer.Double(frame.FrameTimeMs);
            }
        }

        return writer.ToArray();
    }

    public static void DecodeFrames(byte[] blob, List<Frame> frames)
    {
        var reader = new Reader(blob);
        long time = 0, frameTime = 0;
        for (var left = reader.Count(); left > 0; left--)
        {
            var head = reader.Unsigned();
            time += UnZigZag(head >> 2);
            double milliseconds;
            if ((head & 2) != 0)
            {
                frameTime += UnZigZag(reader.Unsigned());
                milliseconds = frameTime / Scale;
            }
            else
            {
                milliseconds = reader.Double();
            }

            frames.Add(new Frame(new TimeSpan(time), milliseconds, (head & 1) != 0));
        }
    }

    /// <summary>How many records a blob of frames, sensors or focus changes holds.</summary>
    public static int Count(byte[] blob) => new Reader(blob).Count();

    public static byte[] EncodeSensors(ReadOnlySpan<SensorSample> samples)
    {
        var writer = new Writer(samples.Length, maxRecordSize: 43);
        long time = 0;
        Span<float?> values = stackalloc float?[SensorValues];
        foreach (var (at, readings) in samples)
        {
            writer.Unsigned(ZigZag(at.Ticks - time));
            time = at.Ticks;
            (values[0], values[1], values[2]) = (readings.CpuLoad, readings.CpuTemperature, readings.CpuClock);
            (values[3], values[4], values[5]) = (readings.GpuLoad, readings.GpuTemperature, readings.GpuClock);
            (values[6], values[7]) = (readings.MemoryUsed, readings.MemoryTotal);

            byte present = 0;
            for (var i = 0; i < values.Length; i++)
            {
                if (values[i] is not null) present |= (byte)(1 << i);
            }

            writer.Byte(present);
            foreach (var value in values)
            {
                if (value is { } number) writer.Single(number);
            }
        }

        return writer.ToArray();
    }

    public static void DecodeSensors(byte[] blob, List<SensorSample> samples)
    {
        var reader = new Reader(blob);
        long time = 0;
        Span<float?> values = stackalloc float?[SensorValues];
        for (var left = reader.Count(); left > 0; left--)
        {
            time += UnZigZag(reader.Unsigned());
            var present = reader.Byte();
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = (present & (1 << i)) != 0 ? reader.Single() : null;
            }

            samples.Add(new SensorSample(new TimeSpan(time),
                new SensorReadings(
                    values[0], values[1], values[2], values[3], values[4], values[5], values[6], values[7])));
        }
    }

    public static byte[] EncodeFocus(FocusChange change)
    {
        var writer = new Writer(1, maxRecordSize: 11);
        writer.Unsigned(ZigZag(change.Time.Ticks));
        writer.Byte(change.IsForeground ? (byte)1 : (byte)0);
        return writer.ToArray();
    }

    public static void DecodeFocus(byte[] blob, List<FocusChange> changes)
    {
        var reader = new Reader(blob);
        for (var left = reader.Count(); left > 0; left--)
        {
            var time = new TimeSpan(UnZigZag(reader.Unsigned()));
            changes.Add(new FocusChange(time, reader.Byte() != 0));
        }
    }

    /// <summary>Everything in a summary but its <see cref="SessionSummary.Info"/>, which is in the session's row.</summary>
    public static byte[] EncodeSummary(SessionSummary summary)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(Version);
        writer.Write(summary.TotalTime.Ticks);
        writer.Write(summary.ActiveTime.Ticks);
        writer.Write(summary.FrameCount);
        writer.Write(summary.AverageFps);
        writer.Write(summary.OnePercentLowFps);
        writer.Write(summary.MaxFrameTimeMs);
        writer.Write(summary.StutterCount);
        writer.Write(summary.PercentBelowTarget);
        foreach (var stats in (ReadOnlySpan<SensorStats?>)[summary.CpuLoad, summary.CpuTemperature, summary.CpuClock,
            summary.GpuLoad, summary.GpuTemperature, summary.GpuClock, summary.MemoryUsed])
        {
            writer.Write(stats is not null);
            if (stats is null) continue;
            writer.Write(stats.Average);
            writer.Write(stats.Maximum);
        }

        return stream.ToArray();
    }

    public static SessionSummary DecodeSummary(byte[] blob, SessionInfo info)
    {
        using var reader = new BinaryReader(new MemoryStream(blob));
        var version = reader.ReadByte();
        CheckVersion(version);

        SensorStats? Stats() => reader.ReadBoolean() ? new SensorStats(reader.ReadDouble(), reader.ReadDouble()) : null;

        // Arguments are evaluated left to right, in the order they were written.
        return new SessionSummary(info,
            new TimeSpan(reader.ReadInt64()), new TimeSpan(reader.ReadInt64()), reader.ReadInt32(),
            reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble(), reader.ReadInt32(), reader.ReadDouble(),
            Stats(), Stats(), Stats(), Stats(), Stats(), Stats(), version >= 2 ? Stats() : null);
    }

    private static void CheckVersion(byte version)
    {
        if (version is 0 or > Version) throw new InvalidDataException($"Unknown data format {version}.");
    }

    private static ulong ZigZag(long value) => (ulong)((value << 1) ^ (value >> 63));

    private static long UnZigZag(ulong value) => (long)(value >> 1) ^ -(long)(value & 1);

    private ref struct Writer
    {
        private readonly byte[] _buffer;
        private int _length;

        public Writer(int count, int maxRecordSize)
        {
            _buffer = new byte[11 + count * maxRecordSize];
            Byte(Version);
            Unsigned((ulong)count);
        }

        public void Byte(byte value) => _buffer[_length++] = value;

        public void Unsigned(ulong value)
        {
            while (value >= 0x80)
            {
                Byte((byte)(value | 0x80));
                value >>= 7;
            }

            Byte((byte)value);
        }

        public void Single(float value)
        {
            BinaryPrimitives.WriteSingleLittleEndian(_buffer.AsSpan(_length), value);
            _length += sizeof(float);
        }

        public void Double(double value)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(_buffer.AsSpan(_length), value);
            _length += sizeof(double);
        }

        public readonly byte[] ToArray() => _buffer.AsSpan(0, _length).ToArray();
    }

    private ref struct Reader
    {
        private ReadOnlySpan<byte> _rest;

        public Reader(byte[] blob)
        {
            _rest = blob;
            CheckVersion(Byte());
        }

        public int Count() => (int)Unsigned();

        public byte Byte()
        {
            var value = _rest[0];
            _rest = _rest[1..];
            return value;
        }

        public ulong Unsigned()
        {
            ulong value = 0;
            for (var shift = 0; ; shift += 7)
            {
                var next = Byte();
                value |= (ulong)(next & 0x7F) << shift;
                if (next < 0x80) return value;
            }
        }

        public float Single()
        {
            var value = BinaryPrimitives.ReadSingleLittleEndian(_rest);
            _rest = _rest[sizeof(float)..];
            return value;
        }

        public double Double()
        {
            var value = BinaryPrimitives.ReadDoubleLittleEndian(_rest);
            _rest = _rest[sizeof(double)..];
            return value;
        }
    }
}
