namespace Adamantium.Pulsar;

/// <summary>Makes what two ears hear of the voices placed in space, in place of their pan: one to an engine.</summary>
public interface ISpatializer
{
    /// <summary>Fills a voice's output, on the output's thread: it must not wait, allocate or call the engine.</summary>
    void Process(SpatialBlock block);
}
