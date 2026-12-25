using System;
using Adamantium.Core;
using NUnit.Framework;

namespace Adamantium.CoreTests;

[TestFixture]
public class ProcessMemoryTests
{
    [Test]
    public void TheProcess_HoldsMoreOfTheMachinesMemory_ThanItsManagedObjectsTake()
    {
        var held = new byte[8 << 20];
        Array.Fill(held, (byte)1);

        Assert.That(ProcessMemory.ManagedBytes, Is.GreaterThanOrEqualTo((ulong)held.Length));
        Assert.That(ProcessMemory.Bytes, Is.GreaterThan(ProcessMemory.ManagedBytes));
        GC.KeepAlive(held);
    }
}
