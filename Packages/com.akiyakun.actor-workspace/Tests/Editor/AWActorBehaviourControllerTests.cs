#nullable enable
using System.Collections.Generic;
using NUnit.Framework;
using afl;

namespace ActorWorkspace.Tests
{
    // AWActorBehaviourController の EditMode テスト(更新の中から振る舞いを足す AddBehaviourLater)
    // MEMO: スタブのアクター(StubAWActor)の振る舞いのコンテナを、テストから直接更新する
    public class AWActorBehaviourControllerTests
    {
        // 足される振る舞い
        class TargetBehaviour : AWActorBehaviour<IAWActor>
        {
            public override void OnRestore() { }
        }

        // 更新の中で TargetBehaviour を頼む振る舞い
        class RequesterBehaviour : AWActorBehaviour<IAWActor>
        {
            public override UpdateFlags UpdateFlags { get; protected set; } = UpdateFlags.Update | UpdateFlags.FixedUpdate;

            public int RequestCount = 1;
            public readonly List<TargetBehaviour> Added = new();
            public bool WasPending;
            public TargetBehaviour? GotDuringUpdate;

            public override void OnRestore() { }

            public override void OnUpdate(float deltaTime) => Request();
            public override void OnFixedUpdate(float deltaTime) => Request();

            void Request()
            {
                var controller = Actor.ActorBehaviourController;
                for (int i = 0; i < RequestCount; i++)
                {
                    controller.AddBehaviourLater<TargetBehaviour>(Added.Add);
                }
                WasPending = controller.IsAddPending<TargetBehaviour>();
                GotDuringUpdate = controller.Get<TargetBehaviour>();
            }
        }

        StubAWActor actor = null!;
        AWActorBehaviourController controller = null!;

        [SetUp]
        public void SetUp()
        {
            actor = new StubAWActor(1, 0);
            controller = actor.ActorBehaviourController;
        }

        [TearDown]
        public void TearDown()
        {
            actor.Dispose();
        }

        [Test]
        public void 更新の外ならすぐ足す()
        {
            TargetBehaviour? added = null;

            controller.AddBehaviourLater<TargetBehaviour>(b => added = b);

            Assert.IsFalse(controller.IsUpdating);
            Assert.IsNotNull(controller.Get<TargetBehaviour>());
            Assert.AreSame(controller.Get<TargetBehaviour>(), added);
        }

        [Test]
        public void 更新の中で頼むと更新が終わったところで足す()
        {
            var requester = controller.Add<RequesterBehaviour>()!;

            controller.DoUpdate(0.016f);

            // 更新の中では、まだ付いていない
            Assert.IsTrue(requester.WasPending);
            Assert.IsNull(requester.GotDuringUpdate);
            // 更新が終わったら付いている
            Assert.IsFalse(controller.IsAddPending<TargetBehaviour>());
            Assert.IsNotNull(controller.Get<TargetBehaviour>());
            Assert.AreEqual(1, requester.Added.Count);
            Assert.AreSame(controller.Get<TargetBehaviour>(), requester.Added[0]);
        }

        [Test]
        public void FixedUpdateの中で頼んでも足す()
        {
            var requester = controller.Add<RequesterBehaviour>()!;

            controller.DoFixedUpdate(0.02f);

            Assert.IsNotNull(controller.Get<TargetBehaviour>());
            Assert.AreEqual(1, requester.Added.Count);
        }

        [Test]
        public void 同じ型を何回頼んでも1つだけ足しonAddedはそれぞれ呼ぶ()
        {
            var requester = controller.Add<RequesterBehaviour>()!;
            requester.RequestCount = 3;

            controller.DoUpdate(0.016f);

            Assert.AreEqual(3, requester.Added.Count);
            Assert.AreSame(requester.Added[0], requester.Added[1]);
            Assert.AreSame(requester.Added[0], requester.Added[2]);
        }

        [Test]
        public void もう付いていれば足さずにonAddedを呼ぶ()
        {
            var target = controller.Add<TargetBehaviour>()!;
            var requester = controller.Add<RequesterBehaviour>()!;

            controller.DoUpdate(0.016f);

            Assert.IsFalse(requester.WasPending);
            Assert.AreSame(target, requester.GotDuringUpdate);
            Assert.AreEqual(1, requester.Added.Count);
            Assert.AreSame(target, requester.Added[0]);
        }

        [Test]
        public void 使い回すと頼んだ追加は捨てる()
        {
            var requester = controller.Add<RestoringRequesterBehaviour>()!;

            controller.DoUpdate(0.016f);

            // 頼んだあと、同じ更新の中で使い回した(Restore)ので、足さない
            Assert.IsNull(controller.Get<TargetBehaviour>());
            Assert.AreEqual(0, requester.Added.Count);
            Assert.IsFalse(controller.IsAddPending<TargetBehaviour>());
        }

        // 更新の中で TargetBehaviour を頼んでから、使い回す(Restore)振る舞い
        class RestoringRequesterBehaviour : AWActorBehaviour<IAWActor>
        {
            public override UpdateFlags UpdateFlags { get; protected set; } = UpdateFlags.Update;

            public readonly List<TargetBehaviour> Added = new();

            public override void OnRestore() { }

            public override void OnUpdate(float deltaTime)
            {
                var controller = Actor.ActorBehaviourController;
                controller.AddBehaviourLater<TargetBehaviour>(Added.Add);
                controller.Restore();
            }
        }
    }
}
