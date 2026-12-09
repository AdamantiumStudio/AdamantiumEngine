using System.Threading;

namespace Adamantium.CoreTests.Services
{
    /// <summary>How many <see cref="SlowlyMade"/> were made.</summary>
    public class MadeCount
    {
        public int Count;
    }

    /// <summary>A service whose constructor takes a while, so threads asking for it at once overlap there.</summary>
    public class SlowlyMade
    {
        public SlowlyMade(MadeCount made)
        {
            Interlocked.Increment(ref made.Count);
            Thread.Sleep(20);
        }
    }
}
