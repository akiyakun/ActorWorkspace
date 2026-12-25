#nullable enable
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using afl;

namespace ActorWorkspace.ArcaneLedger.Tests
{
    // ALHitPosition(当たった位置の計算)の EditMode テスト
    [TestFixture]
    public class ALHitPositionTests
    {
        static readonly Vector3 Fallback = new(100.0f, 100.0f, 0.0f);

        static Bounds Box(float x, float y, float width, float height) => new(new Vector3(x, y, 0.0f), new Vector3(width, height, 0.0f));

        static void AssertPosition(Vector3 actual, float x, float y)
        {
            Assert.That(actual.x, Is.EqualTo(x).Within(0.0001f));
            Assert.That(actual.y, Is.EqualTo(y).Within(0.0001f));
        }

        [Test]
        public void 重なるところの真ん中になる()
        {
            // 攻撃は x 0〜4・y 0〜2、HurtBox は x 3〜5・y -1〜1
            var position = ALHitPosition.Calc(Box(2.0f, 1.0f, 4.0f, 2.0f), new List<Bounds>() { Box(4.0f, 0.0f, 2.0f, 2.0f) }, Fallback);

            AssertPosition(position, 3.5f, 0.5f);
        }

        [Test]
        public void HurtBoxが複数なら重なりがいちばん大きいものを使う()
        {
            // 攻撃は x 0〜4・y 0〜2。1 つ目は重ならない、2 つ目は幅 0.5、3 つ目は幅 1 だけ重なる
            var hurtBoxes = new List<Bounds>() { Box(20.0f, 1.0f, 2.0f, 2.0f), Box(-0.5f, 1.0f, 2.0f, 2.0f), Box(4.0f, 1.0f, 2.0f, 2.0f) };

            AssertPosition(ALHitPosition.Calc(Box(2.0f, 1.0f, 4.0f, 2.0f), hurtBoxes, Fallback), 3.5f, 1.0f);
        }

        [Test]
        public void 重ならなければHurtBoxの中心になる()
        {
            var hurtBoxes = new List<Bounds>() { Box(10.0f, 3.0f, 2.0f, 2.0f) };

            AssertPosition(ALHitPosition.Calc(Box(0.0f, 0.0f, 1.0f, 1.0f), hurtBoxes, Fallback), 10.0f, 3.0f);
            // 攻撃の範囲が分からないときも同じ
            AssertPosition(ALHitPosition.Calc(null, hurtBoxes, Fallback), 10.0f, 3.0f);
        }

        [Test]
        public void HurtBoxが無ければ攻撃の中心で攻撃も無ければ代わりの位置になる()
        {
            var hurtBoxes = new List<Bounds>();

            AssertPosition(ALHitPosition.Calc(Box(2.0f, 1.0f, 4.0f, 2.0f), hurtBoxes, Fallback), 2.0f, 1.0f);
            AssertPosition(ALHitPosition.Calc(null, hurtBoxes, Fallback), Fallback.x, Fallback.y);
        }

        // 位置を持つ通知(弾の粒)は計算した位置で上書きしない
        [TestCase(CollisionEventType.ShurikenAtPosition, true)]
        [TestCase(CollisionEventType.Shuriken, false)]
        [TestCase(CollisionEventType.Trigger2DEnter, false)]
        [TestCase(CollisionEventType.Trigger2DStay, false)]
        [TestCase(CollisionEventType.Collision2DEnter, false)]
        public void 位置を持つ通知は弾の粒だけ(CollisionEventType eventType, bool expected)
        {
            Assert.That(ALHitPosition.HasPosition(eventType), Is.EqualTo(expected));
        }
    }
}
#nullable restore
