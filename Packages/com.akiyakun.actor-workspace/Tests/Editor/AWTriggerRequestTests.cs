#nullable enable
using NUnit.Framework;

namespace ActorWorkspace.Tests
{
    // 1 回だけ出す動きのトリガーを、Animator が使うまで覚えておく判断(AWTriggerRequest)と、
    // それを使う IAWAnimationParameter の要求(RequestTrigger など。Animator を使わない AWAnimationParameter で確かめる)のテスト
    // MEMO: 覚えたトリガーは、使われた・時間切れ・やめたときに必ず終えて、そのトリガーを消す。
    //       使われたあとに立て直すと、遷移の途中で立てたトリガーと同じく残って、あとで思わぬ遷移を起こすので、使われたら終えることを確かめる
    public class AWTriggerRequestTests
    {
        const int TriggerA = 101;
        const int TriggerB = 102;
        const float Step = 1.0f / 60.0f;

        #region AWTriggerRequest
        [Test]
        public void はじめは何も覚えていない()
        {
            var request = new AWTriggerRequest();

            Assert.IsFalse(request.IsActive);
            Assert.AreEqual(0, request.TriggerHash);
            Assert.IsFalse(request.End(out _));
            Assert.AreEqual(AWTriggerRequest.Result.Keep, request.Update(Step, isTriggerSet: false));
            Assert.IsFalse(request.IsUsed(isTriggerSet: false));
        }

        [Test]
        public void トリガーが立っている間は時間切れまで覚えたまま()
        {
            var request = new AWTriggerRequest();
            request.Begin(TriggerA);

            Assert.IsTrue(request.IsActive);
            Assert.AreEqual(TriggerA, request.TriggerHash);
            // 0.1 秒より前(5 ステップ)は覚えたまま
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(AWTriggerRequest.Result.Keep, request.Update(Step, isTriggerSet: true));
            }
        }

        [Test]
        public void 時間切れになったら終える()
        {
            var request = new AWTriggerRequest();
            request.Begin(TriggerA);

            // 0.096 秒までは覚えたまま、0.12 秒で時間切れ(1 回分は MaxDeltaTime より短くする)
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(AWTriggerRequest.Result.Keep, request.Update(0.024f, isTriggerSet: true));
            }
            Assert.AreEqual(AWTriggerRequest.Result.TimedOut, request.Update(0.024f, isTriggerSet: true));
        }

        [Test]
        public void 処理落ちで長い時間が来ても1回の更新では時間切れにしない()
        {
            var request = new AWTriggerRequest();
            request.Begin(TriggerA);

            // 引いたすぐあとは、Animator がまだトリガーを見ていないことがある。1 回で数えるのは MaxDeltaTime まで
            Assert.AreEqual(AWTriggerRequest.Result.Keep, request.Update(0.5f, isTriggerSet: true));
            Assert.AreEqual(AWTriggerRequest.MaxDeltaTime, request.ElapsedTime);
            Assert.AreEqual(AWTriggerRequest.Result.Keep, request.Update(0.5f, isTriggerSet: true));
            Assert.AreEqual(AWTriggerRequest.Result.Keep, request.Update(0.5f, isTriggerSet: true));
            // 4 回目か 5 回目で時間切れ(4 回分がちょうど Timeout なので、浮動小数の誤差でどちらかになる)。Animator は少なくとも 3 回見る
            var fourth = request.Update(0.5f, isTriggerSet: true);
            if (fourth == AWTriggerRequest.Result.Keep)
            {
                Assert.AreEqual(AWTriggerRequest.Result.TimedOut, request.Update(0.5f, isTriggerSet: true));
            }
            else
            {
                Assert.AreEqual(AWTriggerRequest.Result.TimedOut, fourth);
            }
        }

        [Test]
        public void Animatorが使ったら終える()
        {
            var request = new AWTriggerRequest();
            request.Begin(TriggerA);

            Assert.IsFalse(request.IsUsed(isTriggerSet: true));
            Assert.IsTrue(request.IsUsed(isTriggerSet: false));
            // 使われたかは時間切れより先に見る
            Assert.AreEqual(AWTriggerRequest.Result.Used, request.Update(AWTriggerRequest.Timeout * 2.0f, isTriggerSet: false));
        }

        [Test]
        public void 終えると消すトリガーを返して忘れる()
        {
            var request = new AWTriggerRequest();
            request.Begin(TriggerA);
            request.Update(Step, isTriggerSet: true);

            Assert.IsTrue(request.End(out int triggerHash));
            Assert.AreEqual(TriggerA, triggerHash);
            Assert.IsFalse(request.IsActive);
            Assert.AreEqual(0, request.TriggerHash);
            Assert.AreEqual(0.0f, request.ElapsedTime);
            Assert.IsFalse(request.End(out _));
        }
        #endregion

        #region IAWAnimationParameter(AWAnimationParameter)
        [Test]
        public void 要求したトリガーは消す処理のあとに立て直す()
        {
            var parameter = new AWAnimationParameter();
            parameter.SetTrigger(TriggerB);
            parameter.RequestTrigger(TriggerA);

            Assert.IsTrue(parameter.HasTriggerRequest);
            Assert.AreEqual(TriggerA, parameter.RequestedTriggerHash);

            parameter.ResetTriggersExceptRequest();

            // 覚えているものだけ残り、ほかは消える
            Assert.AreEqual(1, parameter.GetInt(TriggerA));
            Assert.AreEqual(0, parameter.GetInt(TriggerB));
            Assert.IsTrue(parameter.HasTriggerRequest);
        }

        [Test]
        public void 使われた要求は立て直さずに終える()
        {
            var parameter = new AWAnimationParameter();
            parameter.RequestTrigger(TriggerA);

            // Animator が使った(トリガーが false になった)のと同じ
            parameter.ResetTrigger(TriggerA);
            parameter.ResetTriggersExceptRequest();

            Assert.AreEqual(0, parameter.GetInt(TriggerA));
            Assert.IsFalse(parameter.HasTriggerRequest);
        }

        [Test]
        public void AllResetTriggerは要求ごと全部消す()
        {
            var parameter = new AWAnimationParameter();
            parameter.SetTrigger(TriggerB);
            parameter.RequestTrigger(TriggerA);

            parameter.AllResetTrigger();

            Assert.AreEqual(0, parameter.GetInt(TriggerA));
            Assert.AreEqual(0, parameter.GetInt(TriggerB));
            Assert.IsFalse(parameter.HasTriggerRequest);
            Assert.AreEqual(0, parameter.RequestedTriggerHash);

            // そのあとの消す処理でも立て直さない
            parameter.ResetTriggersExceptRequest();
            Assert.AreEqual(0, parameter.GetInt(TriggerA));
        }

        [Test]
        public void 要求が無ければ消す処理は全部消す()
        {
            var parameter = new AWAnimationParameter();
            parameter.SetTrigger(TriggerA);
            parameter.SetTrigger(TriggerB);

            parameter.ResetTriggersExceptRequest();

            Assert.AreEqual(0, parameter.GetInt(TriggerA));
            Assert.AreEqual(0, parameter.GetInt(TriggerB));
        }

        [Test]
        public void 後から要求したものが勝つ()
        {
            var parameter = new AWAnimationParameter();
            parameter.RequestTrigger(TriggerA);
            parameter.RequestTrigger(TriggerB);

            // 前の要求のトリガーは消える
            Assert.AreEqual(0, parameter.GetInt(TriggerA));
            Assert.AreEqual(1, parameter.GetInt(TriggerB));
            Assert.AreEqual(TriggerB, parameter.RequestedTriggerHash);
        }

        [Test]
        public void やめるとトリガーを消す()
        {
            var parameter = new AWAnimationParameter();
            parameter.RequestTrigger(TriggerA);

            parameter.CancelTriggerRequest();

            Assert.AreEqual(0, parameter.GetInt(TriggerA));
            Assert.IsFalse(parameter.HasTriggerRequest);
            // 要求が無いときにやめても何もしない
            parameter.CancelTriggerRequest();
        }

        [Test]
        public void 処理落ちしても時間切れになるまでに3回は立て直す()
        {
            var parameter = new AWAnimationParameter();
            parameter.RequestTrigger(TriggerA);

            // 1 回で 0.5 秒来ても、3 回目の更新までは覚えたまま
            for (int i = 0; i < 3; i++)
            {
                parameter.UpdateTriggerRequest(0.5f);
                Assert.IsTrue(parameter.HasTriggerRequest);
                parameter.ResetTriggersExceptRequest();
                Assert.AreEqual(1, parameter.GetInt(TriggerA));
            }
        }

        [Test]
        public void 時間切れになったらトリガーを消す()
        {
            var parameter = new AWAnimationParameter();
            parameter.RequestTrigger(TriggerA);

            for (int i = 0; i < 4; i++) parameter.UpdateTriggerRequest(0.024f);
            Assert.AreEqual(1, parameter.GetInt(TriggerA));
            Assert.IsTrue(parameter.HasTriggerRequest);

            parameter.UpdateTriggerRequest(0.024f);
            Assert.AreEqual(0, parameter.GetInt(TriggerA));
            Assert.IsFalse(parameter.HasTriggerRequest);
        }
        #endregion
    }
}
#nullable restore
