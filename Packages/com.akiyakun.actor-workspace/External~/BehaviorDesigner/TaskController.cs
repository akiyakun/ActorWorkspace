#nullable enable
using UnityEngine;
using BehaviorDesigner.Runtime;
using afl.BehaviorTask;

namespace Project.BehaviorTask
{
    public class TaskController : IBTTaskController
    {
        public bool Enabled { get; protected set; }

        GameObject owner;
        // Stop() で止めているか(Restart() まで Tick しない)
        bool isStopped;
        BehaviorTree behaviorTree = null!;

        // owner: Actor.ActorDisplay.Main
        public TaskController(GameObject owner)
        {
            this.owner = owner;

            behaviorTree = owner.GetComponent<BehaviorTree>();
            // Debug.Assert(behaviorTree != null);
            Enabled = behaviorTree != null;
        }

        public void DoAwake()
        {
            if (Enabled == false) return;

            // behaviorTree.EnableBehavior();
            behaviorTree.StartWhenEnabled = true;
            behaviorTree.enabled = true;

            //     var factory = (IBTTaskFactory)GlobalVariables.Instance.GetVariable("BTTaskFactory").GetValue();
            //     Debug.Assert(factory != null);
            //     btConditional = factory.CreateConditional(Id, this);
            //     if (btConditional == null) throw new System.Exception();
            //     OnSetup();
            //     btConditional.OnAwake();
        }

        public void DoUpdate(float deltaTime)
        {
            if (Enabled == false || isStopped) return;

            // FIXME: deltaTimeを渡したい
            // FIXME: FixedUpdateしたい場合どうしたら？
            //BehaviorDesigner.Runtime.Behavior
            // マニュアル更新
            BehaviorManager.instance.Tick(behaviorTree);
        }

        // 実行中のタスクを終わらせて(OnEnd)、ツリーを止める
        public void Stop()
        {
            if (Enabled == false) return;
            isStopped = true;
            behaviorTree.DisableBehavior();
        }

        // ツリーを最初から始め直す
        // MEMO: 無効な GameObject では始めない。有効に戻ったとき、BehaviorTree が最初から始める(StartWhenEnabled)
        public void Restart()
        {
            if (Enabled == false) return;
            isStopped = false;
            if (behaviorTree.isActiveAndEnabled == false) return;
            behaviorTree.DisableBehavior();
            behaviorTree.EnableBehavior();
        }

        public void SetupParameters(System.Action<IBTTaskController> setupAction)
        {
            if (setupAction == null) return;
            setupAction.Invoke(this);
        }

        public void SetParameter<T>(string key, T value)
        {
            SharedVariable sharedVariable = value switch
            {
                int intValue => new SharedInt { Value = intValue },
                float floatValue => new SharedFloat { Value = floatValue },
                bool boolValue => new SharedBool { Value = boolValue },
                string stringValue => new SharedString { Value = stringValue },
                Vector3 vector3Value => new SharedVector3 { Value = vector3Value },
                GameObject gameObjectValue => new SharedGameObject { Value = gameObjectValue },

                Bounds boundsValue => new SharedBounds { Value = boundsValue },

                _ => throw new System.Exception($"Unsupported parameter type. Type={typeof(T)}"),
            };

            behaviorTree.SetVariable(key, sharedVariable);
        }

        public bool TryGetParameter<T>(string key, out T value)
        {
            if (Enabled && behaviorTree.GetVariable(key)?.GetValue() is T result)
            {
                value = result;
                return true;
            }
            value = default!;
            return false;
        }



        #region Event
        public void SendEvent(string name)
        {
            behaviorTree.SendEvent(name);
        }

        public void SendEvent<T>(string name, T arg1)
        {
            behaviorTree.SendEvent(name, arg1);
        }

        public void SendEvent<T, U>(string name, T arg1, U arg2)
        {
            behaviorTree.SendEvent(name, arg1, arg2);
        }

        public void SendEvent<T, U, V>(string name, T arg1, U arg2, V arg3)
        {
            behaviorTree.SendEvent(name, arg1, arg2, arg3);
        }
        #endregion
    }
}
#nullable restore