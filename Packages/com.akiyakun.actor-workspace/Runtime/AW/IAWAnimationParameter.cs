#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace ActorWorkspace
{
    public interface IAWAnimationParameter
    {
        public void ResetAll();

        public float GetFloat(int nameHash);
        public float GetFloat(string name);
        public void SetFloat(int nameHash, float value);
        public void SetFloat(string name, float value);

        public int GetInt(int nameHash);
        public int GetInt(string name);
        public void SetInt(int nameHash, int value);
        public void SetInt(string name, int value);

        public bool GetBool(int nameHash);
        public bool GetBool(string name);
        public void SetBool(int nameHash, bool value);
        public void SetBool(string name, bool value);

        // MEMO: Trigger はどこかに遷移したら必ず全てのTriggerがリセットされる想定
        public void ResetTrigger(int nameHash);
        public void ResetTrigger(string name);
        public void SetTrigger(int nameHash);
        public void SetTrigger(string name);

        // トリガーを全部消す。覚えている要求(RequestTrigger)も終える
        public void AllResetTrigger();

        #region 1 回だけ出す動きのトリガー(AWTriggerRequest)
        // トリガーを引いて、Animator が使うまで覚えておく(覚えるのは 1 つだけ。前の要求は終えて、そのトリガーを消す)
        public void RequestTrigger(int nameHash);
        // 覚えている要求を終えて、そのトリガーを消す
        public void CancelTriggerRequest();
        // 要求を覚えているか
        public bool HasTriggerRequest { get; }
        // 覚えているトリガーの名前のハッシュ(要求が無ければ 0)
        public int RequestedTriggerHash { get; }
        // 毎フレーム呼ぶ(IAWAnimationController.DoUpdate)。Animator が使った(トリガーが false になった)・時間切れなら要求を終える
        // MEMO: 呼ばない間(DoUpdate をとばしている間など)は時間切れにならず、ResetTriggersExceptRequest が立て直し続ける
        public void UpdateTriggerRequest(float deltaTime);
        // トリガーを全部消して、まだ使われていない要求のトリガーだけ立て直す(使われていたら要求を終える)
        // MEMO: 要求が無ければ AllResetTrigger と同じ
        public void ResetTriggersExceptRequest();
        #endregion
    }
}
#nullable restore