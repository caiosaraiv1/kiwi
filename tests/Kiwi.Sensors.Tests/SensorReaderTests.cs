using Kiwi.Core.Contracts;
using Kiwi.Core.Models;
using LibreHardwareMonitor.Hardware;
using Hardware = Kiwi.Core.Models.Hardware;

namespace Kiwi.Sensors.Tests;

public class SensorReaderTests
{
    private const string ProcessorName = "AMD Ryzen 7 5700X 8-Core Processor";

    private static FakePart Cpu() => new FakePart("AMD Ryzen 7 5700X")
        .With(SensorType.Load, "CPU Total", 37)
        .With(SensorType.Temperature, "Core (Tctl/Tdie)", 61)
        .With(SensorType.Clock, "Cores (Average)", 4450)
        .With(SensorType.Clock, "Cores (Average Effective)", 900);

    private static FakePart Gpu() => new FakePart("AMD Radeon RX 9060 XT")
        .With(SensorType.Load, "GPU Core", 98)
        .With(SensorType.Load, "D3D 3D", 80)
        .With(SensorType.Temperature, "GPU Core", 67)
        .With(SensorType.Temperature, "GPU Hot Spot", 85)
        .With(SensorType.Clock, "GPU Core", 3258)
        .With(SensorType.SmallData, "GPU Memory Total", 16304);

    private static ISensorReader Open(FakeLibrary library, bool safeMode = false, FakeClock? clock = null) =>
        new SensorReaderFactory(() => library, () => clock ?? new FakeClock(null), () => ProcessorName, () => null)
            .Open(safeMode);

    [Fact]
    public void Maps_the_sensors_and_names()
    {
        using var reader = Open(new FakeLibrary { Cpu = Cpu(), Gpus = [Gpu()] });

        Assert.Equal(new SensorReadings(37, 61, 4450, 98, 67, 3258), reader.Read());
        Assert.Equal(new Hardware("Ryzen 7 5700X", "Radeon RX 9060 XT"), reader.Hardware);
    }

    [Fact]
    public void Missing_sensors_are_null()
    {
        using var reader = Open(new FakeLibrary { Cpu = new FakePart("cpu"), Gpus = [new FakePart("gpu")] });

        Assert.Equal(new SensorReadings(), reader.Read());
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(-1f)]
    public void Invalid_values_are_null(float value)
    {
        var library = new FakeLibrary
        {
            Cpu = Cpu().With(SensorType.Load, "CPU Total", value).With(SensorType.Temperature, "Core (Tctl/Tdie)", value),
            Gpus = [Gpu().With(SensorType.Clock, "GPU Core", value)],
        };
        using var reader = Open(library);

        var readings = reader.Read();

        Assert.Null(readings.CpuLoad);
        Assert.Null(readings.CpuTemperature);
        Assert.Null(readings.GpuClock);
    }

    [Fact]
    public void Zero_is_a_real_load_but_a_missing_temperature_or_clock()
    {
        var library = new FakeLibrary
        {
            Cpu = Cpu().With(SensorType.Load, "CPU Total", 0)
                .With(SensorType.Temperature, "Core (Tctl/Tdie)", 0)
                .With(SensorType.Clock, "Cores (Average)", 0),
            // An idle GPU that powers its core down reports a clock of 0.
            Gpus = [Gpu().With(SensorType.Load, "GPU Core", 0).With(SensorType.Clock, "GPU Core", 0)],
        };
        using var reader = Open(library);

        Assert.Equal(new SensorReadings(CpuLoad: 0, GpuLoad: 0, GpuTemperature: 67), reader.Read());
    }

    [Fact]
    public void Gpu_load_falls_back_to_the_3d_engine()
    {
        using var reader = Open(new FakeLibrary { Gpus = [Gpu().With(SensorType.Load, "GPU Core", null)] });

        Assert.Equal(80, reader.Read().GpuLoad);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0f)]
    [InlineData(float.NaN)]
    public void Cpu_clock_falls_back_to_windows(float? libraryClock)
    {
        var library = new FakeLibrary { Cpu = Cpu().With(SensorType.Clock, "Cores (Average)", libraryClock) };
        using var reader = Open(library, clock: new FakeClock(4200));

        Assert.Equal(4200, reader.Read().CpuClock);
    }

    [Fact]
    public void Library_clock_is_preferred()
    {
        var clock = new FakeClock(4200);
        using var reader = Open(new FakeLibrary { Cpu = Cpu() }, clock: clock);

        Assert.Equal(4450, reader.Read().CpuClock);
        Assert.Equal(0, clock.Reads);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_gpu_with_the_most_dedicated_memory_is_used(bool integratedFirst)
    {
        var integrated = new FakePart("AMD Radeon(TM) Graphics")
            .With(SensorType.Load, "GPU Core", 3)
            .With(SensorType.SmallData, "D3D Dedicated Memory Total", 512);
        var discrete = Gpu();
        var library = new FakeLibrary { Gpus = integratedFirst ? [integrated, discrete] : [discrete, integrated] };
        using var reader = Open(library);

        Assert.Equal("Radeon RX 9060 XT", reader.Hardware.Gpu);
        Assert.Equal(98, reader.Read().GpuLoad);
    }

    [Fact]
    public void A_gpu_that_fails_does_not_hide_the_other()
    {
        var broken = new FakePart("broken") { Throws = true };
        using var reader = Open(new FakeLibrary { Gpus = [broken, Gpu()] });

        Assert.Equal(98, reader.Read().GpuLoad);
    }

    [Fact]
    public void Safe_mode_never_touches_the_processor()
    {
        var cpu = Cpu();
        var library = new FakeLibrary { Cpu = cpu, Gpus = [Gpu()] };
        var clocksOpened = 0;
        var factory = new SensorReaderFactory(
            () => library,
            () =>
            {
                clocksOpened++;
                return new FakeClock(4200);
            },
            () => ProcessorName,
            () => new MemoryReading(14_000, 32_000));

        using var reader = factory.Open(safeMode: true);

        Assert.Equal(
            new SensorReadings(
                GpuLoad: 98, GpuTemperature: 67, GpuClock: 3258, MemoryUsed: 14_000, MemoryTotal: 32_000),
            reader.Read());
        Assert.Equal(["gpu"], library.Calls);
        Assert.Equal(0, cpu.Updates);
        Assert.Equal(0, clocksOpened);
        Assert.Equal("Ryzen 7 5700X", reader.Hardware.Cpu);
    }

    [Fact]
    public void The_processor_is_opened_before_the_gpus()
    {
        var library = new FakeLibrary();

        using var reader = Open(library);

        Assert.Equal(["cpu", "gpu"], library.Calls);
    }

    [Fact]
    public void A_processor_that_cannot_be_opened_leaves_the_gpu()
    {
        using var reader = Open(new FakeLibrary { CpuThrows = true, Gpus = [Gpu()] });

        Assert.Equal(new SensorReadings(GpuLoad: 98, GpuTemperature: 67, GpuClock: 3258), reader.Read());
    }

    [Fact]
    public void A_gpu_that_cannot_be_opened_leaves_the_processor()
    {
        using var reader = Open(new FakeLibrary { Cpu = Cpu(), GpuThrows = true });

        Assert.Equal(new SensorReadings(37, 61, 4450), reader.Read());
        Assert.Null(reader.Hardware.Gpu);
    }

    [Fact]
    public void A_part_that_starts_throwing_becomes_null_without_breaking_the_read()
    {
        var cpu = Cpu();
        using var reader = Open(new FakeLibrary { Cpu = cpu, Gpus = [Gpu()] });
        cpu.Throws = true;

        Assert.Equal(new SensorReadings(GpuLoad: 98, GpuTemperature: 67, GpuClock: 3258), reader.Read());
    }

    [Fact]
    public void Nothing_opening_gives_empty_readings()
    {
        var factory = new SensorReaderFactory(
            () => throw new InvalidOperationException("No library."),
            () => throw new InvalidOperationException("No counters."),
            () => throw new InvalidOperationException("No registry."),
            () => throw new InvalidOperationException("No memory status."));

        using var reader = factory.Open(safeMode: false);

        Assert.Equal(new SensorReadings(), reader.Read());
        Assert.Equal(new Hardware(null, null), reader.Hardware);
    }

    [Fact]
    public void Windows_tells_the_memory_in_use()
    {
        var memory = WindowsMemory.Read();

        Assert.NotNull(memory);
        Assert.InRange(memory.Value.Used, 1, memory.Value.Total);
    }

    [Fact]
    public void Dispose_releases_once_and_later_reads_are_empty()
    {
        var library = new FakeLibrary { Cpu = Cpu(), Gpus = [Gpu()] };
        var clock = new FakeClock(4200);
        var reader = Open(library, clock: clock);

        reader.Dispose();
        reader.Dispose();

        Assert.Equal(new SensorReadings(), reader.Read());
        Assert.Single(library.Calls, "dispose");
        Assert.True(clock.Disposed);
    }
}
