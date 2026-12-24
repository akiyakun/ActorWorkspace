#nullable enable
using System.Collections.Generic;
using UnityEngine;
using afl;
using afl.Service.Effects;
using afl.Service.Effects.Shuriken;

namespace ActorWorkspace
{
    // 弾の粒が地形などに着いたところに、アクターを出す(投げた袋から敵が出るなど)。弾の ParticleSystem に付ける
    // MEMO: 粒の Collision モジュールで当たったとき(OnParticleCollision)だけ動く。毎フレームは何もしない
    //       Collision モジュールは、Type を World、地形のレイヤーに当たるようにし、Send Collision Messages をオンにする
    // MEMO: 撃ったアクターは EffectOption.UserData(IAWActor)で渡す。出すのは撃ったアクターの IAWEffectActorSpawner(プロジェクト側)
    //       再生の前(OnPrepareToPlay)に頼み(IAWEffectActorSpawnRequest)を作って持つ。着く前に撃ったアクターが倒れたり、プールで使い回されたりしても、撃った時の頼みで出す
    // MEMO: 撃ったアクターが無いとき(Prefab モードのプレビューなど)は出さない
    // MEMO: 1 つの粒からは 1 回だけ出す(跳ねてもう一度着いても出さない)。粒は randomSeed で見分ける(ParticleLandingTracker)
    //       Auto Random Seed をオフにして、前の粒が残っているうちに Play() し直すと、同じ randomSeed の粒が出て見分けられない(後の粒からは出ない)
    // MEMO: EMWrapAround の対象にはしない(EMWrapAround は、スクリプトが付いた ParticleSystem を対象にしない)
    // MEMO: 同じ粒に EMHitBoxDetector を付けるときは、Terrain Layers を空にする(EMHitBoxDetector が地形に当たった粒を先に消すと、ここに当たりが来ないおそれがある。Unity では確かめていない)
    //
    // See also: Documentation~/Effects/EMSpawnActorOnCollision.md
    public class EMSpawnActorOnCollision : ShurikenModifierComponent
    {
        public override UpdateFlags UpdateFlags => UpdateFlags.Manual;

        [Header("粒が地形に着いたところにアクターを出す", order = 0)]
        [Header("Collision モジュールをオンにして Send Collision Messages もオンにする", order = 1)]
        [Tooltip("出すアクターの Id(マスタの Id)")]
        [SerializeField] int actorId;

        [Tooltip("出すアクターの種類の番号(プロジェクトのアクターの種類。IAWActor.ActorCategory と同じ)")]
        [SerializeField] int actorCategory;

        [Tooltip("1 つの粒が着いたときに出す数(同じ位置に出る)")]
        [Min(1)][SerializeField] int count = 1;

        [Tooltip("着いた面の上向きの度合い(面の向きの Y)がこれ以上のときだけ出す。0.5 で傾き 60 度までの床。-1 なら壁・天井に着いても出す")]
        [Range(-1.0f, 1.0f)][SerializeField] float minSurfaceNormalY = 0.5f;

        // 出すアクターの Id・種類・数(先読みなど、外から見るため)
        public int ActorId => actorId;
        public int ActorCategory => actorCategory;
        public int Count => count;

        // 着いた位置と粒の位置の差が、粒の当たりの半径 + これ + 1 フレームに進む距離より大きければ、別の粒とみなす
        // MEMO: 1 フレームの中で何回か当たる(床を滑る・跳ねる)ので、着いた位置は、フレームの終わりの粒の位置から 1 フレームに進む距離まで離れる
        //       (2026-12-24 に Play で確かめた。1 フレームに進む距離を足さないと、フレームが重いときに見つからず、滑るあいだずっと出た)
        const float ParticleMatchMargin = 0.15f;

        readonly List<ParticleCollisionEvent> collisionEvents = new();
        ParticleSystem.Particle[] particles = System.Array.Empty<ParticleSystem.Particle>();
        readonly ParticleLandingTracker tracker = new();

        // 再生の前(撃った時)に作った頼み。null なら出さない
        // MEMO: 1 回の再生(プールから借りてから返すまで)で、同じ撃ったアクター(UserData)からは 1 回だけ作る(hasPrepared)。
        //       EMPlayTrigger などで Play() し直したときに、撃ったアクターが倒れて別のアクターとして出し直されていると、別のアクターの文脈になってしまうため
        bool hasPrepared;
        object? preparedUserData;
        IAWEffectActorSpawnRequest? request;

        protected override bool OnSetup()
        {
#if UNITY_EDITOR
            if (IsPlayMode)
            {
                var collision = Shuriken.collision;
                if (collision.enabled == false || collision.sendCollisionMessages == false)
                {
                    Debug.LogWarning($"EMSpawnActorOnCollision: ParticleSystem の Collision モジュールか、その Send Collision Messages がオフです。粒が着いてもアクターが出ません\n\"{gameObject.GetHierarchyPath()}\"");
                }
            }
#endif
            return true;
        }

        protected override void OnRestore()
        {
            hasPrepared = false;
            preparedUserData = null;
            request = null;
            tracker.Clear();
        }

        public override void OnPrepareToPlay()
        {
            if (IsPlayMode == false) return;

            // MEMO: 同じ再生の中で Play() し直したときは、もう粒がいないもの(前の粒)の記録を消す(Auto Random Seed がオフだと、同じ randomSeed の粒が出るため)
            if (tracker.HasSpawnedSeeds)
            {
                int particleCount = GetParticles();
                tracker.RetainAlive(particles, particleCount);
            }

            var userData = Effect.Option.UserData;
            if (hasPrepared && ReferenceEquals(preparedUserData, userData)) return;
            hasPrepared = true;
            preparedUserData = userData;
            request = null;

            if (userData is not IAWActor actor)
            {
                Debug.LogWarning($"EMSpawnActorOnCollision: 撃ったアクターが分からないので、アクターを出しません(EffectOption.UserData={userData})\n\"{gameObject.GetHierarchyPath()}\"");
                return;
            }
            var spawner = actor.ActorBehaviourController.Get<IAWEffectActorSpawner>();
            if (spawner == null)
            {
                Debug.LogWarning($"EMSpawnActorOnCollision: 撃ったアクターに IAWEffectActorSpawner が無いので、アクターを出しません(actor={actor.GameObject.name})\n\"{gameObject.GetHierarchyPath()}\"");
                return;
            }
            // MEMO: 出せない(Id がマスタに無いなど)ときの警告は、spawner が出す
            request = spawner.PrepareEffectActorSpawn(actorId, actorCategory);
        }

        protected override void Evaluate(float deltaTime)
        {
        }

        void OnParticleCollision(GameObject other)
        {
            if (request == null || IsSetup == false) return;

            int eventCount = Shuriken.GetCollisionEvents(other, collisionEvents);
            if (eventCount == 0) return;

            // 着いた粒を探すため、今の粒を取る
            int particleCount = GetParticles();
            var particlesToWorld = GetParticlesToWorld(Shuriken);
            // MEMO: 粒の大きさは Simulation Space の大きさなので、ワールドの大きさにするため行列の拡大縮小も掛ける
            var worldScale = particlesToWorld.lossyScale;
            var collision = Shuriken.collision;
            float radiusScale = collision.radiusScale * Mathf.Max(Mathf.Abs(worldScale.x), Mathf.Max(Mathf.Abs(worldScale.y), Mathf.Abs(worldScale.z)));
            // MEMO: 当たったら消える粒(Lifetime Loss が 1 以上)は、当たった時にもう粒の中にいないので探さない。探すと、近くを飛ぶ別の粒をその粒とみなして、その粒が着いたときに出なくなる
            bool isKilledOnCollision = collision.lifetimeLoss.mode == ParticleSystemCurveMode.Constant && collision.lifetimeLoss.constant >= 1.0f;
            int frame = Time.frameCount;
            // MEMO: 粒が 1 フレームに進む時間は、Simulation Speed と Use Unscaled Time で変わる
            //       (Maximum Particle Timestep を超えるフレームも、分けて進めるだけで、1 フレームに進む時間は同じ)
            var main = Shuriken.main;
            float simulationDeltaTime = (main.useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime) * main.simulationSpeed;

            for (int i = 0; i < eventCount; i++)
            {
                var collisionEvent = collisionEvents[i];
                if (collisionEvent.normal.y < minSurfaceNormalY) continue;

                var point = collisionEvent.intersection;
                float margin = ParticleMatchMargin + collisionEvent.velocity.magnitude * simulationDeltaTime;
                uint? seed = isKilledOnCollision ? null : ParticleLandingTracker.FindNearestParticleSeed(point, particles, particleCount, particlesToWorld, Shuriken, radiusScale, margin);
                if (tracker.TryRegister(seed, point, frame, margin) == false) continue;

                for (int k = 0; k < count; k++) request.Spawn(point);
            }
        }

        // 今の粒を particles に取り、数を返す
        int GetParticles()
        {
            int particleCount = Shuriken.particleCount;
            // MEMO: 粒が増えるたびに作り直さないように、Max Particles まで入る大きさで作る
            if (particles.Length < particleCount) particles = new ParticleSystem.Particle[Mathf.Max(particleCount, Shuriken.main.maxParticles)];
            return Shuriken.GetParticles(particles, particleCount);
        }

        // 粒の位置(Simulation Space の座標)をワールドの座標にする行列
        // MEMO: Local のときの拡大縮小は Scaling Mode で変わる(Hierarchy は親も含めた拡大縮小、Local は自分の拡大縮小だけ、Shape は掛けない)
        static Matrix4x4 GetParticlesToWorld(ParticleSystem shuriken)
        {
            var main = shuriken.main;
            switch (main.simulationSpace)
            {
                case ParticleSystemSimulationSpace.Local:
                    var transform = shuriken.transform;
                    return main.scalingMode switch
                    {
                        ParticleSystemScalingMode.Hierarchy => transform.localToWorldMatrix,
                        ParticleSystemScalingMode.Local => Matrix4x4.TRS(transform.position, transform.rotation, transform.localScale),
                        _ => Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one),
                    };
                case ParticleSystemSimulationSpace.Custom:
                    return main.customSimulationSpace != null ? main.customSimulationSpace.localToWorldMatrix : Matrix4x4.identity;
                default:
                    return Matrix4x4.identity;
            }
        }
    }
}
#nullable restore
