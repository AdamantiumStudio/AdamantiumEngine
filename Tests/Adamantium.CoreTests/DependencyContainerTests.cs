using System;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Core.DependencyInjection;
using Adamantium.CoreTests.Services;
using NUnit.Framework;

namespace Adamantium.CoreTests
{
    public class DependencyContainerTests
    {
        private IDependencyResolver container;
        
        [SetUp]
        public void Setup()
        {
            container = new AdamantiumDependencyContainer();
            var containerRegistry = (IContainerRegistry)container;
            containerRegistry.Register<IContactsService, ContactsService>();
            containerRegistry.Register<ICommonService, CommonService>();
            containerRegistry.Register<IItemsApi, ItemsApi>();
            containerRegistry.Register<IItemsService, ItemsService>();
            containerRegistry.Register<IMediaService, MediaService>();
        }

        [Test]
        public void TransientTest()
        {
            var instance1 = container.Resolve<ICommonService>();
            var instance2 = container.Resolve<ICommonService>();
            Assert.IsFalse(instance1 == instance2);
            Assert.Pass();
        }
        
        [Test]
        public void SingletonTest()
        {
            container = new AdamantiumDependencyContainer();
            var containerRegistry = (IContainerRegistry)container;
            containerRegistry.Register<IContactsService, ContactsService>();
            containerRegistry.RegisterSingleton<ICommonService, CommonService>();
            containerRegistry.Register<IItemsApi, ItemsApi>();
            containerRegistry.Register<IItemsService, ItemsService>();
            containerRegistry.Register<IMediaService, MediaService>();
            
            var instance1 = container.Resolve<ICommonService>();
            var instance2 = container.Resolve<ICommonService>();
            Assert.IsTrue(instance1 == instance2);
            Assert.IsTrue(instance1.ContactsService == instance2.ContactsService);
            Assert.IsTrue(instance1.ItemsService == instance2.ItemsService);
            Assert.IsTrue(instance1.MediaService == instance2.MediaService);
            Assert.Pass();
        }
        
        [Test]
        public void SingletonItemsApiTest()
        {
            container = new AdamantiumDependencyContainer();
            var containerRegistry = (IContainerRegistry)container;
            containerRegistry.Register<IContactsService, ContactsService>();
            containerRegistry.Register<ICommonService, CommonService>();
            containerRegistry.RegisterSingleton<IItemsApi, ItemsApi>();
            containerRegistry.Register<IItemsService, ItemsService>();
            containerRegistry.Register<IMediaService, MediaService>();
            
            var instance1 = container.Resolve<ICommonService>();
            var instance2 = container.Resolve<ICommonService>();
            Assert.IsTrue(instance1.ItemsService.ItemsApi == instance2.ItemsService.ItemsApi);
            Assert.Pass();
        }

        [Test]
        public void NamedInstancesTest()
        {
            container = new AdamantiumDependencyContainer();
            var containerRegistry = (IContainerRegistry)container;
            containerRegistry.RegisterInstance<INamingService>(new NamingService("ContactsService1"), "ContactsService1");
            containerRegistry.RegisterInstance<INamingService>(new NamingService("ContactsService2"), "ContactsService2");

            var named1 = container.Resolve<INamingService>("ContactsService1");
            var named2 = container.Resolve<INamingService>("ContactsService2");
            
            Assert.IsTrue(named1.Name != named2.Name);
        }
        
        [Test]
        public void UnnamedInstancesTest()
        {
            container = new AdamantiumDependencyContainer();
            var containerRegistry = (IContainerRegistry)container;
            containerRegistry.RegisterInstance<INamingService>(new NamingService(""));
            containerRegistry.RegisterInstance<INamingService>(new NamingService("ContactsService2"), "ContactsService2");

            var named1 = container.Resolve<INamingService>();
            var named2 = container.Resolve<INamingService>("ContactsService2");
            
            Assert.IsTrue(string.IsNullOrEmpty(named1.Name));
            Assert.IsTrue(named2.Name == "ContactsService2");
        }

        [Test]
        public void ACircularDependency_IsReported_AndTheContainerResolvesOnAfterIt()
        {
            Assert.Throws<ArgumentException>(() => container.Resolve<CircularFirst>());
            Assert.That(container.Resolve<IItemsService>(), Is.Not.Null, "the failed chain left nothing behind");
        }

        // A loop through a constructor that resolves from the container itself is an error to catch, not a crash.
        [Test]
        public void ACircularDependencyThroughAConstructorThatResolvesItself_IsAnErrorNotACrash()
        {
            var registry = (IContainerRegistry)container;
            registry.RegisterInstance<IDependencyResolver>(container);

            var thrown = Assert.Catch(() => container.Resolve<LocatingFirst>());
            var inner = thrown;
            while (inner.InnerException != null && inner is not ArgumentException)
            {
                inner = inner.InnerException;
            }

            Assert.That(inner, Is.TypeOf<ArgumentException>().And.Message.Contains("Circular dependency"));
        }

        // Each resolution is a chain of its own: many at once on many threads never read one another as a loop.
        [Test]
        public void ResolvingAtOnceOnManyThreads_IsNeverTakenForACircularDependency()
        {
            var failures = 0;
            Parallel.For(0, 2000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ =>
            {
                try
                {
                    container.Resolve<IItemsService>();
                }
                catch (ArgumentException)
                {
                    Interlocked.Increment(ref failures);
                }
            });

            Assert.That(failures, Is.Zero);
        }

        // Registered again after it was made: still the same registration, reported as one already there.
        [Test]
        public void ASingletonRegisteredAgainAfterItWasMade_IsReportedAsAlreadyRegistered()
        {
            var registry = (IContainerRegistry)new AdamantiumDependencyContainer();
            registry.RegisterInstance<MadeCount>(new MadeCount());
            registry.RegisterSingleton<SlowlyMade>();
            ((IDependencyResolver)registry).Resolve<SlowlyMade>();

            Assert.That(() => registry.RegisterSingleton<SlowlyMade>(),
                Throws.ArgumentException.With.Message.Contains("already registered"));
        }

        // A circular dependency of singletons entered from both ends on two threads at once, each holding its own when
        // it asks for the other's: reported on both, as on one thread, not waited on forever.
        [Test]
        public void SingletonsDependingOnEachOther_AskedForFromBothEndsAtOnce_AreReportedNotWaitedOn()
        {
            var registry = (IContainerRegistry)new AdamantiumDependencyContainer();
            registry.RegisterInstance<RingMeeting>(new RingMeeting());
            registry.Register<RingGate, RingGate>();
            registry.RegisterSingleton<RingFirst>();
            registry.RegisterSingleton<RingSecond>();
            var resolver = (IDependencyResolver)registry;

            var failures = new Exception[2];
            var askers = new[]
            {
                new Thread(() => failures[0] = Failure(() => resolver.Resolve<RingFirst>())) { IsBackground = true },
                new Thread(() => failures[1] = Failure(() => resolver.Resolve<RingSecond>())) { IsBackground = true },
            };
            foreach (var asker in askers) asker.Start();
            foreach (var asker in askers)
            {
                Assert.That(asker.Join(TimeSpan.FromSeconds(10)), Is.True, "a thread waited forever");
            }

            Assert.That(failures, Has.All.TypeOf<ArgumentException>().And.Message.Contains("Circular dependency"));
        }

        // Its constructor asks the container itself - not the resolver it is given - for the singleton being made: a
        // chain of its own, on the thread already making it. Reported, not made again and again until the stack ran out.
        [Test]
        public void ASingletonAskingTheContainerForItselfWhileMade_IsACircularDependency()
        {
            var container = new AdamantiumDependencyContainer();
            var registry = (IContainerRegistry)container;
            registry.RegisterInstance<ContainerHolder>(new ContainerHolder { Resolver = container });
            registry.RegisterSingleton<SelfAsking>();

            var failure = Failure(() => container.Resolve<SelfAsking>());

            Assert.That(failure?.InnerException ?? failure,
                Is.TypeOf<ArgumentException>().And.Message.Contains("Circular dependency"));
        }

        private static Exception Failure(Action resolve)
        {
            try
            {
                resolve();
                return null;
            }
            catch (Exception failure)
            {
                return failure;
            }
        }

        // A singleton asked for on many threads at once, before anyone made it: made once, and all get that one.
        [Test]
        public void ASingletonAskedForOnManyThreadsAtOnce_IsMadeOnce()
        {
            const int threads = 8;
            var made = new MadeCount();
            var registry = (IContainerRegistry)new AdamantiumDependencyContainer();
            registry.RegisterInstance<MadeCount>(made);
            registry.RegisterSingleton<SlowlyMade>();
            var resolver = (IDependencyResolver)registry;

            var got = new SlowlyMade[threads];
            var failures = new Exception[threads];
            using var start = new Barrier(threads);
            var askers = new Thread[threads];
            for (var i = 0; i < threads; i++)
            {
                var index = i;
                askers[i] = new Thread(() =>
                {
                    try
                    {
                        start.SignalAndWait();
                        got[index] = resolver.Resolve<SlowlyMade>();
                    }
                    catch (Exception failure)
                    {
                        failures[index] = failure;
                    }
                }) { IsBackground = true };
                askers[i].Start();
            }

            foreach (var asker in askers)
            {
                Assert.That(asker.Join(TimeSpan.FromSeconds(10)), Is.True, "a thread asking for it hung");
            }

            Assert.Multiple(() =>
            {
                Assert.That(failures, Has.All.Null, "none failed");
                Assert.That(made.Count, Is.EqualTo(1), "made once");
                Assert.That(got, Has.All.SameAs(got[0]), "all got that one");
            });
        }

        // Both found it missing and both registered it: the second was told it was registered already.
        [Test]
        public void ATypeNeverRegistered_AskedForOnManyThreadsAtOnce_IsRegisteredOnce()
        {
            const int threads = 8;
            for (var round = 0; round < 200; round++)
            {
                var resolver = (IDependencyResolver)new AdamantiumDependencyContainer { Log = null };
                var failures = new Exception[threads];
                using var start = new Barrier(threads);
                var askers = new Thread[threads];
                for (var i = 0; i < threads; i++)
                {
                    var index = i;
                    askers[i] = new Thread(() =>
                    {
                        try
                        {
                            start.SignalAndWait();
                            resolver.Resolve<NeverRegistered>();
                        }
                        catch (Exception failure)
                        {
                            failures[index] = failure;
                        }
                    }) { IsBackground = true };
                    askers[i].Start();
                }

                foreach (var asker in askers)
                {
                    Assert.That(asker.Join(TimeSpan.FromSeconds(10)), Is.True, "a thread asking for it hung");
                }

                Assert.That(failures, Has.All.Null, $"none failed (round {round})");
            }
        }

        // The instance took the lifetime of the type's first registration - the container's own, Transient - so a new
        // one was made in its place on every ask.
        [Test]
        public void AnInstanceRegisteredUnderANameAfterItsTypeWasAskedFor_IsWhatThatNameResolves()
        {
            var registry = (IContainerRegistry)new AdamantiumDependencyContainer { Log = null };
            var resolver = (IDependencyResolver)registry;
            var given = new NeverRegistered();

            resolver.Resolve<NeverRegistered>();
            registry.RegisterInstance<NeverRegistered>(given, "main");

            Assert.That(resolver.Resolve<NeverRegistered>("main"), Is.SameAs(given));
        }

        // The container's own registration stood in its way: reported as registered already.
        [Test]
        public void ATypeRegisteredAsASingletonAfterItWasAskedFor_IsThenASingleton()
        {
            var registry = (IContainerRegistry)new AdamantiumDependencyContainer { Log = null };
            var resolver = (IDependencyResolver)registry;

            resolver.Resolve<NeverRegistered>();
            registry.RegisterSingleton<NeverRegistered>();

            Assert.That(resolver.Resolve<NeverRegistered>(), Is.SameAs(resolver.Resolve<NeverRegistered>()));
        }

        // Counted the container's own registration, so a registration guarded by the check was never made.
        [Test]
        public void ATypeOnlyAskedFor_IsNotRegistered()
        {
            var registry = (IContainerRegistry)new AdamantiumDependencyContainer { Log = null };

            ((IDependencyResolver)registry).Resolve<NeverRegistered>();

            Assert.That(registry.IsRegistered<NeverRegistered>(), Is.False);
        }
    }
}