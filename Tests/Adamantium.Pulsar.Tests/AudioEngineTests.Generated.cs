using NUnit.Framework;
using Vector3F = Adamantium.Mathematics.Vector3<float>;

namespace Adamantium.Pulsar.Tests;

// A generated sound: each voice of it plays what a generator of its own makes, block by block, on the output's thread.
public partial class AudioEngineTests
{
    [Test]
    public void AGeneratedSound_PlaysWhatItsGeneratorMakes()
    {
        _engine.Play(_engine.AddSound(new MadeSound(() => new SteadyGenerator(0.25f))));

        Assert.That(Render(1000), Is.All.EqualTo(0.25f).Within(Exact));
    }

    // Two voices, two generators, each asked for every block at the engine's frame.
    [Test]
    public void EachVoice_HasAGeneratorOfItsOwn_AskedForEveryBlock()
    {
        var sound = new MadeSound(() => new SteadyGenerator(0.25f));
        var id = _engine.AddSound(sound);
        _engine.Play(id);
        _engine.Play(id);

        var rendered = Render(1000);

        Assert.Multiple(() =>
        {
            Assert.That(sound.Started, Has.Count.EqualTo(2));
            Assert.That(rendered, Is.All.EqualTo(0.5f).Within(Exact), "both heard");
            var frames = sound.Started[0].Frames;
            Assert.That(frames, Is.Ordered.Ascending.And.Unique);
            Assert.That(frames[0], Is.Zero);
            Assert.That(sound.Started[1].Frames, Is.EqualTo(frames));
        });
    }

    // The engine disposed with an output still playing: generators - those of voices still in the queue too - are
    // disposed, and none is asked for a block after.
    [Test]
    public void TheEngineDisposed_DisposesItsGenerators_AndAsksThemForNoMore()
    {
        var sound = new MadeSound(() => new SteadyGenerator(0.25f));
        var id = _engine.AddSound(sound);
        _engine.Play(id);
        Render(500);
        _engine.Play(id);
        var asked = sound.Started[0].Frames.Count;

        _engine.Dispose();
        var after = Render(500);

        Assert.Multiple(() =>
        {
            Assert.That(sound.Started.Select(generator => generator.IsDisposed), Is.All.True);
            Assert.That(sound.Started[0].Frames, Has.Count.EqualTo(asked));
            Assert.That(sound.Started[1].Frames, Is.Empty);
            Assert.That(after[^200..], Is.All.EqualTo(0f), "silent past the block mixed before");
        });
    }

    // A voice's generator, as its sound made it, while the voice plays; none for a read sound or once it ended.
    [Test]
    public void AVoicesGenerator_IsFound_WhileItPlays()
    {
        var sound = new MadeSound(() => new SteadyGenerator(0.25f));
        var voice = _engine.Play(_engine.AddSound(sound));
        var read = _engine.Play(_engine.AddSound(new SoundData(AudioFormat.Default, new float[2000])));

        var found = _engine.GeneratorOf<SteadyGenerator>(voice);
        var ofRead = _engine.GeneratorOf<SteadyGenerator>(read);
        _engine.Stop(voice);
        Render(1000);

        Assert.Multiple(() =>
        {
            Assert.That(found, Is.SameAs(sound.Started[0]));
            Assert.That(ofRead, Is.Null);
            Assert.That(_engine.GeneratorOf<SteadyGenerator>(voice), Is.Null, "ended");
            Assert.That(_engine.GeneratorOf<SteadyGenerator>(default), Is.Null);
        });
    }

    // Unheard, it goes on in time all the same; paused, it waits.
    [Test]
    public void ASilentVoice_IsGenerated_APausedOneIsNot()
    {
        var sound = new MadeSound(() => new SteadyGenerator(0.25f));
        var voice = _engine.Play(_engine.AddSound(sound), new VoiceSettings { Volume = 0 });

        var silent = Render(1000);
        var generated = sound.Started[0].Frames.Count;
        _engine.SetPaused(voice, true);
        Render(1000);

        Assert.Multiple(() =>
        {
            Assert.That(silent, Is.All.EqualTo(0f));
            Assert.That(generated, Is.GreaterThan(0));
            Assert.That(sound.Started[0].Frames, Has.Count.EqualTo(generated), "not while paused");
        });
    }

    // Its last block played, the voice ends, and its generator is let go off the output's thread.
    [Test]
    public void AGeneratorThatEnds_EndsItsVoice_AndIsDisposed()
    {
        var sound = new MadeSound(() => new SteadyGenerator(0.25f, blocks: 2));
        var voice = _engine.Play(_engine.AddSound(sound));

        var rendered = Render(2000);
        var generator = sound.Started[0];

        Assert.Multiple(() =>
        {
            Assert.That(_engine.IsPlaying(voice), Is.False);
            Assert.That(_engine.Voices, Is.Zero);
            Assert.That(generator.IsDisposed, Is.True);
            Assert.That(generator.Frames, Has.Count.EqualTo(2));
            Assert.That(rendered[1], Is.EqualTo(0.25f).Within(Exact), "its blocks heard");
            Assert.That(rendered[^1], Is.Zero, "then silence");
        });
    }

    [Test]
    public void AStoppedVoice_DisposesItsGenerator()
    {
        var sound = new MadeSound(() => new SteadyGenerator(0.25f));
        var voice = _engine.Play(_engine.AddSound(sound));
        Render(500);

        _engine.Stop(voice);
        Render(1000);

        Assert.Multiple(() =>
        {
            Assert.That(_engine.Voices, Is.Zero);
            Assert.That(sound.Started[0].IsDisposed, Is.True);
        });
    }

    // The game's code: one that throws ends its voice, said, and the output goes on.
    [Test]
    public void AGeneratorThatThrows_EndsItsVoice_AndIsSaid()
    {
        var sound = new MadeSound(() => new SteadyGenerator(0.25f, throws: true));
        _engine.Play(_engine.AddSound(sound));
        _engine.Play(Add(Constant(Rate)), new VoiceSettings { Pan = -1 });

        var rendered = Render(1000);

        Assert.Multiple(() =>
        {
            Assert.That(_engine.ProcessorProblem, Is.EqualTo(SteadyGenerator.Message));
            Assert.That(_engine.Voices, Is.EqualTo(1), "the other plays on");
            Assert.That(sound.Started[0].IsDisposed, Is.True);
            Assert.That(rendered[1], Is.Zero, "nothing of it heard");
        });
    }

    [Test]
    public void AStartThatThrows_PlaysNoVoice()
    {
        var id = _engine.AddSound(new MadeSound(() => new SteadyGenerator(0.25f), startThrows: true));

        Assert.Multiple(() =>
        {
            Assert.That(() => _engine.Play(id), Throws.InvalidOperationException.With.Message.EqualTo(MadeSound.Message));
            Assert.That(_engine.Voices, Is.Zero);
        });
    }

    [Test]
    public void AGeneratedSound_IsNotPlayedAtAnotherSpeed_NorMadeAtAnotherRate()
    {
        var id = _engine.AddSound(new MadeSound(() => new SteadyGenerator(0.25f)));

        Assert.Multiple(() =>
        {
            Assert.That(() => _engine.Play(id, new VoiceSettings { Speed = 2 }), Throws.ArgumentException);
            Assert.That(_engine.Voices, Is.Zero);
            Assert.That(() => new MadeSound(() => new SteadyGenerator(0), sampleRate: 44100), Throws.ArgumentException);
        });
    }

    // Placed in space, its two channels are heard as one, from where it is.
    [Test]
    public void AGeneratedSoundInSpace_IsHeardFromWhereItIs()
    {
        _engine.Play(_engine.AddSound(new MadeSound(() => new SteadyGenerator(0.25f))),
            new VoiceSettings { Spatial = new SpatialSettings { Place = new VoicePlace { Position = new Vector3F(5, 0, 0) } } });

        var rendered = Render(1000);

        Assert.That(rendered[^2], Is.LessThan(rendered[^1]), "louder on the right");
    }
}
