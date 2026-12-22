using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Graphics.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>What was let go of waits for the render devices, none of which goes while it is asked.</summary>
[TestFixture]
public class RetiredResourcesTests
{
    [Test]
    public void ADeviceAskedAboutItsFrames_CannotBeTakenOffTheListMeanwhile()
    {
        var devicesLock = new object();
        var isListFree = true;
        var device = Stub<IGraphicsDevice>.Make(member =>
        {
            if (member != "get_HasNoFramesInFlight") return null;

            isListFree = Task.Run(() => TryTake(devicesLock)).Result;
            return true;
        });
        var main = Stub<IMainGraphicsDevice>.Make((member, arguments) =>
        {
            if (member == nameof(IMainGraphicsDevice.CollectDevices)) ((List<IGraphicsDevice>)arguments[0]).Add(device);
            return null;
        });
        var retired = new RetiredResources(main, devicesLock);
        var resource = new MemoryStream();
        retired.Add(resource);

        retired.Release();

        Assert.Multiple(() =>
        {
            Assert.That(isListFree, Is.False, "the list is guarded while the device answers");
            Assert.That(resource.CanRead, Is.False, "nothing is in flight, so the resource is disposed");
            Assert.That(TryTake(devicesLock), Is.True, "and the list is let go of afterwards");
        });
    }

    private static bool TryTake(object guard)
    {
        if (!Monitor.TryEnter(guard)) return false;

        Monitor.Exit(guard);
        return true;
    }

    private class Stub<T> : DispatchProxy where T : class
    {
        private Func<string, object[], object> _answer;

        public static T Make(Func<string, object> answer) => Make((member, _) => answer(member));

        public static T Make(Func<string, object[], object> answer)
        {
            var made = Create<T, Stub<T>>();
            ((Stub<T>)(object)made)._answer = answer;
            return made;
        }

        protected override object Invoke(MethodInfo method, object[] arguments)
        {
            var answer = _answer(method!.Name, arguments);
            var type = method.ReturnType;
            return answer ?? (type.IsValueType && type != typeof(void) ? Activator.CreateInstance(type) : null);
        }
    }
}
