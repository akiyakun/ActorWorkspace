#nullable enable
using UnityEngine;
using afl;

namespace ActorWorkspace.ActorBehaviour
{
    // カメラの外にいるアクターを非表示にする(IAWActor.IsInView を false にする)振る舞い
    //
    // 次のどれかなら表示し(非表示になっていても表示に戻す)、それ以外は非表示にする。
    // - カメラ(CameraManager.MainCamera)の範囲から Margin の中にいる
    // - IsRenderOffScreen が true
    // - KeepInView で頼まれている
    // カメラが無いときは表示する。
    //
    // MEMO: 自動では更新しない(UpdateFlags.Manual)。アクターの DoUpdate の最初で UpdateView を呼び、
    //       false ならアクターの更新(振る舞いの更新を含む)をとばす、という使い方をする。
    //       ふつうの振る舞いとして更新すると、非表示の間はこれも呼ばれなくなり、表示に戻れないため。
    //       本当はアクターの仕組みとして持たせたいが、今はこの形にしている。
    //       ElementPriority も念のため小さくして、ほかの振る舞いより先に並べている。
    public class AWViewCullingBehaviour : AWActorBehaviour<IAWActor>, IAWViewCulling
    {
        public const int Priority = -1000;

        public override UpdateFlags UpdateFlags { get; protected set; } = UpdateFlags.Manual;

        public bool IsRenderOffScreen { get; set; }
        public float Margin { get; set; }
        public bool IsKeptInView => keepCount > 0;

        int keepCount;

        public AWViewCullingBehaviour()
        {
            // MEMO: 振る舞いを足すときに並べ替えるので、足す前(コンストラクター)に決める
            ElementPriority = Priority;
        }

        public override void OnRestore()
        {
            // アクターは使い回すので、出し直したら頼みを戻す
            keepCount = 0;
        }

        public void KeepInView()
        {
            keepCount++;
        }

        public void ReleaseKeepInView()
        {
            // MEMO: 対で呼ばれなかったときのために、0 より下げない
            if (keepCount > 0) keepCount--;
        }

        public bool UpdateView()
        {
            var isVisible = IsKeptInView || IsRenderOffScreen || IsInCameraView();
            Actor.IsInView = isVisible;
            return isVisible;
        }

        // カメラの範囲から Margin の中にいるか(カメラが無いときは true)
        protected virtual bool IsInCameraView()
        {
            // MEMO: CameraManager.Instance は、無ければ作るので先に調べる
            if (CameraManager.IsEmptyInstance) return true;
            var camera = CameraManager.Instance.MainCamera;
            if (camera == null) return true;
            return camera.IsInView(Actor.GameObject.transform.position, Margin);
        }
    }
}
#nullable restore
