#nullable enable
using System.Collections.Generic;
using UnityEngine;
using afl;

namespace ActorWorkspace
{
    public class AWActorBehaviourController
    {
        public event System.Action<IAWActorBehaviour> OnBehaviourAdded = null!;
        public event System.Action<IAWActorBehaviour> OnBehaviourRemoved = null!;

        IAWActor actor;
        UpdateElementManager<IAWActorBehaviour> updater;

        // 更新(DoUpdate・DoLateUpdate・DoFixedUpdate)の中か(入れ子を数える)
        int updateDepth;

        // 更新の中で頼まれた、更新が終わったら足す振る舞い(AddBehaviourLater)
        readonly List<PendingAdd> pendingAdds = new();
        readonly List<PendingAdd> flushingAdds = new();

        readonly struct PendingAdd
        {
            public readonly System.Type Type;
            public readonly System.Action Add;

            public PendingAdd(System.Type type, System.Action add)
            {
                Type = type;
                Add = add;
            }
        }

        // 振る舞いの更新の中か(この間は Add<T> で足せない。AddBehaviourLater を使う)
        public bool IsUpdating => updateDepth > 0;

#nullable disable
        private AWActorBehaviourController() { }
#nullable enable

        public AWActorBehaviourController(IAWActor awActor)
        {
            actor = awActor;
            Debug.Assert(awActor != null);

            updater = new(enablePrioritySort: true, enforceUniqueType: true);
            updater.OnRemoveElement += OnRemoveBehaviour;
        }

        public virtual void Dispose()
        {
            pendingAdds.Clear();

            if (updater != null)
            {
                updater.ReleaseAll();
                updater.OnRemoveElement -= OnRemoveBehaviour;
                updater = null!;
            }
        }

        public virtual void Restore()
        {
            // 使い回すときは、前に頼まれた追加を捨てる
            pendingAdds.Clear();

            var list = updater.ReadOnlyList;
            int count = list.Count;
            for (int i = 0; i < count; i++)
            {
                list[i].Restore();
            }
        }

        public virtual void DoUpdate(float deltaTime)
        {
            updateDepth++;
            try
            {
                updater.DoUpdate(deltaTime);
            }
            finally
            {
                updateDepth--;
            }
            FlushPendingAdds();
        }

        public virtual void DoLateUpdate(float deltaTime)
        {
            updateDepth++;
            try
            {
                updater.DoLateUpdate(deltaTime);
            }
            finally
            {
                updateDepth--;
            }
            FlushPendingAdds();
        }

        public virtual void DoFixedUpdate(float deltaTime)
        {
            updateDepth++;
            try
            {
                updater.DoFixedUpdate(deltaTime);
            }
            finally
            {
                updateDepth--;
            }
            FlushPendingAdds();
        }

        public virtual T? Add<T>()
            where T : class, IAWActorBehaviour, new()
        {
            // var behaviour = IAWActorBehaviour.Create<T>(actor);
            var behaviour = new T();
            behaviour.Initialize(actor);

            if (updater.Add(behaviour) == false) return null;
            behaviour.Awake();
            OnBehaviourAdded?.Invoke(behaviour);
            return behaviour;
        }

        // 振る舞い T を足す。振る舞いの更新の中(ほかの振る舞いの OnUpdate など)から呼んでもよい
        // - もう付いていれば、足さずに onAdded を呼ぶ
        // - 更新の中でなければ、すぐ足して onAdded を呼ぶ
        // - 更新の中なら、今の更新(DoUpdate など)が終わったところで足して onAdded を呼ぶ。それまでは Get<T> は null を返す(IsAddPending<T> で分かる)
        //   同じ型を何回頼んでも 1 つだけ足す(onAdded はそれぞれ呼ぶ)
        // - 頼んだ追加は、使い回す(Restore)・破棄する(Dispose)ときに捨てる(onAdded も呼ばない)
        // MEMO: 更新の中で Add<T> を呼ぶと、UpdateElementManager がアサートを出す(更新中の一覧を変えられないため)
        public virtual void AddBehaviourLater<T>(System.Action<T>? onAdded = null)
            where T : class, IAWActorBehaviour, new()
        {
            var existing = Get<T>();
            if (existing != null)
            {
                onAdded?.Invoke(existing);
                return;
            }

            if (IsUpdating == false)
            {
                var added = Add<T>();
                if (added != null) onAdded?.Invoke(added);
                return;
            }

            pendingAdds.Add(new PendingAdd(typeof(T), () =>
            {
                var behaviour = Get<T>() ?? Add<T>();
                if (behaviour != null) onAdded?.Invoke(behaviour);
            }));
        }

        // AddBehaviourLater で頼んで、まだ足していない振る舞い T があるか
        public bool IsAddPending<T>()
            where T : class, IAWActorBehaviour
        {
            for (int i = 0; i < pendingAdds.Count; i++)
            {
                if (pendingAdds[i].Type == typeof(T)) return true;
            }
            return false;
        }

        // 更新が終わったところで、頼まれた振る舞いを足す
        void FlushPendingAdds()
        {
            if (updateDepth > 0 || pendingAdds.Count == 0) return;

            // MEMO: onAdded の中でまた頼まれても(更新の外なのですぐ足す)、回している一覧が変わらないように写してから回す
            flushingAdds.Clear();
            flushingAdds.AddRange(pendingAdds);
            pendingAdds.Clear();
            for (int i = 0; i < flushingAdds.Count; i++)
            {
                flushingAdds[i].Add();
            }
            flushingAdds.Clear();
        }

        public virtual bool Remove<T>()
            where T : class, IAWActorBehaviour
        {
            var ret = updater.RemoveImmediate<T>();
            return ret;
        }

        void OnRemoveBehaviour(IAWActorBehaviour behaviour)
        {
            OnBehaviourRemoved?.Invoke(behaviour);
            behaviour.Destroy();
            behaviour.Terminate();
        }

        public virtual T? Get<T>()
            where T : class, IAWActorBehaviour
        {
            return updater.Get<T>();
        }

    }
}
#nullable restore