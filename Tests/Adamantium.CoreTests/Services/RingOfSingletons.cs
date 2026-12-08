using System;
using System.Threading;

namespace Adamantium.CoreTests.Services
{
    /// <summary>Where the threads making <see cref="RingFirst"/> and <see cref="RingSecond"/> meet.</summary>
    public class RingMeeting
    {
        private int _gates;

        public Barrier Both { get; } = new(2);

        /// <summary>Whether this gate is one of the first two - the ones that meet.</summary>
        public bool Meets() => Interlocked.Increment(ref _gates) <= 2;
    }

    /// <summary>Made by each ring singleton before the other: both hold their own when they ask for the other.</summary>
    public class RingGate
    {
        public RingGate(RingMeeting meeting)
        {
            if (meeting.Meets()) meeting.Both.SignalAndWait(TimeSpan.FromSeconds(5));
        }
    }

    /// <summary>A singleton depending on <see cref="RingSecond"/>, which depends on it.</summary>
    public class RingFirst
    {
        public RingFirst(RingGate gate, RingSecond second)
        {
        }
    }

    /// <summary>A singleton depending on <see cref="RingFirst"/>, which depends on it.</summary>
    public class RingSecond
    {
        public RingSecond(RingGate gate, RingFirst first)
        {
        }
    }
}
