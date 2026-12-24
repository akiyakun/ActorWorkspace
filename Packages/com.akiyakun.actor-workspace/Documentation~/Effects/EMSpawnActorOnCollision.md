# 弾が着いたところにアクターを出す（EMSpawnActorOnCollision）

アクターが撃った弾（エフェクトの粒）が地形に着いたところに、アクターを出す EffectModifier です。投げた袋が床に落ちたところから敵が出る、などに使います。

- コード：`Runtime/Effects/EMSpawnActorOnCollision.cs`、`IAWEffectActorSpawner.cs`、`ParticleLandingTracker.cs`
- テスト：`Tests/Editor/ParticleLandingTrackerTests.cs`

## 使い方

1. 弾の ParticleSystem に `EMSpawnActorOnCollision` を付け、出すアクターの Id・種類の番号・数を入れる
2. 同じ ParticleSystem の Collision モジュールをオンにし、Type を World（2D のゲームなら Mode を 2D）、Collides With を地形のレイヤーにして、Send Collision Messages をオンにする（オフなら、Editor の Play 中に、エフェクトをプールに作ったときに警告を出す）
3. 撃ったあとに撃ったアクターが動いても弾がついていかないように、エフェクトの `Detach From Parent` もオンにする
4. エフェクトを再生するときに、撃ったアクター（`IAWActor`）を `EffectOption.UserData` に入れる
5. プロジェクト側で、撃つアクターの ActorBehaviour に `IAWEffectActorSpawner` を実装する（下の「プロジェクト側の口」）

| Inspector の項目 | 内容 |
| --- | --- |
| Actor Id | 出すアクターの Id（マスタの Id） |
| Actor Category | 出すアクターの種類の番号（`IAWActor.ActorCategory` と同じ） |
| Count | 1 つの粒が着いたときに出す数（同じ位置に出る） |
| Min Surface Normal Y | 着いた面の向き（法線の Y）がこれ以上のときだけ出す。既定 0.5（傾き 60 度までの床）。-1 なら壁・天井に着いても出す |

出すアクターの Id・種類・数は `ActorId`・`ActorCategory`・`Count` で外から読めます（先読みなどのため。読み込みはしません）。

## しくみ

- 粒が当たったとき（`OnParticleCollision` → `GetCollisionEvents` の着いた位置）だけ動きます。毎フレームは何もしません（`UpdateFlags.Manual`）
- 再生の前（`OnPrepareToPlay`）に、撃ったアクターの `IAWEffectActorSpawner` から、出す頼み（`IAWEffectActorSpawnRequest`）を受け取って持ちます。着く前に撃ったアクターが倒れたり、プールで使い回されたりしても、撃った時の頼みで出します
  - 1 回の再生（プールから借りてから返すまで）で、同じ撃ったアクターからは 1 回だけ受け取ります（`EMPlayTrigger` などで `Play()` し直しても受け取り直さない）
- 撃ったアクターが無いとき（Prefab モードのプレビューなど）は出しません。Play 中に撃ったアクターが分からない・`IAWEffectActorSpawner` が無いときは警告を出します
- 着いた面の向きが Min Surface Normal Y より小さいとき（壁・天井）は出しません。跳ねて床に着いたときに出ます
  - Collision の Lifetime Loss を 1（当たったら消える）にすると、壁に当たった粒はそこで消えて、アクターは出ません。床まで届かせたいときは、Lifetime Loss を 1 より小さくして跳ねさせます
- 同じ粒に `EMHitBoxDetector` を付けるときは、`EMHitBoxDetector` の Terrain Layers を空にします（地形に当たった粒を `EMHitBoxDetector` が先に消すと、Collision モジュールの当たりが来ないおそれがある。Unity では確かめていない）

### 1 つの粒から 1 回だけ出す

`OnParticleCollision` はどの粒が着いたかを教えないので、`ParticleLandingTracker` が、着いた位置の近くでいちばん近い粒を、その粒とみなします（粒は `randomSeed` で見分ける）。

- 近いとみなす距離は、粒の当たりの半径（大きさのいちばん大きい軸の半分 × Radius Scale）+ 0.15 + 1 フレームに進む距離（Simulation Speed・Use Unscaled Time に合わせる）です。1 フレームの中で何回か当たる（床を滑る・跳ねる）ので、着いた位置は、フレームの終わりの粒の位置から 1 フレームに進む距離まで離れます
- 粒の位置は Simulation Space をワールドに直して比べます（Local のときは Scaling Mode に合わせて拡大縮小を掛ける）
- 当たったら消える粒（Lifetime Loss が定数で 1 以上）は、当たった時にもう粒の中にいないので、探しません。消えた粒はもう着かないので出しますが、同じフレームに 2 つの地形に当たったときは、近い位置のものを 1 回にします（同じフレームに、消える粒が 2 つ近い位置に着いたときも 1 回になる）
- 粒の当たりの半径には、Simulation Space の行列の拡大縮小（いちばん大きい軸）も掛けます
- 気をつけること
  - Auto Random Seed をオフにして、前の粒が残っているうちに同じエフェクトを再生し直すと、同じ `randomSeed` の粒が出て見分けられません（後の粒からは出ない）。前の粒がいなくなっていれば、記録を消すので出ます
  - 粒が見つからないまま跳ねる（当たりの半径を計り違えるなど）と、跳ねるたびに出ます
  - Lifetime Loss が 1 より小さくても、カーブなどで当たった時に消える設定にして、着いた粒が消えたときに近くを別の粒が飛んでいると、その粒を着いた粒とみなします。その粒が後で着いても出ません
- `EMWrapAround` の対象にはなりません（`EMWrapAround` は、スクリプトの付いた ParticleSystem を対象にしない）

## プロジェクト側の口

アクターをどう出すか（プールの読み込み、出したアクターに引き継ぐもの）はプロジェクトで違うので、ActorWorkspace では出さず、撃ったアクターの ActorBehaviour に頼みます。

```csharp
public interface IAWEffectActorSpawner : IAWActorBehaviour
{
    // 撃った時(エフェクトの再生の前)に呼ぶ。出すときに要るものを写した頼みを返す。出せないなら null
    IAWEffectActorSpawnRequest? PrepareEffectActorSpawn(int actorId, int actorCategory);
}

public interface IAWEffectActorSpawnRequest
{
    // position(ワールド。粒が着いた位置)にアクターを 1 体出す
    void Spawn(Vector3 position);
}
```

- `IAWEffectActorSpawner` は `ActorBehaviourController.Get` で最初に見つかったものに頼みます（アクターに 1 つだけの前提）
- 頼みは、撃ったアクターを見ないで出せるようにします（撃った時の文脈・向きなどを写して持つ）。粒が着くのは、撃ったアクターが倒れたあとのことがあるためです
- 出せない（Id がマスタに無いなど）ときは null を返し、警告はプロジェクト側で出します
