#nullable enable
using UnityEngine;

namespace ActorWorkspace
{
    // エフェクトの粒が着いたところにアクターを出す口(EMSpawnActorOnCollision)。撃ったアクターの ActorBehaviour が実装する(プロジェクト側)
    // MEMO: アクターをどう出すか(プールの読み込み、出したアクターに引き継ぐもの)はプロジェクトで違うので、ActorWorkspace では出さずに、この口から頼む
    // MEMO: ActorBehaviourController.Get で最初に見つかったものに頼む(アクターに 1 つだけの前提)
    public interface IAWEffectActorSpawner : IAWActorBehaviour
    {
        // 撃った時(エフェクトの再生の前)に呼ぶ。出すときに要るもの(撃ったアクターの今の文脈・向きなど)を写した頼みを返す。出せないなら null
        // actorCategory: プロジェクトのアクターの種類の番号(IAWActor.ActorCategory と同じ)
        public IAWEffectActorSpawnRequest? PrepareEffectActorSpawn(int actorId, int actorCategory);
    }

    // 撃った時に写したもので、アクターを出す頼み
    // MEMO: 粒が着くまでに撃ったアクターが倒れたり、プールで使い回されたりしても出せるように、撃ったアクターを見ないで出す
    public interface IAWEffectActorSpawnRequest
    {
        // position(ワールド。粒が着いた位置)にアクターを 1 体出す
        public void Spawn(Vector3 position);
    }
}
#nullable restore
