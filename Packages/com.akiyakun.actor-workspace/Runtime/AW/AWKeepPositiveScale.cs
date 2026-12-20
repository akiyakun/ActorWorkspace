#nullable enable
using UnityEngine;

namespace ActorWorkspace
{
    // 親の反転(マイナスのスケール)を打ち消して、ワールドのスケール(lossyScale)をプラスに保つ
    // AWActorDisplay の子の 3D の BoxCollider に付ける。3D の BoxCollider はマイナスのスケールに対応しておらず、
    // トリガーでなく kinematic でない Rigidbody に付いていると、物理の更新で警告が出るため(2D の BoxCollider2D は出ない)
    // Spine の判定の箱(BoneSlotFollower)には、2D・3D のどちらも自動で付く
    // MEMO: AWActorDisplay が反転するたびに Apply() を呼ぶ。反転したその場で直さないと、次の物理の更新に間に合わないことがある
    // MEMO: 自分の向きは反転しなくなるので、BoxCollider.center のずれは左右反転しない。center は 0 にして、位置は GameObject で合わせる
    public class AWKeepPositiveScale : MonoBehaviour
    {
        // 今のスケールの符号を直す。親を反転したあとに呼ぶ
        public void Apply()
        {
            SetLocalScale(transform.localScale);
        }

        // ワールドのスケールがプラスになるように符号を直して、localScale に入れる
        // 自分のスケールを書き込むコンポーネント(BoneSlotFollower など)は、transform.localScale の代わりにこれを使う
        public void SetLocalScale(Vector3 scale)
        {
            var parent = transform.parent;
            if (parent != null)
            {
                var parentScale = parent.lossyScale;
                scale = new Vector3(
                    MatchSign(scale.x, parentScale.x),
                    MatchSign(scale.y, parentScale.y),
                    MatchSign(scale.z, parentScale.z));
            }

            if (scale != transform.localScale) transform.localScale = scale;
        }

        // 親のスケールと同じ符号にする(掛けるとプラスになる)
        static float MatchSign(float value, float parentValue)
        {
            return parentValue < 0.0f ? -Mathf.Abs(value) : Mathf.Abs(value);
        }
    }
}
#nullable restore
