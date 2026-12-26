using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

// A bus's processor: it works on what was mixed into the bus, before the bus's volume, block by block.
public partial class AudioEngineTests
{
    // One that changes nothing: the bus sounds as it did without it.
    [Test]
    public void AProcessorThatChangesNothing_LeavesTheBusAsItWas()
    {
        var samples = Noise(3000);
        var bus = _engine.AddBus(BusId.Master);
        _engine.SetVolume(bus, 0.5f);
        _engine.Play(Add(samples), new VoiceSettings { Bus = bus });
        var without = Render(3000);

        _engine = new AudioEngine();
        bus = _engine.AddBus(BusId.Master);
        _engine.SetVolume(bus, 0.5f);
        _engine.SetProcessor(bus, new Adding(0));
        _engine.Play(Add(samples), new VoiceSettings { Bus = bus });

        Assert.That(Render(3000), Is.EqualTo(without));
    }

    // What it adds is turned down by the bus's volume with the rest: it comes before it.
    [Test]
    public void AProcessor_WorksBeforeTheBusVolume()
    {
        var bus = _engine.AddBus(BusId.Master);
        _engine.SetVolume(bus, 0.5f);
        _engine.SetProcessor(bus, new Adding(1));
        _engine.Play(Add(Constant(4000)), new VoiceSettings { Bus = bus });

        Assert.That(Last(Render(1000)), Is.EqualTo((Middle + 1) * 0.5f).Within(Exact));
    }

    // Nothing plays through the bus: it is given silence, and what it makes of its own is heard - the master's too.
    [Test]
    public void WithNothingPlaying_WhatAProcessorMakes_IsHeard()
    {
        var bus = _engine.AddBus(BusId.Master);
        _engine.SetProcessor(bus, new Adding(0.25f));
        _engine.SetProcessor(BusId.Master, new Adding(0.5f));

        var rendered = Render(1000);

        Assert.That(rendered, Is.All.EqualTo(0.75f).Within(Exact));
    }

    // Told the bus's gain on each block, it hears the bus as it is played: through a change of volume, a mute, a wait
    // and going on - the frames it is not given, the bus is silent.
    [Test]
    public void AProcessor_IsToldTheBussGain_AsTheBusIsPlayed()
    {
        var bus = _engine.AddBus(BusId.Master);
        var listening = new Listening();
        _engine.SetProcessor(bus, listening);
        _engine.Play(Add(Noise(Rate)), new VoiceSettings { Bus = bus, Pan = -1 });
        var played = new List<float>(Render(512));
        _engine.SetVolume(bus, 0.5f);
        played.AddRange(Render(512));
        _engine.SetMuted(bus, true);
        played.AddRange(Render(512));
        _engine.SetMuted(bus, false);
        played.AddRange(Render(512));
        _engine.SetPaused(bus, true);
        played.AddRange(Render(768));
        _engine.SetPaused(bus, false);
        played.AddRange(Render(512));

        for (var frame = 0; frame < played.Count / 2; frame++)
        {
            var heard = listening.Heard.GetValueOrDefault(frame);
            Assert.That(heard, Is.EqualTo(played[frame * 2]).Within(Exact), $"frame {frame}");
        }

        Assert.That(listening.Heard, Has.Count.LessThan(played.Count / 2), "not given while it waits");
    }

    // Block after block, each told where it begins; not while the bus waits; let go of, it is called no more.
    [Test]
    public void AProcessor_IsGivenEachBlock_ButNotWhileTheBusWaits_NorOnceLetGoOf()
    {
        var bus = _engine.AddBus(BusId.Master);
        var processor = new Adding(0);
        _engine.SetProcessor(bus, processor);
        Render(768);

        _engine.SetPaused(bus, true);
        Render(512);
        var paused = processor.Frames.Count;
        _engine.SetPaused(bus, false);
        Render(256);
        _engine.SetProcessor(bus, null);
        Render(512);

        Assert.That(paused, Is.EqualTo(4), "the block it is turned down in, then no more");
        Assert.That(processor.Frames, Is.EqualTo(new long[] { 0, 256, 512, 768, 1280 }));
        Assert.That(processor.Shapes, Is.All.EqualTo((2, 256)));
    }

    // What it makes of its own is turned down as the bus waits, and up again as it goes on: no click either way.
    [Test]
    public void WhatAProcessorMakes_IsTurnedDownAndUp_AsTheBusWaitsAndGoesOn()
    {
        var bus = _engine.AddBus(BusId.Master);
        _engine.SetProcessor(bus, new Adding(0.5f));
        var all = new List<float>(Render(512));
        _engine.SetPaused(bus, true);
        all.AddRange(Render(256));
        var waiting = Render(512);
        all.AddRange(waiting);
        _engine.SetPaused(bus, false);
        all.AddRange(Render(512));

        Assert.That(waiting, Is.All.Zero);
        Assert.That(all[^1], Is.EqualTo(0.5f).Within(Exact));
        AssertSmooth([.. all], 0.01f);
    }

    // Given to a bus that waits, or one under another's solo, it is not heard at all until that ends.
    [TestCase(false)]
    [TestCase(true)]
    public void AProcessorGivenToABusQuietened_IsNotHeard(bool soloElsewhere)
    {
        var bus = _engine.AddBus(BusId.Master);
        if (soloElsewhere)
        {
            _engine.SetSolo(_engine.AddBus(BusId.Master), true);
        }
        else
        {
            _engine.SetPaused(bus, true);
        }

        Render(512);
        _engine.SetProcessor(bus, new Adding(0.5f));

        Assert.That(Render(512), Is.All.Zero);
    }

    // Removed, it is turned down with its bus.
    [Test]
    public void WhatAProcessorMakes_EndsWithItsBus_WithoutAClick()
    {
        var bus = _engine.AddBus(BusId.Master);
        _engine.SetProcessor(bus, new Adding(0.5f));
        var all = new List<float>(Render(512));
        _engine.RemoveBus(bus);
        all.AddRange(Render(512));

        Assert.That(all[^1], Is.Zero);
        AssertSmooth([.. all], 0.01f);
    }

    // Another bus soloed, what it makes goes quiet - but not a parent's, which the soloed one plays through.
    [Test]
    public void UnderAnotherBussSolo_WhatAProcessorMakes_GoesQuiet_ButNotAParentsOfIt()
    {
        var other = _engine.AddBus(BusId.Master);
        var parent = _engine.AddBus(BusId.Master);
        var soloed = _engine.AddBus(parent);
        _engine.SetProcessor(other, new Adding(0.25f));
        _engine.SetProcessor(parent, new Adding(0.125f));
        _engine.SetProcessor(BusId.Master, new Adding(0.5f));
        Assert.That(Last(Render(512)), Is.EqualTo(0.875f).Within(Exact));

        _engine.SetSolo(soloed, true);
        var all = new List<float>(Render(512));
        Assert.That(all[^1], Is.EqualTo(0.625f).Within(Exact));

        _engine.SetSolo(soloed, false);
        all.AddRange(Render(512));
        Assert.That(all[^1], Is.EqualTo(0.875f).Within(Exact));
        AssertSmooth([.. all], 0.01f);
    }

    // One that throws is taken off: the output goes on, and says why.
    [Test]
    public void AProcessorThatThrows_IsTakenOff_AndTheBusPlaysOn()
    {
        var bus = _engine.AddBus(BusId.Master);
        var throwing = new Throwing();
        _engine.SetProcessor(bus, throwing);
        _engine.Play(Add(Constant(Rate)), new VoiceSettings { Bus = bus, Pan = -1 });

        Assert.That(() => Render(256), Throws.Nothing);
        var after = Render(512);

        Assert.That(throwing.Calls, Is.EqualTo(1));
        Assert.That(_engine.ProcessorProblem, Is.EqualTo(Throwing.Message));
        Assert.That(after[^2], Is.EqualTo(1).Within(Exact));
    }

    // Removed with its bus, it is no longer held by the engine.
    [Test]
    public void ABusRemoved_LetsGoOfItsProcessor()
    {
        var bus = _engine.AddBus(BusId.Master);
        var given = Give(bus);
        Render(512);

        _engine.RemoveBus(bus);
        Render(512);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.That(given.IsAlive, Is.False);
    }

    // What was last set on it; nothing once taken off, or once the bus is gone - its place taken by another too.
    [Test]
    public void ProcessorOf_IsWhatWasLastSetOnTheBus()
    {
        var bus = _engine.AddBus(BusId.Master);
        var processor = new Adding(0);
        var masters = new Adding(0);
        _engine.SetProcessor(bus, processor);
        _engine.SetProcessor(BusId.Master, masters);
        var set = _engine.ProcessorOf(bus);
        var master = _engine.ProcessorOf(BusId.Master);
        _engine.SetProcessor(BusId.Master, null);

        _engine.RemoveBus(bus);
        Render(512);
        var again = _engine.AddBus(BusId.Master);

        Assert.That(set, Is.SameAs(processor));
        Assert.That(master, Is.SameAs(masters));
        Assert.That(_engine.ProcessorOf(BusId.Master), Is.Null);
        Assert.That(_engine.ProcessorOf(bus), Is.Null);
        Assert.That(_engine.ProcessorOf(again), Is.Null, "its slot taken again");
    }

    // Taken off for throwing, it is not there - but one set since is.
    [Test]
    public void ProcessorOf_ABusWhoseProcessorThrew_IsNone_UntilAnotherIsSet()
    {
        var bus = _engine.AddBus(BusId.Master);
        var other = _engine.AddBus(BusId.Master);
        _engine.SetProcessor(bus, new Throwing());
        _engine.SetProcessor(other, new Throwing());
        Render(256);
        // Before the engine heard of the throw.
        var replaced = new Adding(0);
        _engine.SetProcessor(other, replaced);

        Assert.That(_engine.ProcessorOf(bus), Is.Null);
        Assert.That(_engine.ProcessorOf(other), Is.SameAs(replaced));
    }

    // On one bus at a time: set on another, it leaves the one it was on - one fading out as it is removed too.
    [TestCase(false)]
    [TestCase(true)]
    public void AProcessorSetOnAnotherBus_LeavesTheOneItWasOn(bool removed)
    {
        var bus = _engine.AddBus(BusId.Master);
        var other = _engine.AddBus(BusId.Master);
        var processor = new Adding(0);
        _engine.SetProcessor(bus, processor);
        Render(256);

        if (removed)
        {
            _engine.RemoveBus(bus);
        }

        _engine.SetProcessor(other, processor);
        Render(256);

        Assert.That(processor.Frames, Is.EqualTo(new long[] { 0, 256 }), "once a block");
        Assert.That(_engine.ProcessorOf(bus), Is.Null);
        Assert.That(_engine.ProcessorOf(other), Is.SameAs(processor));
    }

    // Set again before the engine heard it threw, it is there.
    [Test]
    public void ProcessorOf_AProcessorSetAgainAfterItThrew_IsThere()
    {
        var bus = _engine.AddBus(BusId.Master);
        var once = new ThrowingOnce();
        _engine.SetProcessor(bus, once);
        Render(256);

        _engine.SetProcessor(bus, once);
        Render(256);

        Assert.That(_engine.ProcessorOf(bus), Is.SameAs(once));
    }

    [Test]
    public void ABusWithAProcessor_AllocatesNothingAsItPlays()
    {
        var bus = _engine.AddBus(BusId.Master);
        _engine.SetProcessor(bus, new Adding(0.1f, keeps: false));
        var sound = Add(Constant(100));
        var samples = new float[512];
        _engine.Render(samples, AudioFormat.Default);
        var least = long.MaxValue;
        for (var round = 0; round < 5; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var count = 0; count < 200; count++)
            {
                _engine.Play(sound, new VoiceSettings { Bus = bus });
                _engine.Render(samples, AudioFormat.Default);
            }

            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.That(least, Is.Zero);
    }

    // Made apart, so no local of the test keeps it.
    private WeakReference Give(BusId bus)
    {
        var processor = new Adding(0);
        _engine.SetProcessor(bus, processor);
        return new WeakReference(processor);
    }
}
