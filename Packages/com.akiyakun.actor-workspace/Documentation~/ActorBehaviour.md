[TOC]

# ActorBehaviour

ActorBehaviourフォルダーにはライブラリ側で用意されたActorBehaviour実装クラスが入っています。

名前の衝突を避けるためにクラス名にプレフィックスとして`AW`を使用しています。

## AWActorBehaviourController（振る舞いを足す）

アクターの振る舞いは `ActorBehaviourController.Add<T>()` で足します。

* 振る舞いの更新の中（ほかの振る舞いの `OnUpdate` など）では `Add<T>()` は使えない（`UpdateElementManager` がアサートを出す）。`AddBehaviourLater<T>(onAdded)` を使う（2026-12-15 追加）
  * 更新の外ならすぐ足し、更新の中なら今の更新（`DoUpdate` / `DoLateUpdate` / `DoFixedUpdate`）が終わったところで足して `onAdded` を呼ぶ。もう付いていれば足さずに `onAdded` を呼ぶ
  * 足すまでは `Get<T>()` は null（`IsAddPending<T>()` で分かる）。同じ型を何回頼んでも 1 つだけ足す
  * 頼んだ追加は、使い回す（`Restore`）・破棄する（`Dispose`）ときに捨てる

## AWBulletBehaviour

戦闘に関する基本的な振る舞いを提供します。

## IBattleTargetSelector

戦闘のターゲットを選択するインターフェース

EnemyTargetSelector や PlayerTargetSelector を実装するイメージ

## AWInteractEventPublisherBehaviour

汎用的なインタラクトイベント発行をする振る舞いを提供します。

## AWAudioEventBehaviour

モーションの `Audio` イベントで SE を鳴らします（2026-11-07 追加）。

* `AWCoreAnimationEventBehaviour` が、モーションの `Audio` イベント（Int 値が SE マスタの Id）を `AWCoreActorEvents.Audio` に流し、これが受けて鳴らす
* 鳴らすのは afl の `SEContext`（`afl.GameAudio`）。アクターの位置を渡すので、画面の外なら鳴らさず、画面の左右の位置でパンする。`SEContext` は初めて鳴らすときに `UniversalContextManager` から取る（登録しておく）
* SE マスタの `StopOnMotionInterrupt` が 1 の SE は、鳴らしたモーションを覚えておき（afl の `SEMotionInterruptTracker`）、別のモーションが始まったときと、アクターが消えたとき（`AWCoreActorEvents.Despawn`・`StopMotionSE`・Behaviour の破棄・使い回し）にまだ鳴っていれば止める
* アクターのマネージャーの `Despawn()` は Behaviour に知らせないので、直接 Despawn するコードは先に `AWCoreActorEvents.StopMotionSE` を発行する
* 鳴らし方を変えたいときは、派生クラスで `OnAudio(int id)` を override する
* BGM・SE の仕組みは afl の `docs~/Services/Audio/_Index_Audio.md` の「BGM・SE のマスタと再生」

## AWViewCullingBehaviour

カメラの外にいるアクターを非表示にします（`IAWActor.IsInView` を false にする。`AWActorBase` では `ActorDisplay` の GameObject を非アクティブにする）（2026-12-12 追加）。

* 操作は `IAWViewCulling` から行う
* 次のどれかなら表示し（非表示になっていても表示に戻す）、それ以外は非表示にする。カメラ（afl の `CameraManager.MainCamera`）が無いときは表示する
  * カメラの範囲から `Margin` の中にいる
  * `IsRenderOffScreen` が true（アクターの決まった性質。出したときに設定する。`Restore` では戻さない）
  * `KeepInView()` で頼まれている（一時的な頼み。`ReleaseKeepInView()` と対で呼ぶ。数えているので、別々のところから頼んでも、みなが戻すまで表示を保つ。`Restore` で 0 に戻る）
* 自動では更新しない（`UpdateFlags.Manual`。`ElementPriority` は -1000）。アクターの `DoUpdate` の最初で `UpdateView()` を呼び、false ならアクターの更新（振る舞いの更新を含む）をとばす使い方をする
  * ふつうの振る舞いとして更新すると、非表示の間にアクターの更新をとばしたとき、これも呼ばれなくなって表示に戻れないため。アクターの仕組みとして持たせるかは、あとで決める
* カメラの判定を変えたいときは、派生クラスで `IsInCameraView()` を override する

## AWDefaultActorMotionStateBehaviour とトリガーの要求（IAWAnimationParameter.RequestTrigger）

1 回だけ出す動き（ジャンプ・攻撃など）のトリガーを、Animator が使うまで 1 つだけ覚えておけます（判断は `AWTriggerRequest`。EditMode テスト `AWTriggerRequestTests`）。

* `AWDefaultActorMotionStateBehaviour.ResetAnimationParams`（ステートに入ったときなどにトリガーを全部消す）は、遷移中に立てたトリガーが false にならずに残り、あとで思わぬ遷移を起こすのを防ぐためのもの。ただ、Animator は遷移の途中でトリガーを見ないので、その間に別のステートに入ると、引いたトリガーが受け取られる前に消える。覚えておくのは、そのため
* `RequestTrigger(nameHash)`: 前の要求を終えて（そのトリガーを消す）、トリガーを立てて覚える。後から要求したものが勝つ
* `ResetTriggersExceptRequest()`: ① 覚えたトリガーが false なら（Animator が使った）要求を終える → ② 全部消す → ③ 要求が残っていれば立て直す。`ResetAnimationParams` はこれを呼ぶ。要求が無ければ全部消すだけ
* `AllResetTrigger()`: 覚えている要求ごと全部消す（全部消したい所。AI のノード・デバッグ画面のモーション切り替えなど）
* `UpdateTriggerRequest(deltaTime)`: Animator が使った・0.1 秒（`AWTriggerRequest.Timeout`）たったら要求を終えて、トリガーを消す。`SpineAnimationControllerBase.DoUpdate`・`StubAWAnimationController.DoUpdate` が毎フレーム呼ぶ（アクターの Update の中なので、Animator の更新より前）。1 回の更新で数えるのは Timeout の 1/4 まで（処理落ちしても、時間切れまでに Animator が 3 回は見る）。アクターの `DoUpdate` をとばしている間（カメラの外など）は時間切れにならず、`ResetTriggersExceptRequest` が立て直し続けるので、要求を使うアクターは更新をとばさないか、とばす前に `CancelTriggerRequest` する
* `CancelTriggerRequest()`: 呼ぶ側の都合でやめる（ひるみ・着地など、どの条件でやめるかはゲーム側が決める）。`HasTriggerRequest`・`RequestedTriggerHash` で今の要求を読む
* `AWAnimationParameter`（Animator を使わない実装）では、トリガーを使うもの（遷移）が無いので、消す・立て直す・時間切れだけが働く
