#nullable enable
using NUnit.Framework;
using ActorWorkspace.ArcaneLedger.ActorBehaviour;
using ActorWorkspace.Tests;

namespace ActorWorkspace.ArcaneLedger.Tests
{
    // DefaultALProcessor.SetDebugger()(IALProcessorDebugger)の EditMode テスト
    public class ALProcessorDebuggerTests
    {
        class TestProcessor : DefaultALProcessor
        {
            public override ALProcessorConfig Config => new() { StatCapacity = 1, MaxLifeStatId = 0, MoveSpeedStatId = -1 };
        }

        class TestDebugger : IALProcessorDebugger
        {
            public IALProcessor? Attached;
            public int AttachedCount;
            public int DetachedCount;

            public void OnAttached(IALProcessor processor)
            {
                Attached = processor;
                AttachedCount++;
            }

            public void OnDetached()
            {
                Attached = null;
                DetachedCount++;
            }
        }

        StubAWActor actor = null!;
        TestProcessor processor = null!;

        [SetUp]
        public void SetUp()
        {
            actor = new StubAWActor(1, 0);
            var behaviour = actor.ActorBehaviourController.Add<ArcaneLedgerBehaviour<TestProcessor>>()!;
            processor = (TestProcessor)behaviour.Processor;
        }

        [TearDown]
        public void TearDown()
        {
            actor.Dispose();
        }

        [Test]
        public void 渡すとOnAttachedが呼ばれる()
        {
            var debugger = new TestDebugger();

            processor.SetDebugger(debugger);

            Assert.AreSame(debugger, processor.Debugger);
            Assert.AreSame(processor, debugger.Attached);
            Assert.AreEqual(1, debugger.AttachedCount);
            Assert.AreEqual(0, debugger.DetachedCount);
        }

        [Test]
        public void 同じものを渡し直しても呼ばれない()
        {
            var debugger = new TestDebugger();
            processor.SetDebugger(debugger);

            processor.SetDebugger(debugger);

            Assert.AreEqual(1, debugger.AttachedCount);
            Assert.AreEqual(0, debugger.DetachedCount);
        }

        [Test]
        public void 別のものを渡すと前のものは外れる()
        {
            var first = new TestDebugger();
            var second = new TestDebugger();
            processor.SetDebugger(first);

            processor.SetDebugger(second);

            Assert.AreEqual(1, first.DetachedCount);
            Assert.IsNull(first.Attached);
            Assert.AreSame(processor, second.Attached);
            Assert.AreSame(second, processor.Debugger);
        }

        [Test]
        public void nullを渡すと外れる()
        {
            var debugger = new TestDebugger();
            processor.SetDebugger(debugger);

            processor.SetDebugger(null);

            Assert.AreEqual(1, debugger.DetachedCount);
            Assert.IsNull(processor.Debugger);
        }

        [Test]
        public void 破棄すると外れる()
        {
            var debugger = new TestDebugger();
            processor.SetDebugger(debugger);

            processor.Dispose();

            Assert.AreEqual(1, debugger.DetachedCount);
            Assert.IsNull(processor.Debugger);
        }
    }
}
#nullable restore
