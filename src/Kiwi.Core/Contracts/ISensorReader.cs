using Kiwi.Core.Models;

namespace Kiwi.Core.Contracts;

public interface ISensorReaderFactory
{
    /// <summary>Opens the sensors. This may take around a second.</summary>
    /// <param name="safeMode">Only the GPU is opened; the CPU, and its driver, are never touched. Memory is still read, from Windows.</param>
    ISensorReader Open(bool safeMode);
}

public interface ISensorReader : IDisposable
{
    /// <summary>The processor's name comes from Windows, not from its driver, so it is known in safe mode too.</summary>
    Hardware Hardware { get; }

    /// <summary>Reads all sensors now. An unavailable sensor gives null instead of an exception.</summary>
    SensorReadings Read();
}
