using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>The cache of effect pass shaders holds a pass only while it holds shaders of it.</summary>
[TestFixture]
public class EffectPassShaderCacheTests
{
    [Test]
    public void APassWhoseShadersCouldNotBeMade_IsNotHeld()
    {
        using var cache = new EffectPassShaderCache(DispatchProxy.Create<IGraphicsDevice, DeviceRefusingPassShaders>());

        var pass = AcquireRefused(cache);
        for (var i = 0; i < 3 && pass.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.Multiple(() =>
        {
            Assert.That(cache.Count, Is.Zero);
            Assert.That(pass.IsAlive, Is.False, "the cache still holds the pass");
        });
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AcquireRefused(IEffectPassShaderCache cache)
    {
        var pass = new EffectData.Pass { Name = "Refused" };
        Assert.Throws<NotSupportedException>(() => cache.Acquire(null, pass, "Effect", "Technique", "Refused"));
        return new WeakReference(pass);
    }
}
