#nullable enable
using System.Collections.Generic;
using afl;
using UnityEngine;

namespace ActorWorkspace
{
    // FIXME: とりあえずVariableTableで簡単に実装
    public class AWAnimationParameter : IAWAnimationParameter
    {
        Dictionary<int, Variable> table = new();
        List<Variable> triggerList = new();
        AWTriggerRequest triggerRequest;

        public void ResetAll()
        {
            foreach (var v in table.Values)
            {
                if (v.Type == VariableType.Int)
                {
                    v.SetInt(0);
                }
                else if (v.Type == VariableType.Float)
                {
                    v.SetFloat(0.0f);
                }
                else if (v.Type == VariableType.Bool)
                {
                    v.SetBool(false);
                }
                else
                {
                    Debug.Assert(false);
                }
            }
        }

        public float GetFloat(int nameHash) => table.Get(nameHash) is Variable v ? v.GetFloat() : 0.0f;
        public float GetFloat(string name) => table.Get(Utility.StringToHashId(name)) is Variable v ? v.GetFloat() : 0.0f;
        public void SetFloat(int nameHash, float value)
        {
            if (table.Get(nameHash) is Variable v)
            {
                v.SetFloat(value);
            }
            else
            {
                v = new Variable();
                v.SetFloat(value);
                table.Add(nameHash, v);
            }
        }
        public void SetFloat(string name, float value) => SetFloat(Utility.StringToHashId(name), value);

        public int GetInt(int nameHash) => table.Get(nameHash) is Variable v ? v.GetInt() : 0;
        public int GetInt(string name) => table.Get(Utility.StringToHashId(name)) is Variable v ? v.GetInt() : 0;
        public void SetInt(int nameHash, int value)
        {
            if (table.Get(nameHash) is Variable v)
            {
                v.SetInt(value);
            }
            else
            {
                v = new Variable();
                v.SetInt(value);
                table.Add(nameHash, v);
            }
        }
        public void SetInt(string name, int value) => SetInt(Utility.StringToHashId(name), value);

        public bool GetBool(int nameHash) => table.Get(nameHash) is Variable v ? v.GetBool() : false;
        public bool GetBool(string name) => table.Get(Utility.StringToHashId(name)) is Variable v ? v.GetBool() : false;
        public void SetBool(int nameHash, bool value)
        {
            if (table.Get(nameHash) is Variable v)
            {
                v.SetBool(value);
            }
            else
            {
                v = new Variable();
                v.SetBool(value);
                table.Add(nameHash, v);
            }
        }
        public void SetBool(string name, bool value) => SetBool(Utility.StringToHashId(name), value);

        public void ResetTrigger(int nameHash) => _SetTrigger(nameHash, 0);
        public void ResetTrigger(string name) => ResetTrigger(Utility.StringToHashId(name));
        public void SetTrigger(int nameHash) => _SetTrigger(nameHash, 1);
        public void SetTrigger(string name) => SetTrigger(Utility.StringToHashId(name));

        void _SetTrigger(int nameHash, int value)
        {
            if (table.Get(nameHash) is Variable v)
            {
                v.SetInt(value);
            }
            else
            {
                v = new Variable();
                v.SetInt(value);
                table.Add(nameHash, v);

                // Triggerのリストにも追加
                triggerList.Add(v);
            }
        }

        public void AllResetTrigger()
        {
            triggerRequest.End(out _);
            ResetAllTriggers();
        }

        void ResetAllTriggers()
        {
            foreach (var v in triggerList)
            {
                v.SetInt(0);
            }
        }

        // トリガーが立っているか(トリガーは Int の 0・1 で持つ)
        bool IsTriggerSet(int nameHash) => table.Get(nameHash) is Variable v && v.GetInt() != 0;

        #region 1 回だけ出す動きのトリガー(AWTriggerRequest)
        // MEMO: Animator を使わないので、トリガーを使うもの(遷移)は無い。消す・立て直す・時間切れだけが働く
        public bool HasTriggerRequest => triggerRequest.IsActive;
        public int RequestedTriggerHash => triggerRequest.TriggerHash;

        public void RequestTrigger(int nameHash)
        {
            CancelTriggerRequest();
            SetTrigger(nameHash);
            triggerRequest.Begin(nameHash);
        }

        public void CancelTriggerRequest()
        {
            if (triggerRequest.End(out int nameHash) == false) return;
            ResetTrigger(nameHash);
        }

        public void UpdateTriggerRequest(float deltaTime)
        {
            if (triggerRequest.IsActive == false) return;
            if (triggerRequest.Update(deltaTime, IsTriggerSet(triggerRequest.TriggerHash)) != AWTriggerRequest.Result.Keep)
            {
                CancelTriggerRequest();
            }
        }

        public void ResetTriggersExceptRequest()
        {
            // 使われた(ほかの所で消された)要求は終える(立て直さない)
            if (triggerRequest.IsActive && triggerRequest.IsUsed(IsTriggerSet(triggerRequest.TriggerHash)))
            {
                CancelTriggerRequest();
            }

            ResetAllTriggers();

            // まだ使われていない要求のトリガーを立て直す
            if (triggerRequest.IsActive)
            {
                SetTrigger(triggerRequest.TriggerHash);
            }
        }
        #endregion
    }
}
#nullable restore