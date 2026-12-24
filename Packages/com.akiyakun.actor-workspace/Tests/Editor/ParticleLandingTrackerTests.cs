#nullable enable
using NUnit.Framework;
using UnityEngine;

namespace ActorWorkspace.ArcaneLedger.Tests
{
    // 弾の粒が着いたところにアクターを出す EffectModifier(EMSpawnActorOnCollision)の、1 つの粒から 1 回だけ出す記録(ParticleLandingTracker)のテスト
    [TestFixture]
    public class ParticleLandingTrackerTests
    {
        const float Margin = 0.1f;

        static ParticleSystem.Particle CreateParticle(Vector3 position, uint seed, float size = 0.2f)
        {
            return new ParticleSystem.Particle
            {
                position = position,
                randomSeed = seed,
                startSize = size,
                remainingLifetime = 1.0f,
                startLifetime = 1.0f,
            };
        }

        [Test]
        public void 同じ粒は2回目から出さない()
        {
            var tracker = new ParticleLandingTracker();

            Assert.That(tracker.TryRegister(10u, Vector3.zero, frame: 1, Margin), Is.True);
            // 跳ねて別の位置にもう一度着いた
            Assert.That(tracker.TryRegister(10u, new Vector3(3.0f, 0.0f, 0.0f), frame: 20, Margin), Is.False);
        }

        [Test]
        public void 別の粒はそれぞれ出す()
        {
            var tracker = new ParticleLandingTracker();

            Assert.That(tracker.TryRegister(10u, Vector3.zero, frame: 1, Margin), Is.True);
            Assert.That(tracker.TryRegister(11u, Vector3.zero, frame: 1, Margin), Is.True);
        }

        [Test]
        public void 消えた粒は同じフレームの近い位置なら1回にする()
        {
            var tracker = new ParticleLandingTracker();

            Assert.That(tracker.TryRegister(null, Vector3.zero, frame: 1, Margin), Is.True);
            // 同じフレームに、ほかの地形にも当たった
            Assert.That(tracker.TryRegister(null, new Vector3(0.05f, 0.0f, 0.0f), frame: 1, Margin), Is.False);
            // 同じフレームでも離れていれば、別の粒
            Assert.That(tracker.TryRegister(null, new Vector3(1.0f, 0.0f, 0.0f), frame: 1, Margin), Is.True);
            // 次のフレームなら、同じ位置でも別の粒
            Assert.That(tracker.TryRegister(null, Vector3.zero, frame: 2, Margin), Is.True);
        }

        [Test]
        public void Clearのあとは同じ粒でも出す()
        {
            var tracker = new ParticleLandingTracker();
            tracker.TryRegister(10u, Vector3.zero, frame: 1, Margin);

            tracker.Clear();

            Assert.That(tracker.TryRegister(10u, Vector3.zero, frame: 1, Margin), Is.True);
        }

        [Test]
        public void RetainAliveでもういない粒の記録を消す()
        {
            var tracker = new ParticleLandingTracker();
            tracker.TryRegister(10u, Vector3.zero, frame: 1, Margin);
            tracker.TryRegister(11u, Vector3.zero, frame: 1, Margin);

            // Play() し直した。11 はまだ跳ねている、10 は消えた
            var particles = new[] { CreateParticle(Vector3.zero, 11u) };
            tracker.RetainAlive(particles, particles.Length);

            // Auto Random Seed がオフで、消えた粒と同じ randomSeed の粒がまた出た
            Assert.That(tracker.TryRegister(10u, Vector3.zero, frame: 30, Margin), Is.True);
            Assert.That(tracker.TryRegister(11u, Vector3.zero, frame: 30, Margin), Is.False);
        }

        [Test]
        public void 軸ごとの大きさが違う粒はいちばん大きい軸で計る()
        {
            var particle = CreateParticle(new Vector3(0.0f, 0.5f, 0.0f), 1u);
            particle.startSize3D = new Vector3(0.2f, 0.8f, 0.2f);
            var particles = new[] { particle };

            // 半径 0.4 + margin 0.1 = 0.5 以内
            var seed = ParticleLandingTracker.FindNearestParticleSeed(Vector3.zero, particles, particles.Length, Matrix4x4.identity, null, radiusScale: 1.0f, Margin);

            Assert.That(seed, Is.EqualTo(1u));
        }

        [Test]
        public void 着いた位置にいちばん近い粒を選ぶ()
        {
            var particles = new[]
            {
                CreateParticle(new Vector3(0.0f, 0.15f, 0.0f), 1u),
                CreateParticle(new Vector3(0.0f, 0.05f, 0.0f), 2u),
                CreateParticle(new Vector3(5.0f, 0.0f, 0.0f), 3u),
            };

            var seed = ParticleLandingTracker.FindNearestParticleSeed(Vector3.zero, particles, particles.Length, Matrix4x4.identity, null, radiusScale: 1.0f, Margin);

            Assert.That(seed, Is.EqualTo(2u));
        }

        [Test]
        public void 粒の半径とmarginより遠い粒は選ばない()
        {
            // 半径 0.1 + margin 0.1 = 0.2 より遠い
            var particles = new[] { CreateParticle(new Vector3(0.0f, 0.3f, 0.0f), 1u) };

            var seed = ParticleLandingTracker.FindNearestParticleSeed(Vector3.zero, particles, particles.Length, Matrix4x4.identity, null, radiusScale: 1.0f, Margin);

            Assert.That(seed, Is.Null);
        }

        [Test]
        public void 数より後ろの粒は見ない()
        {
            var particles = new[]
            {
                CreateParticle(new Vector3(5.0f, 0.0f, 0.0f), 1u),
                CreateParticle(Vector3.zero, 2u),
            };

            var seed = ParticleLandingTracker.FindNearestParticleSeed(Vector3.zero, particles, particleCount: 1, Matrix4x4.identity, null, radiusScale: 1.0f, Margin);

            Assert.That(seed, Is.Null);
        }

        [Test]
        public void Simulation_Spaceの座標をワールドにして比べる()
        {
            // Local の粒(親が (10, 0, 0) にいる)
            var particles = new[] { CreateParticle(Vector3.zero, 1u) };
            var particlesToWorld = Matrix4x4.Translate(new Vector3(10.0f, 0.0f, 0.0f));

            Assert.That(ParticleLandingTracker.FindNearestParticleSeed(new Vector3(10.0f, 0.0f, 0.0f), particles, 1, particlesToWorld, null, 1.0f, Margin), Is.EqualTo(1u));
            Assert.That(ParticleLandingTracker.FindNearestParticleSeed(Vector3.zero, particles, 1, particlesToWorld, null, 1.0f, Margin), Is.Null);
        }
    }
}
#nullable restore
