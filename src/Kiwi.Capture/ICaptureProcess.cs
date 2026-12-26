namespace Kiwi.Capture;

/// <summary>One run of PresentMon. Disposing it ends the process and removes its ETW session.</summary>
internal interface ICaptureProcess : IAsyncDisposable
{
    Stream Output { get; }

    /// <summary>Asks for an orderly end: what was captured is still written, and then Output ends.</summary>
    Task StopAsync();

    /// <summary>After Output has ended: whether Windows refused to let PresentMon trace.</summary>
    Task<bool> WasDeniedAsync();
}
