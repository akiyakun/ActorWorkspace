#nullable enable
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using UnityEngine;

namespace ActorWorkspace
{
    // AnimatorのParametersをそのまま操作するかたちの実装
    public class MecanimAnimationParameter : IAWAnimationParameter
    {
        Animator animator;
        List<AnimatorControllerParameter> triggerList = new();
        AWTriggerRequest triggerRequest;

        public MecanimAnimationParameter(Animator animator)
        {
            if (animator == null) throw new System.ArgumentNullException(nameof(animator));
            this.animator = animator;

            // Triggerのリストを作成
            {
                AnimatorControllerParameter[] parameter = animator.parameters;
                for (int i = 0; i < parameter.Length; i++)
                {
                    var param = parameter[i];
                    if (param.type == AnimatorControllerParameterType.Trigger)
                    {
                        triggerList.Add(param);
                    }
                }
            }
        }

        public void ResetAll()
        {
            AnimatorControllerParameter[] parameter = animator.parameters;
            for (int i = 0; i < parameter.Length; i++)
            {
                var param = parameter[i];
                switch (param.type)
                {
                    case AnimatorControllerParameterType.Float:
                        animator.SetFloat(param.nameHash, param.defaultFloat);
                        break;
                    case AnimatorControllerParameterType.Int:
                        animator.SetInteger(param.nameHash, param.defaultInt);
                        break;
                    case AnimatorControllerParameterType.Bool:
                        animator.SetBool(param.nameHash, param.defaultBool);
                        break;
                    case AnimatorControllerParameterType.Trigger:
                        animator.ResetTrigger(param.nameHash);
                        break;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetFloat(int nameHash) => animator.GetFloat(nameHash);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetFloat(string name) => animator.GetFloat(name);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetFloat(int nameHash, float value) => animator.SetFloat(nameHash, value);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetFloat(string name, float value) => animator.SetFloat(name, value);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int GetInt(int nameHash) => animator.GetInteger(nameHash);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int GetInt(string name) => animator.GetInteger(name);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetInt(int nameHash, int value) => animator.SetInteger(nameHash, value);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetInt(string name, int value) => animator.SetInteger(name, value);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool GetBool(int nameHash) => animator.GetBool(nameHash);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool GetBool(string name) => animator.GetBool(name);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetBool(int nameHash, bool value) => animator.SetBool(nameHash, value);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetBool(string name, bool value) => animator.SetBool(name, value);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ResetTrigger(int nameHash) => animator.ResetTrigger(nameHash);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ResetTrigger(string name) => animator.ResetTrigger(name);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetTrigger(int nameHash) => animator.SetTrigger(nameHash);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetTrigger(string name) => animator.SetTrigger(name);

        public void AllResetTrigger()
        {
            triggerRequest.End(out _);
            ResetAllTriggers();
        }

        void ResetAllTriggers()
        {
            foreach (var param in triggerList)
            {
                animator.ResetTrigger(param.nameHash);
            }
        }

        #region 1 回だけ出す動きのトリガー(AWTriggerRequest)
        public bool HasTriggerRequest => triggerRequest.IsActive;
        public int RequestedTriggerHash => triggerRequest.TriggerHash;

        public void RequestTrigger(int nameHash)
        {
            CancelTriggerRequest();
            animator.SetTrigger(nameHash);
            triggerRequest.Begin(nameHash);
        }

        public void CancelTriggerRequest()
        {
            if (triggerRequest.End(out int nameHash) == false) return;
            animator.ResetTrigger(nameHash);
        }

        public void UpdateTriggerRequest(float deltaTime)
        {
            if (triggerRequest.IsActive == false) return;
            if (triggerRequest.Update(deltaTime, IsRequestedTriggerSet()) != AWTriggerRequest.Result.Keep)
            {
                CancelTriggerRequest();
            }
        }

        // 覚えているトリガーが、まだ立っているか
        // MEMO: Animator が動いていない間(非表示・止めているなど)は、読むと警告が出て false が返るので、読まずに立っているとみなす(使われたことにしない)。
        //       時間は数えるので、そのまま 0.1 秒たてば要求を終える
        bool IsRequestedTriggerSet()
        {
            return animator.isActiveAndEnabled == false || animator.GetBool(triggerRequest.TriggerHash);
        }

        public void ResetTriggersExceptRequest()
        {
            // Animator が使った要求は終える(使ったあとに立て直さない)
            if (triggerRequest.IsActive && triggerRequest.IsUsed(IsRequestedTriggerSet()))
            {
                CancelTriggerRequest();
            }

            ResetAllTriggers();

            // まだ使われていない要求のトリガーを立て直す
            if (triggerRequest.IsActive)
            {
                animator.SetTrigger(triggerRequest.TriggerHash);
            }
        }
        #endregion
    }
}
#nullable restore