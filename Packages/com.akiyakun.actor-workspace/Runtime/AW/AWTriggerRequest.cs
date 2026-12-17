#nullable enable
namespace ActorWorkspace
{
    // 1 回だけ出す動きのトリガーを、Animator が使うまで 1 つだけ覚えておく判断(IAWAnimationParameter.RequestTrigger)
    // - 覚えるのは 1 つだけ。後から要求したものが勝つ(前の要求は、呼ぶ側が End で終えて、そのトリガーを消す)
    // - トリガーを消す処理(IAWAnimationParameter.ResetTriggersExceptRequest)のあとに、まだ使われていない要求のトリガーを立て直す
    // - 要求を終えるのは、Animator が使った(トリガーが false になった)・時間切れ(Timeout)・呼ぶ側がやめた(CancelTriggerRequest・AllResetTrigger)とき
    // MEMO: トリガーを全部消す処理(AWDefaultActorMotionStateBehaviour.ResetAnimationParams)は、ステートに入ったときなど、いろいろな所から呼ばれる。
    //       Animator は遷移の途中でトリガーを見ないので、その間に別のステートに入ると、引いたトリガーが受け取られる前に消えていた。
    //       全部消すのは、遷移中に立てたトリガーが false にならずに残り、あとで思わぬ遷移を起こすのを防ぐため。
    //       立て直すのは覚えている 1 つだけにして、時間切れで必ず消すので、残り続けない
    // MEMO: 判断だけをここに置いて、トリガーを触るのは IAWAnimationParameter の実装(EditMode テスト AWTriggerRequestTests)
    public struct AWTriggerRequest
    {
        // 要求を覚えておく時間(秒)。過ぎたら、使われていなくても終える
        public const float Timeout = 0.1f;
        // 1 回の更新で数える時間の上限(秒)
        // MEMO: 更新(UpdateTriggerRequest)は Animator の更新より前に来るので、引いたすぐあとの 1 回目は、Animator がまだトリガーを見ていない。
        //       処理落ちして長い時間が来ても、時間切れになるまでに Animator が 3 回は見るようにする(4 回目の更新までは時間切れにしない)
        public const float MaxDeltaTime = Timeout / 4.0f;

        public enum Result
        {
            // 覚えたまま
            Keep,
            // Animator が使った(トリガーが false になった)
            Used,
            // 時間切れ
            TimedOut,
        }

        public bool IsActive { get; private set; }
        // 覚えているトリガーの名前のハッシュ(要求が無ければ 0)
        public int TriggerHash { get; private set; }
        // 要求してからの時間(秒)
        public float ElapsedTime { get; private set; }

        // 新しく要求する。前の要求は、呼ぶ前に End で終えておく(そのトリガーを消すため)
        public void Begin(int triggerHash)
        {
            IsActive = true;
            TriggerHash = triggerHash;
            ElapsedTime = 0.0f;
        }

        // 要求を終える。終えた要求のトリガー(消すもの)を返す。要求が無ければ false
        public bool End(out int triggerHash)
        {
            triggerHash = TriggerHash;
            bool wasActive = IsActive;
            IsActive = false;
            TriggerHash = 0;
            ElapsedTime = 0.0f;
            return wasActive;
        }

        // Animator が使ったか(要求があり、トリガーが false になった)
        // isTriggerSet: そのトリガーの今の値
        public bool IsUsed(bool isTriggerSet)
        {
            return IsActive && isTriggerSet == false;
        }

        // 毎フレーム呼ぶ。時間を進め、要求を終えるかを返す(終えるのは呼んだ側。End)
        // isTriggerSet: そのトリガーの今の値
        public Result Update(float deltaTime, bool isTriggerSet)
        {
            if (IsActive == false) return Result.Keep;

            if (isTriggerSet == false) return Result.Used;

            ElapsedTime += System.Math.Min(deltaTime, MaxDeltaTime);
            if (ElapsedTime >= Timeout) return Result.TimedOut;

            return Result.Keep;
        }

        public override string ToString()
        {
            return IsActive ? $"{TriggerHash}:{ElapsedTime:0.000}" : "none";
        }
    }
}
#nullable restore
