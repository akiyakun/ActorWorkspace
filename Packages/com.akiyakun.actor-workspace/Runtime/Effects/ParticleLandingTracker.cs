#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace ActorWorkspace
{
    // 着いた粒から 1 回だけアクターを出すための記録(EMSpawnActorOnCollision)
    // MEMO: OnParticleCollision はどの粒が着いたかを教えないので、着いた位置の近く(当たりの半径 + margin)でいちばん近い粒(randomSeed)を、その粒とみなす
    //       粒が見つからないまま跳ねる(当たりの半径を計り違えるなど)と、跳ねるたびに出てしまう。
    //       着いた粒が消えて、近くを別の粒が飛んでいると、その粒を選ぶことがある(選んだ粒が後で着いても出ない。当たったら消える粒は、呼ぶ側が探さないようにする)
    //       着いた時に消える粒(Collision の Lifetime Loss が 1 など)は、もう粒の中にいないので見つからない。消えた粒はもう着かないので出してよいが、
    //       同じフレームに 2 つの地形に当たって 2 回来ることがあるので、同じフレームの近い位置(margin 以内)のものは 1 回にする
    //       (同じフレームに、消える粒が 2 つ近い位置に着いたときも 1 回になる)
    public sealed class ParticleLandingTracker
    {
        readonly HashSet<uint> spawnedSeeds = new();
        readonly HashSet<uint> aliveSeeds = new();
        readonly List<Vector3> lostLandings = new();
        int lostLandingsFrame = -1;

        // 出した粒の記録があるか
        public bool HasSpawnedSeeds => spawnedSeeds.Count > 0;

        public void Clear()
        {
            spawnedSeeds.Clear();
            aliveSeeds.Clear();
            lostLandings.Clear();
            lostLandingsFrame = -1;
        }

        // 今いる粒(particles の先頭から particleCount 個)のほかの記録を消す
        public void RetainAlive(ParticleSystem.Particle[] particles, int particleCount)
        {
            if (spawnedSeeds.Count == 0) return;
            aliveSeeds.Clear();
            for (int i = 0; i < particleCount; i++) aliveSeeds.Add(particles[i].randomSeed);
            spawnedSeeds.IntersectWith(aliveSeeds);
        }

        // 着いた粒(seed。見つからなければ null)の、着いた位置 point で出してよいか。よければ記録して true
        public bool TryRegister(uint? seed, Vector3 point, int frame, float margin)
        {
            if (seed is uint value) return spawnedSeeds.Add(value);

            if (lostLandingsFrame != frame)
            {
                lostLandings.Clear();
                lostLandingsFrame = frame;
            }
            float sqrMargin = margin * margin;
            foreach (var landing in lostLandings)
            {
                if ((landing - point).sqrMagnitude <= sqrMargin) return false;
            }
            lostLandings.Add(point);
            return true;
        }

        // 着いた位置(point。ワールド)にいちばん近い粒の randomSeed。粒の当たりの半径(大きさの半分 × radiusScale) + margin より遠ければ null
        // particlesToWorld: 粒の位置(Simulation Space の座標)をワールドにする行列。shuriken: 粒の今の大きさを計るため(null なら粒の Start Size)
        // MEMO: 大きさが軸ごとに違う(3D Start Size など)ときは、いちばん大きい軸で計る
        public static uint? FindNearestParticleSeed(Vector3 point, ParticleSystem.Particle[] particles, int particleCount, Matrix4x4 particlesToWorld,
            ParticleSystem? shuriken, float radiusScale, float margin)
        {
            uint? nearest = null;
            float nearestSqrDistance = float.MaxValue;
            for (int i = 0; i < particleCount; i++)
            {
                var particle = particles[i];
                var position = particlesToWorld.MultiplyPoint3x4(particle.position);
                float sqrDistance = (position - point).sqrMagnitude;
                var size3D = shuriken != null ? particle.GetCurrentSize3D(shuriken) : particle.startSize3D;
                float size = Mathf.Max(size3D.x, Mathf.Max(size3D.y, size3D.z));
                float limit = size * 0.5f * radiusScale + margin;
                if (sqrDistance > limit * limit || sqrDistance >= nearestSqrDistance) continue;

                nearest = particle.randomSeed;
                nearestSqrDistance = sqrDistance;
            }
            return nearest;
        }
    }
}
#nullable restore
