using System;
using System.Linq;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>In a running world processors join and leave a service between frames, never in the middle of one.</summary>
[TestFixture]
public class ProcessorsBetweenFramesTests
{
    private Universe _universe;
    private EntityService _service;

    [SetUp]
    public void StartUniverse()
    {
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        _universe = new Universe(UniverseMode.Slave, false, container, new SharedDeviceService());
        _universe.InitializeUniverse();
        _service = _universe.EntityWorld.CreateService<ProcessorsOnlyService>(_universe.EntityWorld);
        _universe.EntityWorld.ServiceManager.OnFrameEnded();
    }

    [TearDown]
    public void ShutDown()
    {
        _universe.ShutDown();
        GpuFixture.ReleaseRenderDevices();
    }

    [Test]
    public void AttachedInAFrame_JoinsBeforeTheNext()
    {
        var added = new AttachmentCountingProcessor(-1);
        var adding = new AttachmentCountingProcessor();
        adding.Updating = () => _service.AttachProcessor(added);
        _service.AttachProcessor(adding);
        RunFrame();

        Assert.Multiple(() =>
        {
            Assert.That(added.Attached, Is.Zero, "not in the middle of the frame");
            Assert.That(_service.Processors, Is.EqualTo(new[] { adding }));
        });

        RunFrame();

        Assert.Multiple(() =>
        {
            Assert.That(added.Attached, Is.EqualTo(1), "asked for again, it is attached once");
            Assert.That(added.Updates, Is.EqualTo(1), "from the next frame's update on");
            Assert.That(_service.Processors, Is.EqualTo(new[] { added, adding }), "in its order");
        });
    }

    [Test]
    public void DetachedInAFrame_EndsItAndLeavesBeforeTheNext()
    {
        var last = new AttachmentCountingProcessor(1);
        var leaving = new AttachmentCountingProcessor();
        leaving.Updating = () =>
        {
            _service.DetachProcessor(leaving);
            _service.DetachProcessor(last);
        };
        _service.AttachProcessor(leaving);
        _service.AttachProcessor(last);
        RunFrame();

        Assert.Multiple(() =>
        {
            Assert.That(leaving.Detached, Is.Zero);
            Assert.That(last.Updates, Is.EqualTo(1), "the frame goes on through those it began with");
        });

        RunFrame();

        Assert.Multiple(() =>
        {
            Assert.That(leaving.Detached, Is.EqualTo(1));
            Assert.That(last.Detached, Is.EqualTo(1));
            Assert.That(leaving.Updates, Is.EqualTo(1));
            Assert.That(_service.Processors, Is.Empty);
        });
    }

    [Test]
    public void DetachedAndAttachedAgain_GoesAfterThoseOfItsOrder()
    {
        var first = new AttachmentCountingProcessor();
        var second = new AttachmentCountingProcessor();
        _service.AttachProcessor(first);
        _service.AttachProcessor(second);
        RunFrame();

        _service.DetachProcessor(first);
        _service.AttachProcessor(first);
        RunFrame();

        Assert.Multiple(() =>
        {
            Assert.That(_service.Processors, Is.EqualTo(new[] { second, first }));
            Assert.That(first.Attached, Is.EqualTo(2));
            Assert.That(first.Detached, Is.EqualTo(1));
        });
    }

    [Test]
    public void AttachedAndDetachedBeforeTheFrame_NeverJoins()
    {
        var processor = new AttachmentCountingProcessor();
        _service.AttachProcessor(processor);
        _service.DetachProcessor(processor);
        RunFrame();

        Assert.Multiple(() =>
        {
            Assert.That(processor.Attached, Is.Zero);
            Assert.That(_service.HasProcessorsToSync, Is.False);
            Assert.That(_service.Processors, Is.Empty);
        });
    }

    [Test]
    public void HelpersComeAndGoWithTheirProcessor()
    {
        var helper = new AttachmentCountingProcessor(5);
        var processor = new AttachmentCountingProcessor { Helper = helper };
        _service.AttachProcessor(processor);
        RunFrame();
        Assert.That(_service.Processors, Is.EqualTo(new[] { processor, helper }));

        _service.DetachProcessor(processor);
        RunFrame();
        Assert.Multiple(() =>
        {
            Assert.That(_service.Processors, Is.Empty);
            Assert.That(helper.Detached, Is.EqualTo(1));
        });
    }

    [Test]
    public void AHelperAlreadyWaiting_IsAttachedOnce()
    {
        var helper = new AttachmentCountingProcessor(5);
        var processor = new AttachmentCountingProcessor { Helper = helper };
        _service.AttachProcessor(processor);
        _service.AttachProcessor(helper);
        RunFrame();

        Assert.Multiple(() =>
        {
            Assert.That(_service.Processors, Is.EqualTo(new[] { processor, helper }));
            Assert.That(helper.Attached, Is.EqualTo(1));
        });
    }

    [Test]
    public void ASecondOfAKindHavingOne_IsRefusedAtOnce_AndTakenInItsPlace()
    {
        var first = new AttachmentCountingProcessor(0, false);
        var second = new AttachmentCountingProcessor(0, false);
        _service.AttachProcessor(first);
        Assert.Throws<InvalidOperationException>(() => _service.AttachProcessor(second), "one waiting to join counts");
        RunFrame();
        Assert.Throws<InvalidOperationException>(() => _service.AttachProcessor(second));

        _service.DetachProcessor(first);
        _service.AttachProcessor(second);
        RunFrame();

        Assert.That(_service.Processors, Is.EqualTo(new[] { second }));
    }

    [Test]
    public void AServiceTakenOut_DetachesItsProcessors_AndDropsThoseWaiting()
    {
        var attached = new AttachmentCountingProcessor();
        _service.AttachProcessor(attached);
        RunFrame();
        var waiting = new AttachmentCountingProcessor();
        _service.AttachProcessor(waiting);

        _universe.EntityWorld.RemoveService(_service);
        _universe.EntityWorld.ForceUpdate();
        RunFrame();

        Assert.Multiple(() =>
        {
            Assert.That(attached.Detached, Is.EqualTo(1));
            Assert.That(waiting.Attached, Is.Zero);
            Assert.That(_service.Processors.Any() || _service.HasProcessorsToSync, Is.False);
        });
    }

    private void RunFrame() => _universe.RunOnce(default(AppTime));
}
