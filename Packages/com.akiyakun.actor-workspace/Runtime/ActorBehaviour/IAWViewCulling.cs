#nullable enable

namespace ActorWorkspace.ActorBehaviour
{
    // カメラの外にいるアクターを非表示にするかどうかを操作するインターフェース
    // 実装は AWViewCullingBehaviour
    public interface IAWViewCulling
    {
        // カメラの外にいても非表示にしない(アクターの決まった性質。出したときに設定する)
        // MEMO: Restore では戻さない
        public bool IsRenderOffScreen { get; set; }

        // カメラの範囲からどれだけ外まで表示するか(ワールドの単位)
        public float Margin { get; set; }

        // 今、カメラの外でも表示を保つよう頼まれているか(KeepInView の数が 1 以上)
        public bool IsKeptInView { get; }

        // カメラの外でも表示を保つよう頼む。ReleaseKeepInView と対で呼ぶ
        // MEMO: 数えているので、別々のところから頼んでも、みなが戻すまで保つ。Restore で 0 に戻る
        public void KeepInView();

        // KeepInView で頼んだのを戻す
        // MEMO: Restore(出し直し)で数が 0 に戻るので、頼んだあとに出し直されていたら呼ばないこと(呼ぶと、出し直したあとに別のところが頼んだ分を戻してしまう)
        public void ReleaseKeepInView();

        // 表示するかを決めて、アクターの表示(IAWActor.IsInView)を切り替える。表示するなら true
        public bool UpdateView();
    }
}
#nullable restore
