#nullable enable
using NUnit.Framework;
using afl;
using ActorWorkspace.ActorBehaviour;

namespace ActorWorkspace.Tests
{
    // AWViewCullingBehaviour の EditMode テスト
    // MEMO: スタブのアクター(StubAWActor)に付ける。カメラの中にいるかは、テスト用の派生クラスで決める
    public class AWViewCullingBehaviourTests
    {
        class TestViewCullingBehaviour : AWViewCullingBehaviour
        {
            public bool InCameraView;
            protected override bool IsInCameraView() => InCameraView;
        }

        StubAWActor actor = null!;
        TestViewCullingBehaviour behaviour = null!;

        [SetUp]
        public void SetUp()
        {
            actor = new StubAWActor(1, 0);
            behaviour = actor.ActorBehaviourController.Add<TestViewCullingBehaviour>()!;
        }

        [TearDown]
        public void TearDown()
        {
            actor.Dispose();
        }

        [Test]
        public void 自動では更新しない_ほかの振る舞いより先に並ぶ()
        {
            Assert.AreEqual(UpdateFlags.Manual, behaviour.UpdateFlags);
            Assert.Less(behaviour.ElementPriority, 0);
        }

        [Test]
        public void カメラが無いときは表示する()
        {
            // MEMO: EditMode ではカメラ(CameraManager)が無い。カメラの中にいるかの判定を差し替えない、ふつうの振る舞いで確かめる
            Assume.That(CameraManager.IsEmptyInstance, Is.True);
            using var plainActor = new StubAWActor(2, 0);
            var plain = plainActor.ActorBehaviourController.Add<AWViewCullingBehaviour>()!;
            plainActor.IsInView = false;
            Assert.IsTrue(plain.UpdateView());
            Assert.IsTrue(plainActor.IsInView);
        }

        [Test]
        public void カメラの中なら表示_外なら非表示()
        {
            behaviour.InCameraView = true;
            Assert.IsTrue(behaviour.UpdateView());
            Assert.IsTrue(actor.IsInView);

            behaviour.InCameraView = false;
            Assert.IsFalse(behaviour.UpdateView());
            Assert.IsFalse(actor.IsInView);
        }

        [Test]
        public void IsRenderOffScreen_ならカメラの外でも表示に戻す()
        {
            behaviour.InCameraView = false;
            behaviour.UpdateView();
            Assert.IsFalse(actor.IsInView);

            behaviour.IsRenderOffScreen = true;
            Assert.IsTrue(behaviour.UpdateView());
            Assert.IsTrue(actor.IsInView);
        }

        [Test]
        public void KeepInView_は数えて_みなが戻すまで表示を保つ()
        {
            behaviour.InCameraView = false;
            behaviour.UpdateView();
            Assert.IsFalse(actor.IsInView);

            behaviour.KeepInView();
            behaviour.KeepInView();
            Assert.IsTrue(behaviour.UpdateView());
            Assert.IsTrue(actor.IsInView);

            behaviour.ReleaseKeepInView();
            Assert.IsTrue(behaviour.IsKeptInView);
            Assert.IsTrue(behaviour.UpdateView());

            behaviour.ReleaseKeepInView();
            Assert.IsFalse(behaviour.IsKeptInView);
            Assert.IsFalse(behaviour.UpdateView());
            Assert.IsFalse(actor.IsInView);
        }

        [Test]
        public void ReleaseKeepInView_を多く呼んでも0より下がらない()
        {
            behaviour.ReleaseKeepInView();
            behaviour.KeepInView();
            Assert.IsTrue(behaviour.IsKeptInView);
        }

        [Test]
        public void Restore_で頼みは0に戻り_IsRenderOffScreen_は残る()
        {
            behaviour.IsRenderOffScreen = true;
            behaviour.KeepInView();
            behaviour.Restore();

            Assert.IsFalse(behaviour.IsKeptInView);
            Assert.IsTrue(behaviour.IsRenderOffScreen);
        }
    }
}
#nullable restore
