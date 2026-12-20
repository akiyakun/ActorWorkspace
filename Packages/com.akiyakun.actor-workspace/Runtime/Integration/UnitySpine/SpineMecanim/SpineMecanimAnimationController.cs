#nullable enable
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using Spine.Unity;
using afl;

namespace ActorWorkspace.UnitySpine
{
    // SkeletonMecanim と対になるコントローラークラス
    //
    // MEMO:
    // MecanimのループはAnimationClipのLoppTimeを設定するのが前提で、基本的に実行中にループ設定することができない仕様。
    // 今回はループあり・なしで別々のステートを用意し、名前で区別する運用とした。
    // ループなし:run
    // ループあり:run_loop
    // 対象のステート名が無い場合エラーになります
    public class SpineMecanimAnimationController : SpineAnimationControllerBase<SpineMecanimAnimation, SpineMecanimTrack>, IAWTimeScalable
    {
        public override IAWAnimationParameter AnimationParameter { get; protected set; }

        // FIXME:
        public override bool IsVisibility
        {
            get => skeletonMecanim.GetComponent<Renderer>().enabled;
            set => skeletonMecanim.GetComponent<Renderer>().enabled = value;
        }

        public override bool IsPlaying => animator.enabled;

        // From IAWTimeScalable
        // MEMO: Animator は自分で進むので、その速さを変える
        public float TimeScale
        {
            get => animator.speed;
            set => animator.speed = value;
        }

        protected bool useRootMotion;
        public override bool UseRootMotion
        {
            get => useRootMotion;
            set => SetUseRootMotion(value);
        }
        // public override bool RootMotionStatus;
        public override bool ApplyRootMotionPositionX
        {
            get => skeletonMecanimRootMotion.transformPositionX;
            set => skeletonMecanimRootMotion.transformPositionX = value;
        }
        public override bool ApplyRootMotionPositionY
        {
            get => skeletonMecanimRootMotion.transformPositionY;
            set => SetRootMotionPositionY(value);
        }
        public override bool ApplyRootMotionRotation
        {
            get => skeletonMecanimRootMotion.transformRotation;
            set => SetRootMotionRotation(value);
        }

        public Animator Animator => animator;
        public AnimatorStateEvent AnimatorStateEvent => animatorStateEvent;

        SkeletonMecanim skeletonMecanim;
        Animator animator;
        SkeletonMecanimRootMotion skeletonMecanimRootMotion;
        RigidbodyAdapter rigidbody;
        AnimatorStateEvent animatorStateEvent;
        // 前に購読し直したかを見たときの animator.GetBehaviour<AnimatorStateEvent>()(RebindAnimatorStateEvent)
        AnimatorStateEvent? animatorStateEventProbe;
        IAWAnimationEventDecoder<UnityEngine.AnimationEvent> animationEventDecoder;

        int currentStateNameHash = 0;

        // ルートモーションを有効に戻すときの SkeletonMecanimRootMotion.mecanimLayerFlags(初期化のときの値)
        // MEMO: 無効の間は 0 にして、移動量をためないようにする(ApplyRootMotion)
        readonly int defaultMecanimLayerFlags;

        // #if UNITY_EDITOR
        //         Dictionary<string, UnityEditor.Animations.AnimatorState> states = new();
        // #endif

        void OnPhysicsUpdateRootMotionOverride(SkeletonRootMotionBase component, Vector2 translation, float rotation)
        {
            if (UseRootMotion == false || RootMotionStatus == false)
            {
                return;
            }

            // 再生速度(Animator.speed。TimeScale)を変えても、モーション全体で進む距離がほぼ変わらないようにする
            // MEMO: SkeletonMecanim は、前のフレームからの移動量を Time.deltaTime とステートの速さだけで出していて、Animator.speed を見ていない。
            //       そのままだと、2 倍で流すと進む距離が半分になり、0 倍で止めても進み続ける
            // MEMO: 測った移動量に速さを掛ける近似。1 から離れるほど、フレームレートが低いほど、短い踏み込みなどで距離がずれる
            float animatorSpeed = animator.speed;
            translation *= animatorSpeed;
            rotation *= animatorSpeed;

            // FIXME:
            var actor = rigidbody.gameObject.GetComponent<IAWActor>();

            // Debug.Log($"OnPhysicsUpdateRootMotionOverride: translation={translation}, rotation={rotation}");

            // var pos = actor.ActorParam.GetPosition();
            // if (ApplyRootMotionPositionX) pos.x += translation.x;
            // if (ApplyRootMotionPositionY) pos.y += translation.y;
            // actor.ActorParam.SetPosition(pos);

            // 向きを合わせる
            if (rigidbody.transform.lossyScale.x <= 0.0f) translation.x = -translation.x;

            if (IsNullOfUpdateOverride)
            {
                // var pos = actor.ActorParam.GetPosition();
                var pos = actor.GameObject.transform.position;

                if (ApplyRootMotionPositionX) pos.x += translation.x;
                if (ApplyRootMotionPositionY) pos.y += translation.y;

                rigidbody.MovePosition(pos);
                rigidbody.MoveRotationZ(rigidbody.RotationZ * rotation);

                // actor.ActorParam.SetPosition(rigidBody.position);
            }
            else
            {
                InvokeUpdateOverride(this, translation, rotation);
            }
        }

        public SpineMecanimAnimationController(SkeletonMecanim skeletonMecanim)
            : base(skeletonMecanim)
        {
            this.skeletonMecanim = skeletonMecanim;
            // Debug.Assert(skeletonMecanim != null);

            animator = skeletonMecanim.GetComponent<Animator>();
            if (animator == null) throw new System.Exception("Animator component not found");

            skeletonMecanimRootMotion = skeletonMecanim.GetComponent<SkeletonMecanimRootMotion>();
            if (skeletonMecanimRootMotion == null) throw new System.Exception("skeletonMecanimRootMotion component not found");
            defaultMecanimLayerFlags = skeletonMecanimRootMotion.mecanimLayerFlags;

            // Rigidbodyの取得
            if (skeletonMecanimRootMotion.rigidBody != null)
            {
                rigidbody = new RigidbodyAdapter(skeletonMecanimRootMotion.rigidBody);
            }
            else if (skeletonMecanimRootMotion.rigidBody2D != null)
            {
                rigidbody = new RigidbodyAdapter(skeletonMecanimRootMotion.rigidBody2D);
            }
            else
            {
                throw new System.Exception($"RigidBody component not found. name={skeletonMecanim.gameObject.name}");
            }

            skeletonMecanimRootMotion.PhysicsUpdateRootMotionOverride += OnPhysicsUpdateRootMotionOverride;

            AnimationParameter = new MecanimAnimationParameter(animator);
            animationEventDecoder = new SpineMecanimAnimationEventDecoder();

            // IAWAnimationのリストを作成
            // if (skeletonMecanim != null)
            {
                // FIXME: layer=0 しか対応してない
                animatorStateEvent = AnimatorStateEvent.Get(animator, 0);
                if (animatorStateEvent == null) throw new System.Exception("AnimatorStateEvent not found");

                var states = animatorStateEvent.GetStateInfoList();
                for (int i = 0; i < states.Count; i++)
                {
                    var state = states[i];

                    if (animationHashMap.TryAdd(state.StateNameHash, new SpineMecanimAnimation(state, skeletonMecanim)) == false)
                    {
                        throw new System.Exception($"AnimationControllerに同前のステートが存在します: name={skeletonMecanim.gameObject.name}, StateName={state.StateName}");
                    }

                    D.Log(CoreLogMask.Verbose, $"State: StateFullPath={state.StateFullPath}, StateName={state.StateName}, StateNameHash={state.StateNameHash}");
                }

                animatorStateEvent.GenerateHashMap();


                // foreach (Spine.Animation animation in skeletonMecanim.Skeleton.Data.Animations)
                // {
                //     // このanimationはSpineの元データでありMecanimのステートではない
                //     // Debug.Log("Animation name: " + animation.Name);
                //     // animations.Add(animation.Name, new SpineMecanimAnimation(skeletonMecanim, animation));

                //     // #if UNITY_EDITOR
                //     //                     // AnimatorControllerのステート存在チェック
                //     //                     if (states.Get(animation.Name) == null)
                //     //                     {
                //     //                         Debug.LogWarning($"Animator: AnimationState not found. name={animation.Name}");
                //     //                     }
                //     // #endif
                // }

                // コールバック
                // FIXME: 終了処理
                // skeletonAnimation.AnimationState.Complete += OnHandleComplete;
                animatorStateEvent.OnStateEntered += OnHandleEntered;
                animatorStateEvent.OnStateExited += OnHandleComplete;
            }

            // {
            //     // playableGraph.Play();

            //     skeletonMecanim.Translator.OnClipApplied += (spineAnim, layerIndex, weight, time, lastTime, backward) =>
            //     {
            //         // spineAnim.Name が Animator 上の AnimationClip 名と対応
            //     };
            // }
        }

        public override void CreateTrack()
        {
            for (int i = 0; i < IAWTrack.MaxTrack; i++)
            {
                trackList.Add(new SpineMecanimTrack(i));
            }
        }

        public override async UniTask<int> InitializeAsync(CancellationToken cancellationToken)
        {
            Debug.Assert(skeletonMecanim.gameObject.activeInHierarchy == true, "アクティブになっていません");

            // Animator animator = skeletonMecanim.GetComponent<Animator>();
            // if (animator == null) throw new System.Exception("Animator component not found");

            // AnimatorHelper
            // {
            //     var animatorHelper = skeletonMecanim.gameObject.AddComponent<AnimatorHelper>();
            //     if (animatorHelper == null) throw new System.Exception();
            //     // Awake()を待つ
            //     await UniTask.Yield(cancellationToken: cancellationToken);
            //     if (cancellationToken.IsCancellationRequested) return GeneralReturnCode.Canceled;
            // }

            // SpineMecanimの取得と初期化
            {
                var spineMecanim = skeletonMecanim.gameObject.GetComponent<SpineMecanim>();
                if (spineMecanim == null)
                {
                    Debug.Assert(false, $"SpineMecanim コンポーネントがありません、追加してください。\nname={skeletonMecanim.gameObject.name}");
                    return GeneralReturnCode.Failed;
                }

                // ExtraDataのセットアップ
                ExtraData = spineMecanim.SpineExtraData;
                if (ExtraData != null)
                {
                    SetupForExtraData(skeletonMecanim.transform, skeletonMecanim);
                }

            }

            // SpineMecanimAnimationEventDetector の初期化
            {
                var detector = skeletonMecanim.gameObject.GetComponent<SpineMecanimAnimationEventDetector>();
                // if (detector == null)
                // {
                //     detector = skeletonMecanim.gameObject.AddComponent<SpineMecanimAnimationEventDetector>();
                // }
                if (detector == null || detector.Initialize(this) == false)
                {
                    Debug.Assert(false, "SpineMecanimAnimationEventDetector Initialize failed");
                    return GeneralReturnCode.Failed;
                }
            }

            // RootMotionの設定
            {
                rootMotionInfo.DefaultUseRootMotion = true;
                // 現状では、デフォルト設定をAnimatorStateEventから取得する
                rootMotionInfo.DefaultApplyRootMotion = animatorStateEvent.ApplyRootMotionByDefault;

                // SetEnableRootMotion(skeletonMecanimRootMotion.enabled);
                SetUseRootMotion(rootMotionInfo.DefaultUseRootMotion);

                // 初期状態を適用
                ApplyRootMotion(rootMotionInfo.DefaultApplyRootMotion);
                ApplyRootMotionPositionX = rootMotionInfo.DefaultApplyRootMotionPositionX;
                ApplyRootMotionPositionY = rootMotionInfo.DefaultApplyRootMotionPositionY;
            }

            Stop();

            return await UniTask.FromResult(GeneralReturnCode.Succeeded);
        }

        // public override void DoUpdate(float deltaTime)
        // {
        //     base.DoUpdate(deltaTime);

        //     // MEMO:
        //     // Animatorコンポーネントが非アクティブだとUnityEditor上で
        //     // 現在の遷移状態を確認することができなくなる問題がある
        //     if (IsPlaying)
        //     {
        //         animator.Update(deltaTime);
        //     }
        // }

        public override void DoUpdate(float deltaTime)
        {
            base.DoUpdate(deltaTime);

            RebindAnimatorStateEvent();
        }

        public override void Dispose()
        {
            // playableGraph.Destroy();
        }

        public override void Restore()
        {
            RebindAnimatorStateEvent();
        }

        // Animator が作り直した AnimatorStateEvent を購読し直す
        // MEMO: StateMachineBehaviour は、Animator の GameObject を非アクティブからアクティブに戻すと(プールから出す、カメラの外から戻すなど)作り直される。
        //       作り直す前のものを購読したままだと、ステートに入った・抜けた(OnHandleEntered・OnHandleComplete)が届かない
        // MEMO: 毎フレーム呼ぶので、GetBehaviour(作らない)で変わったかだけを見て、変わったときだけ探し直す
        void RebindAnimatorStateEvent()
        {
            if (animator.isActiveAndEnabled == false) return;

            var probe = animator.GetBehaviour<AnimatorStateEvent>();
            if (probe == null || ReferenceEquals(probe, animatorStateEventProbe)) return;
            animatorStateEventProbe = probe;

            // FIXME: layer=0 しか対応してない
            var current = AnimatorStateEvent.Get(animator, 0);
            if (current == null || ReferenceEquals(current, animatorStateEvent)) return;

            animatorStateEvent.OnStateEntered -= OnHandleEntered;
            animatorStateEvent.OnStateExited -= OnHandleComplete;

            animatorStateEvent = current;
            animatorStateEvent.GenerateHashMap();
            animatorStateEvent.OnStateEntered += OnHandleEntered;
            animatorStateEvent.OnStateExited += OnHandleComplete;

            // MEMO: 作り直した Animator は最初のステートから始まる。前に覚えたステートと同じでも、入ったときの処理をする
            currentStateNameHash = 0;
            // MEMO: ルートモーションも初期値に戻す(最初のステートに印が無いと、非表示にする前の状態のまま残るため)。印があれば入ったときに合わせる
            ApplyRootMotion(rootMotionInfo.DefaultApplyRootMotion);
        }

        public override void Stop()
        {
            // MEMO: Animatorに停止メソッドが無いので代替の方法をとる必要がある
            animator.enabled = false;
        }

        public override void SetEmptyAnimation(AWAnimationOption option = default)
        {
            if (IsPlaying == false)
            {
                animator.enabled = true;
            }
        }

        /*
            option.Immediate == true のとき
                対象のステートを直接再生します。
            option.Immediate == false のとき
                ステートと同名のTrigger型パラメータを1に設定します。
         */
        public override IAWTrack? SetAnimation(int nameHash, AWAnimationOption option = default)
        {
            SpineMecanimAnimation? animationImpl = GetAnimationImpl(nameHash);
            if (animationImpl == null) return null;

            if (IsPlaying == false) animator.enabled = true;
            // MEMO: DoUpdate の外で表示に戻してすぐ流すとき(イベントコマンドなど)も、Animator の更新より前に購読し直す
            RebindAnimatorStateEvent();

            if (option.Immediate == true)
            {
                // MEMO: 非アクティブな GameObject の Animator に Play() すると警告が出て無視される
                //       （アクティブになると初期ステートから再生される）ので、アクティブなときだけ呼ぶ
                if (animator.gameObject.activeInHierarchy) animator.Play(nameHash, layer: option.Track);
            }
            else
            {
                AnimationParameter.SetTrigger(animationImpl.stateOptionInfo.StateNameHash);
            }

            var track = trackList[option.Track];
            track.Set(animationImpl);
            return track;
        }

        public override IAWTrack? SetAnimation(string name, AWAnimationOption option = default)
        {
            SpineMecanimAnimation? animationImpl = GetAnimationImpl(name);
            if (animationImpl == null) return null;

            if (IsPlaying == false) animator.enabled = true;
            // MEMO: SetAnimation(int nameHash, ...) と同じ
            RebindAnimatorStateEvent();

            if (option.Immediate == true)
            {
                // MEMO: SetAnimation(int nameHash, ...) と同じ理由でアクティブなときだけ呼ぶ
                if (animator.gameObject.activeInHierarchy) animator.Play(name, layer: option.Track);
            }
            else
            {
                AnimationParameter.SetTrigger(animationImpl.stateOptionInfo.StateName);
            }

            var track = trackList[option.Track];
            track.Set(animationImpl);
            return track;
        }

        /*
        public override void SetEmptyAnimation(int trackIndex, float mixDuration = -1.0f)
        {
            // var track = trackList[trackIndex];

            // // デフォルト(負の値)のときは設定されたデフォルト時間を使う
            // if (mixDuration < 0.0f)
            // {
            //     // AnimationStateData stateData = skeletonAnimation.skeletonDataAsset.GetAnimationStateData();
            //     // mixDuration = stateData.DefaultMix;
            //     mixDuration = track.MixDuration;
            // }

            // skeletonAnimation.state.SetEmptyAnimation(trackIndex, mixDuration);
            // track.Set(null);
        }
        */

#if false
        public override IAWTrack? SetAnimation(int trackIndex, IAWAnimation animation, bool loop)
        {
            if (animation == null)
            {
                Debug.Assert(false, $"SetAnimation: trackIndex={trackIndex}, animation={animation?.Name}, loop={loop}");
                return null;
            }

            // Animator animator = skeletonMecanim.GetComponent<Animator>();
            // Debug.Log(animation.Name);

            SpineMecanimAnimation? spineMecanimAnimation = animation as SpineMecanimAnimation;
            if (spineMecanimAnimation == null)
            {
                Debug.Assert(false, $"Cast error.");
                return null;
            }
            // if (spineMecanimAnimation != null
            //     && spineMecanimAnimation.animationClip != null)
            // {
            //     // MEMO: AnimationClipのLoop Timeはfalseになっている前提
            //     double value = loop ? double.PositiveInfinity : (double)spineMecanimAnimation.animationClip.length;
            //     Debug.Log($"SetAnimation: {animation.Name}, loop={loop}, duration={value}");
            //     spineMecanimAnimation.animationClipPlayable.SetDuration(value);
            //     // playableGraph.Play();
            // }

            if (spineMecanimAnimation.stateOptionInfo.HasOptionFlag(AnimatorStateOptionFlag.NoRootMotion))
            {
                animator.applyRootMotion = false;
                skeletonMecanimRootMotion.enabled = false;
                Debug.Log($"RootMotion: disable");
            }
            else
            {
                // FIXME: とりま今は基本RootMotion有効で動かしている
                animator.applyRootMotion = true;
                skeletonMecanimRootMotion.enabled = true;
                Debug.Log($"RootMotion: enable");
            }

            // MEMO: stateNameが存在しない場合は警告ログが出だだけでPlay()メソッドでは検知できない
            string stateName = animation.Name;
            // if (loop == true)
            // {
            //     stateName = animation.Name + "_loop";
            // }
#if UNITY_EDITOR
            Debug.Assert(states.ContainsKey(stateName) == true, $"GetAnimation: Not found name={stateName}");
#endif
            animator.Play(stateName: stateName, layer: trackIndex);

            {
                /*
                var skel = GetComponent<SkeletonMecanim>();
                var animator = skel.Translator.Animator;

                int layer = 0;
                var currentInfos = animator.GetCurrentAnimatorClipInfo(layer);   // 現在ステート
                var nextInfos    = animator.GetNextAnimatorClipInfo(layer);      // 遷移先ステート（遷移中のみ）

                foreach (var info in currentInfos) {
                    AnimationClip clip = info.clip;
                    // 使用中クリップ
                }
                foreach (var info in nextInfos) {
                    AnimationClip clip = info.clip;
                    // 遷移先クリップ
                }
                */

                int layer = 0;
                var animator = skeletonMecanim.Translator.Animator;
                var currentInfos = animator.GetCurrentAnimatorClipInfo(layer);

            }

            var track = trackList[trackIndex];
            // track.Set(animation as SpineSkeletonAnimation);
            return track;

            // MEMO:
            // Animator.Play()が成功したかどうかを取得する手段が無い
            // Play()後に現在のステートをチェックすることも可能だが、直後にステートが変わるとは限らない
            //
            // var stateInfo = animator.GetCurrentAnimatorStateInfo(layerIndex: 0);
            // if (!stateInfo.IsName(animation.Name))
            // {
            //     Debug.LogWarning($"SetAnimation: trackIndex={trackIndex}, animation={animation?.Name}, loop={loop}");
            // }

            // if (animation != null)
            // {
            //     TrackEntry trackEntry = skeletonAnimation.state.SetAnimation(trackIndex, animation.Name, loop: loop);
            //     // trackEntry.TimeScale = timeScale;
            // }
            // else
            // {
            //     Debug.Assert(false, $"SetAnimation: trackIndex={trackIndex}, animation={animation?.Name}, loop={loop}");
            //     return null;
            // }

            // var track = trackList[trackIndex];
            // track.Set(animation as SpineSkeletonAnimation);
            // return track;
        }
#endif

        // public override void AddAnimation(int trackIndex, IAWAnimation animation, bool loop, float delay = 0.0f)
        // {
        //     // skeletonAnimation.state.AddAnimation(trackIndex, animation.Name, loop: false, delay: delay);
        // }

        public override IAWAnimation? GetCurrentAnimation(int track = 0)
        {
            AnimatorStateInfo currentState = animator.GetCurrentAnimatorStateInfo(track);
            return GetAnimation(currentState.shortNameHash);
        }

        public override bool IsPlayingAnimation(int nameHash, int track = 0)
        {
            AnimatorStateInfo currentState = animator.GetCurrentAnimatorStateInfo(track);
            return currentState.shortNameHash == nameHash;
        }

        // 今のステート(遷移の途中は遷移先のステート)の Tag が tag か
        // MEMO: 遷移元から抜ける途中に遷移元の Tag を見ると、遷移先に入った瞬間に結果が変わるので、遷移先で決める
        public override bool IsPlayingAnimationTag(string tag, int track = 0)
        {
            // MEMO: 止めている間(Stop() で animator.enabled = false)・非アクティブの間は、ステートを読まない
            if (animator.isActiveAndEnabled == false) return false;

            AnimatorStateInfo state = animator.IsInTransition(track)
                ? animator.GetNextAnimatorStateInfo(track)
                : animator.GetCurrentAnimatorStateInfo(track);
            return state.IsTag(tag);
        }

        // public static bool IsPlayingState(Animator animator, string stateName, int layerIndex = 0)
        // {
        //     // 現在のステートをチェック
        //     AnimatorStateInfo currentState = animator.GetCurrentAnimatorStateInfo(layerIndex);
        //     if (currentState.IsName(stateName))
        //         return true;

        //     // トランジション中の次のステートもチェック
        //     if (animator.IsInTransition(layerIndex))
        //     {
        //         AnimatorStateInfo nextState = animator.GetNextAnimatorStateInfo(layerIndex);
        //         if (nextState.IsName(stateName))
        //             return true;
        //     }

        //     return false;
        // }

        public override IAWTrack? GetTrack(int trackIndex)
        {
            // TrackEntry cu = skeletonAnimation.AnimationState.GetCurrent(trackIndex);
            // if (cu == null) return null;
            // trackList[trackIndex].TrackEntry = cu;
            return trackList[trackIndex];
        }

        public float GetAnimationClipLength(string clipName)
        {
            var clips = animator.runtimeAnimatorController.animationClips;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i].name == clipName)
                {
                    return clips[i].length;
                }
            }
            return 0.0f;
        }


        // Mecanimのステートに入ったときのコールバック
        void OnHandleEntered(AnimatorStateOptionInfo info)
        {
            // Debug.Log($"OnHandleEntered: State={info.StateName}, RootMotion={info.HasOptionFlag(AnimatorStateOptionFlag.RootMotion)}");

            // MEMO: 1Frame目のイベントが実行されている場合ここで抜けることになる
            if (currentStateNameHash == info.StateNameHash) return;

            var animation = GetAnimationImpl(info.StateNameHash);
            if (animation == null) return;

            // D.Log(skeletonMecanim.gameObject.name == "Spine Mecanim GameObject (MimicryInsect)",
            //     $"OnHandleEntered: State={info.StateName}, RootMotion={info.HasOptionFlag(AnimatorStateOptionFlag.RootMotion)}");
            currentStateNameHash = info.StateNameHash;

            // FIXME: パラメータリセットはどこのタイミングでやるべきか・・・
            // とりあえず自身のパラメータは遷移したらすぐにリセットが必要無きがする
            // AnimationParameter.SetInt(info.StateName, 0);

            // AnimationSetting(animation);

            // Tag:RootMotion
            // if (EnableRootMotion == false
            //     && animation.stateOptionInfo.HasOptionFlag(AnimatorStateOptionFlag.RootMotion))
            // {
            //     EnableRootMotion = true;
            //     // Debug.Log($"RootMotion: Enable name={animation.Name}");
            // }
            if (UseRootMotion == true)
            {
                // D.DebugBreak(skeletonMecanim.gameObject.name == "Spine Mecanim GameObject (MimicryInsect)" && info.StateName == "attack_A");

                // origin
                // if (RootMotionStatus == false
                //     && animation.stateOptionInfo.HasOptionFlag(AnimatorStateOptionFlag.RootMotion))
                // {
                //     ApplyRootMotion(true);
                //     // Debug.Log($"RootMotion: Enable name={animation.Name}");
                // }

                // 遷移中でないとき
                if (animator.IsInTransition(0) == false)
                {
                    ApplyRootMotionByStateOption(animation);
                }
                // 遷移中のとき
                else if (RootMotionStatus == false && animation.stateOptionInfo.HasOptionFlag(AnimatorStateOptionFlag.RootMotion))
                {
                    // 遷移元関係なくRootMotionを優先する
                    ApplyRootMotion(true);
                    // Debug.Log($"RootMotion: Enable name={animation.Name}");
                }
            }

            // // 遷移中でないとき
            // if (animator.IsInTransition(0) == false)
            // {
            //     if (animation.stateOptionInfo.HasOptionFlag(AnimatorStateOptionFlag.NoRootMotion))
            //     {
            //         // if (animator.applyRootMotion == true)
            //         // {
            //         //     skeletonMecanimRootMotion.rigidBody2D.transform.position += delta;
            //         // }

            //         // var before = skeletonMecanimRootMotion.rigidBody2D.transform.position;
            //         Vector3 delta = animator.deltaPosition;

            //         animator.applyRootMotion = false;
            //         skeletonMecanimRootMotion.enabled = false;

            //         // skeletonMecanimRootMotion.rigidBody2D.transform.position = before;
            //         skeletonMecanimRootMotion.rigidBody2D.transform.position += delta;

            //         Debug.Log($"RootMotion: Disable name={animation.Name}, delta={delta}");
            //     }
            // }

            // FIXME:
            var track = trackList[0];
            track.Set(animation);

            InvokeAnimationEntered(animation);

        }

        // Mecanimのステートが完了したときのコールバック
        void OnHandleComplete(AnimatorStateOptionInfo info)
        {
            // Debug.Log($"OnHandleComplete: State={info.StateName}, RootMotion={info.HasOptionFlag(AnimatorStateOptionFlag.RootMotion)}");
            var animation = GetAnimationImpl(info.StateNameHash);
            if (animation == null) return;

            // ルートモーションを、入った側のステート(OnHandleEntered で覚えた currentStateNameHash)の印に合わせる
            // MEMO: 遷移の終わりに抜ける側の OnStateExit が呼ばれる。このとき animator.GetCurrentAnimatorStateInfo() は抜ける側のステートを返すので、
            //       それを見ると、入った側と違う印で切り替えてしまう(jump → sliding で無効になる、a_dash → fall で有効が残る)。
            //       遷移の途中で入ったときは有効にするだけなので(OnHandleEntered)、無効にするのはここ
            // MEMO: 抜ける側と覚えているステートが同じとき(同じステートへの遷移、入る側の OnStateEnter より先に呼ばれたとき)は変えない。
            //       入る側の印は OnHandleEntered で合わせる
            // MEMO: 購読し直した直後(currentStateNameHash が 0)は、入った側が分からないので変えない
            if (currentStateNameHash != 0 && currentStateNameHash != info.StateNameHash)
            {
                var enteredAnimation = GetAnimationImpl(currentStateNameHash);
                if (enteredAnimation != null) ApplyRootMotionByStateOption(enteredAnimation);
            }

            InvokeAnimationComplete(animation);
        }

        // void OnHandleEvent(TrackEntry trackEntry, Spine.Event spineEvent)
        // {
        //     var animation = trackList[trackEntry.TrackIndex].Animation;
        //     InvokeAnimationEvent(animation, eventDecoder.Decode(spineEvent));
        // }

        // public void OnSpineEvent(string eventName, float eventTime, int intValue, float floatValue, string stringValue)
        // {
        //     // FIXME:
        //     var animation = trackList[0].Animation;
        //     if (animation == null) return;

        //     AWEventData eventData = new AWEventData
        //     {
        //         Name = eventName,
        //         Int = intValue,
        //         Float = floatValue,
        //         String = stringValue,
        //     };
        //     // InvokeAnimationEvent(animation, eventDecoder.Decode(eventName));
        //     InvokeAnimationEvent(animation, eventData);
        // }
        public void OnSpineEvent(AnimationEvent rawData)
        {
            // FIXME:
            var animation = trackList[0].Animation;
            if (animation == null) return;

            // OnHandleEntered()より先にイベントが呼ばれた場合ここに来る
            // イベント処理よりも先に OnHandleEntered() の処理をしたいので明示的に呼び出す
            if (rawData.animatorStateInfo.shortNameHash != currentStateNameHash)
            {
                // D.Log(skeletonMecanim.gameObject.name == "Spine Mecanim GameObject (MimicryInsect)",
                //     $"OnSpineEvent: OnHandleEntered()より先にイベントが呼ばれた");
                AnimatorStateOptionInfo info = animatorStateEvent.GetStateInfo(rawData.animatorStateInfo.fullPathHash);
                OnHandleEntered(info);
            }

            /*
            var d = animationEventDecoder.Decode(rawData);
            Debug.Log($"OnSpineEvent: name={d.Name}, int={d.Int}, float={d.Float}, string={d.String}");
            //*/

            InvokeAnimationEvent(animation, animationEventDecoder.Decode(rawData));
        }

        // ステートの印に合わせてルートモーションを切り替える(NoRootMotion なら無効、RootMotion なら有効、印が無ければ変えない)
        void ApplyRootMotionByStateOption(SpineMecanimAnimation animation)
        {
            if (animation.stateOptionInfo.HasOptionFlag(AnimatorStateOptionFlag.NoRootMotion))
            {
                ApplyRootMotion(false);
            }
            else if (animation.stateOptionInfo.HasOptionFlag(AnimatorStateOptionFlag.RootMotion))
            {
                ApplyRootMotion(true);
            }
        }

        void SetUseRootMotion(bool enable)
        {
            useRootMotion = enable;
            ApplyRootMotion(enable, force: true);
        }

        void ApplyRootMotion(bool enable, bool force = false)
        {
            // Tag:RootMotion

            if (force == false)
            {
                // RootMotionが無効なときは何もしない
                if (UseRootMotion == false) return;

                // 変わらないときは何もしない
                // MEMO: 切り替えを知らせると(InvokeRootMotionChanged)、受け取る側が重力・接地を決め直す
                if (RootMotionStatus == enable) return;
            }

            // Debug.Log($"ApplyRootMotion: Enable={enable}, force={force}");

            if (enable == true)
            {
                animator.applyRootMotion = true;
                skeletonMecanimRootMotion.mecanimLayerFlags = defaultMecanimLayerFlags;
                skeletonMecanimRootMotion.enabled = true;
                RootMotionStatus = true;
            }
            else
            {
                animator.applyRootMotion = false;
                skeletonMecanimRootMotion.enabled = false;
                // MEMO: SkeletonMecanimRootMotion は、無効の間もアニメーションを当てるたびに移動量をため(OnClipApplied)、
                //       有効に戻った最初の更新で一度に動かす(1 ステップで大きく進む)。どのレイヤーも見ないようにして、ためないようにする
                skeletonMecanimRootMotion.mecanimLayerFlags = 0;
                RootMotionStatus = false;

                // var before = skeletonMecanimRootMotion.rigidBody2D.transform.position;
                Vector3 delta = animator.deltaPosition;
                // Vector3 delta = accumulatedDeltaPosition;

                animator.applyRootMotion = false;
                skeletonMecanimRootMotion.enabled = false;

                // skeletonMecanimRootMotion.rigidBody2D.transform.position = before;
                rigidbody.transform.position += delta;

                // リセット
                // accumulatedDeltaPosition = Vector3.zero;

                // Debug.Log($"RootMotion: Disable delta.x={animator.deltaPosition}");
            }

            InvokeRootMotionChanged();
        }

        void SetRootMotionPositionY(bool enable)
        {
            if (skeletonMecanimRootMotion.transformPositionY == enable) return;

            skeletonMecanimRootMotion.transformPositionY = enable;

            if (enable == false)
            {
                var pos = rigidbody.transform.position;
                pos.y += animator.deltaPosition.y;
                rigidbody.transform.position = pos;
            }

            InvokeRootMotionChanged();
        }

        void SetRootMotionRotation(bool enable)
        {
            if (skeletonMecanimRootMotion.transformRotation == enable) return;

            skeletonMecanimRootMotion.transformRotation = enable;

            InvokeRootMotionChanged();
        }
    }
}
#nullable restore