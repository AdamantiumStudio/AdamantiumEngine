using System;
using System.Linq;
using Adamantium.Core.Reflection;
using NUnit.Framework;

namespace Adamantium.CoreTests;

[TestFixture]
public class EnumValuesTests
{
    // Of ints and of bytes, flags, two names for a value, and values below zero.
    [TestCase(typeof(DayOfWeek))]
    [TestCase(typeof(System.Security.SecurityRuleSet))]
    [TestCase(typeof(System.Reflection.MethodAttributes))]
    [TestCase(typeof(System.IO.FileAttributes))]
    [TestCase(typeof(System.Reflection.Emit.OperandType))]
    [TestCase(typeof(System.Runtime.InteropServices.VarEnum))]
    [TestCase(typeof(System.Threading.Tasks.TaskStatus))]
    [TestCase(typeof(System.Globalization.NumberStyles))]
    [TestCase(typeof(System.Net.Sockets.SocketError))]
    public void TheValues_AreThoseOfTheEnum_InItsOrder(Type type)
    {
        var values = EnumValues.Get(type);

        Assert.That(values, Is.EqualTo(Enum.GetValues(type).Cast<object>()));
        Assert.That(values, Is.All.InstanceOf(type));
    }
}
