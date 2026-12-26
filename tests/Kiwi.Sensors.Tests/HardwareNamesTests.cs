namespace Kiwi.Sensors.Tests;

public class HardwareNamesTests
{
    [Theory]
    [InlineData("AMD Ryzen 7 5700X 8-Core Processor             ", "Ryzen 7 5700X")]
    [InlineData("AMD Ryzen 7 5800X3D 8-Core Processor", "Ryzen 7 5800X3D")]
    [InlineData("AMD Ryzen 5 5600G with Radeon Graphics", "Ryzen 5 5600G")]
    [InlineData("AMD Ryzen 7 7840HS w/ Radeon 780M Graphics", "Ryzen 7 7840HS")]
    [InlineData("AMD Ryzen Threadripper 3970X 32-Core Processor", "Ryzen Threadripper 3970X")]
    [InlineData("AMD FX(tm)-8350 Eight-Core Processor", "FX-8350")]
    [InlineData("Intel(R) Core(TM) i7-10700K CPU @ 3.80GHz", "i7-10700K")]
    [InlineData("12th Gen Intel(R) Core(TM) i5-12400F", "i5-12400F")]
    [InlineData("Intel(R) Core(TM) Ultra 7 265K", "Core Ultra 7 265K")]
    [InlineData("Intel(R) Core(TM)2 Duo CPU     E8400  @ 3.00GHz", "Core 2 Duo E8400")]
    [InlineData("Intel(R) Xeon(R) CPU E5-2670 v3 @ 2.30GHz", "Xeon E5-2670 v3")]
    public void Processor_names(string name, string expected) => Assert.Equal(expected, HardwareNames.Cpu(name));

    [Theory]
    [InlineData("AMD Radeon RX 9060 XT", "Radeon RX 9060 XT")]
    [InlineData("AMD Radeon(TM) Graphics", "Radeon Graphics")]
    [InlineData("NVIDIA GeForce RTX 4070 SUPER", "GeForce RTX 4070 SUPER")]
    [InlineData("NVIDIA GeForce RTX 3060 Laptop GPU", "GeForce RTX 3060 Laptop GPU")]
    [InlineData("Intel(R) Arc(TM) A770 Graphics", "Arc A770 Graphics")]
    [InlineData("Intel(R) UHD Graphics 630", "UHD Graphics 630")]
    public void Gpu_names(string name, string expected) => Assert.Equal(expected, HardwareNames.Gpu(name));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Unknown_names_are_null(string? name)
    {
        Assert.Null(HardwareNames.Cpu(name));
        Assert.Null(HardwareNames.Gpu(name));
    }
}
