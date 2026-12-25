#nullable enable
using NUnit.Framework;
using UnityEngine;
using afl;
using ActorWorkspace.ArcaneLedger.ActorBehaviour;

namespace ActorWorkspace.ArcaneLedger.Tests
{
    // ALHitResolver・ALHitHistory・ALFaction の EditMode テスト
    public class ALHitResolverTests
    {
        // テスト用の当たり判定の情報(GameObject を使わない)
        class FakeExtraData : IALCollisionExtraData
        {
            public IAWActor? Actor { get; set; }
            public IALProcessor? ALProcessor { get; set; }
            public uint SerialNumber { get; set; }
            public uint Flags { get; set; }
            public int IntValue { get; set; }
            public float FloatValue { get; set; }
            public string StringValue { get; set; } = "";
            public object? UserData { get; set; }
            public int Faction { get; set; }
            public int AttackId { get; set; }
            public ALHitHistoryMode HitHistoryMode { get; set; }
            public float RepeatHitInterval { get; set; }
            public int Region { get; set; }
            public float DamageMultiplier { get; set; } = 1.0f;
            public int Priority { get; set; }
#if UNITY_EDITOR
            public bool DebugBreakPause { get; set; }
#endif
        }

        // テスト用の、攻撃した側の汎用パラメータを持つ当たり判定の情報(撃った瞬間の写しを持つ弾)
        class FakeHolderExtraData : FakeExtraData, IALAttackerParamsHolder
        {
            public ALGeneralParam? AttackerParams { get; set; }
        }

        // テスト用の ALProcessor(汎用パラメータだけを持つ)
        class FakeProcessor : IALProcessor
        {
            public ALGeneralParam GeneralParam { get; } = new();
            public ALProcessorConfig Config => ALProcessorConfig.Default;
            public void Setup(ArcaneLedgerBehaviour owner, StatusEffectController statusEffectController) { }
            public void Restore() { }
            public void Prepare() { }
            public void Update(float deltaTime) { }
            public void FixedUpdate(float deltaTime) { }
            public void OnStatusEffectChanged(uint enableFlags) { }
            public HitResult Hit(in ALHitContact contact) => HitResult.NotHit;
            public ALDamageResult ApplyDamage(ALDamageInfo info) => default;
            public ALHealResult ApplyHeal(float amount) => default;
        }

        static CollisionContactInfo Raw() => default;

        [Test]
        public void Noneは同じ攻撃でも候補ごとに当たる()
        {
            var resolver = new ALHitResolver();
            var attacker = new FakeExtraData() { HitHistoryMode = ALHitHistoryMode.None };
            resolver.Add(Raw(), attacker, null);
            resolver.Add(Raw(), attacker, null);

            Assert.AreEqual(2, resolver.Resolve(0.0f, ALFaction.All).Count);
            // 次のフレームも当たる
            resolver.Add(Raw(), attacker, null);
            Assert.AreEqual(1, resolver.Resolve(0.1f, ALFaction.All).Count);
        }

        [TestCase(CollisionEventType.Trigger2DExit)]
        [TestCase(CollisionEventType.Collision2DExit)]
        [TestCase(CollisionEventType.Trigger3DExit)]
        [TestCase(CollisionEventType.Collision3DExit)]
        public void 離れた通知は当たりにしない(CollisionEventType eventType)
        {
            var resolver = new ALHitResolver();
            var attacker = new FakeExtraData() { HitHistoryMode = ALHitHistoryMode.None };

            Assert.IsFalse(resolver.Add(new CollisionContactInfo(eventType, null!, null!), attacker, null));
            Assert.AreEqual(0, resolver.PendingCount);
            Assert.AreEqual(0, resolver.Resolve(0.0f, ALFaction.All).Count);
        }

        [Test]
        public void 位置は最後に足した候補だけに入る()
        {
            var resolver = new ALHitResolver();
            var attacker = new FakeExtraData() { HitHistoryMode = ALHitHistoryMode.None };
            var bullet = new CollisionContactInfo(CollisionEventType.ShurikenAtPosition, null!, null!) { Position = new Vector3(1.0f, 2.0f, 0.0f) };
            resolver.Add(bullet, attacker, null);
            resolver.Add(new CollisionContactInfo(CollisionEventType.Trigger2DEnter, null!, null!), attacker, null);
            resolver.SetLastPosition(new Vector3(3.0f, 4.0f, 0.0f));

            var contacts = resolver.Resolve(0.0f, ALFaction.All);
            Assert.AreEqual(new Vector3(1.0f, 2.0f, 0.0f), contacts[0].Raw.Position);
            Assert.AreEqual(new Vector3(3.0f, 4.0f, 0.0f), contacts[1].Raw.Position);
        }

        [Test]
        public void 入って離れた攻撃は1回だけ当たる()
        {
            var resolver = new ALHitResolver();
            // MEMO: None は候補ごとに当たるので、Exit も当たりにすると 2 回当たる
            var attacker = new FakeExtraData() { HitHistoryMode = ALHitHistoryMode.None };

            resolver.Add(new CollisionContactInfo(CollisionEventType.Trigger2DEnter, null!, null!), attacker, null);
            Assert.AreEqual(1, resolver.Resolve(0.0f, ALFaction.All).Count);
            resolver.Add(new CollisionContactInfo(CollisionEventType.Trigger2DExit, null!, null!), attacker, null);
            Assert.AreEqual(0, resolver.Resolve(0.1f, ALFaction.All).Count);
        }

        [Test]
        public void IgnoreEventsを変えると離れた通知も当たりにできる()
        {
            var resolver = new ALHitResolver() { IgnoreEvents = 0 };
            var attacker = new FakeExtraData() { HitHistoryMode = ALHitHistoryMode.None };

            Assert.IsTrue(resolver.Add(new CollisionContactInfo(CollisionEventType.Trigger2DExit, null!, null!), attacker, null));
            Assert.AreEqual(1, resolver.Resolve(0.0f, ALFaction.All).Count);
        }

        [Test]
        public void 当たり判定が持つ汎用パラメータがあればそれを写す()
        {
            var attackerProcessor = new FakeProcessor();
            var resolver = new ALHitResolver();
            // 撃った瞬間の写し: モーション値 1.5、D(3) をイベントで入れた
            var fired = new ALGeneralParam();
            fired[0].Factor = 1.5f;
            fired.EventSetMask = 1u << 3;
            var bullet = new FakeHolderExtraData() { ALProcessor = attackerProcessor, AttackerParams = fired };
            // 当たったときには、撃ったアクターは次のモーションに移っている
            attackerProcessor.GeneralParam[0].Factor = 2.0f;

            resolver.Add(Raw(), bullet, null);
            var contacts = resolver.Resolve(0.0f, ALFaction.All);

            Assert.AreEqual(1.5f, contacts[0].AttackerParams.Factor(0));
            Assert.IsTrue(contacts[0].AttackerParams.IsSetByEvent(3));

            // 持っていなければ ALProcessor の今の値
            bullet.AttackerParams = null;
            resolver.Add(Raw(), bullet, null);
            contacts = resolver.Resolve(0.1f, ALFaction.All);
            Assert.AreEqual(2.0f, contacts[0].AttackerParams.Factor(0));
            Assert.IsFalse(contacts[0].AttackerParams.IsSetByEvent(3));
        }

        [Test]
        public void EMCollisionExtraDataは写した汎用パラメータを持ちRestoreで捨てる()
        {
            var gameObject = new UnityEngine.GameObject("EMCollisionExtraData");
            try
            {
                var extraData = gameObject.AddComponent<EMCollisionExtraData>();
                var source = new ALGeneralParam();
                source[0].Factor = 1.5f;
                source.EventSetMask = 1u << 3;

                extraData.SetAttackerParams(source);
                // 写したあとに撃ったアクターのモーションが変わっても、写しは変わらない
                source.Restore();

                Assert.IsNotNull(extraData.AttackerParams);
                Assert.AreEqual(1.5f, extraData.AttackerParams![0].Factor);
                Assert.IsTrue(extraData.AttackerParams.IsSetByEvent(3));

                // プールに返したら(Restore)持たない。前に撃ったアクターの値を、次の再生に残さない
                extraData.Restore();
                Assert.IsNull(extraData.AttackerParams);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void 当たった瞬間の汎用パラメータを写す()
        {
            var attackerProcessor = new FakeProcessor();
            var receiverParams = new ALGeneralParam();
            var resolver = new ALHitResolver() { ReceiverParams = receiverParams };
            var attacker = new FakeExtraData() { ALProcessor = attackerProcessor };

            attackerProcessor.GeneralParam[0].Factor = 1.5f;
            attackerProcessor.GeneralParam[3].Value = 2.0f;
            attackerProcessor.GeneralParam[3].Delta = 1.0f;
            receiverParams[1].Factor = 0.5f;
            // D(3) はアニメーションのイベントで入れた
            attackerProcessor.GeneralParam.EventSetMask = 1u << 3;
            resolver.Add(Raw(), attacker, null);

            // 確定する前にモーションが変わって値が戻った
            attackerProcessor.GeneralParam.Restore();
            receiverParams.Restore();

            var contacts = resolver.Resolve(0.0f, ALFaction.All);
            Assert.AreEqual(1, contacts.Count);
            Assert.IsTrue(contacts[0].AttackerParams.IsValid);
            Assert.AreEqual(1.5f, contacts[0].AttackerParams.Factor(0));
            Assert.AreEqual(3.0f, contacts[0].AttackerParams.Calc(3));
            Assert.AreEqual(0.5f, contacts[0].ReceiverParams.Factor(1));
            // イベントで入れたかも、当たった瞬間のもの
            Assert.IsTrue(contacts[0].AttackerParams.IsSetByEvent(3));
            Assert.IsFalse(contacts[0].AttackerParams.IsSetByEvent(0));
            Assert.IsFalse(contacts[0].ReceiverParams.IsSetByEvent(3));

            // ダメージの情報にも入る
            var info = ALDamageInfo.FromHit(contacts[0], 1.0f);
            Assert.AreEqual(1.5f, info.AttackerParams.Factor(0));
            Assert.AreEqual(0.5f, info.ReceiverParams.Factor(1));
        }

        [Test]
        public void 写しは次のResolveまで書き換わらない()
        {
            var attackerProcessor = new FakeProcessor();
            var resolver = new ALHitResolver();
            var attacker = new FakeExtraData() { ALProcessor = attackerProcessor };

            attackerProcessor.GeneralParam[0].Factor = 1.2f;
            resolver.Add(Raw(), attacker, null);
            var first = resolver.Resolve(0.0f, ALFaction.All)[0];

            // 次の候補を写しても、前の当たりの写しはそのまま(配列が足りなくなって作り直すほど溜める)
            attackerProcessor.GeneralParam[0].Factor = 2.0f;
            for (int i = 0; i < 10; i++) resolver.Add(Raw(), attacker, null);
            Assert.AreEqual(1.2f, first.AttackerParams.Factor(0));

            var second = resolver.Resolve(1.0f, ALFaction.All);
            Assert.AreEqual(10, second.Count);
            Assert.AreEqual(2.0f, second[9].AttackerParams.Factor(0));
        }

        [Test]
        public void 写す元が無ければ写しは無い()
        {
            var resolver = new ALHitResolver();
            resolver.Add(Raw(), new FakeExtraData(), null);

            var contact = resolver.Resolve(0.0f, ALFaction.All)[0];
            Assert.IsFalse(contact.AttackerParams.IsValid);
            Assert.IsFalse(contact.ReceiverParams.IsValid);
            Assert.Throws<System.InvalidOperationException>(() => contact.AttackerParams.Factor(0));
        }

        [Test]
        public void 陣営がHostileMaskに入っていなければ当たらない()
        {
            var resolver = new ALHitResolver();
            var attacker = new FakeExtraData() { Faction = 1 };
            resolver.Add(Raw(), attacker, null);
            Assert.AreEqual(0, resolver.Resolve(0.0f, ALFaction.ToBit(0)).Count);

            resolver.Add(Raw(), attacker, null);
            Assert.AreEqual(1, resolver.Resolve(0.0f, ALFaction.ToBit(0) | ALFaction.ToBit(1)).Count);
        }

        [Test]
        public void 同じフレームに複数の部位に当たると優先度の大きい部位を1つ使う()
        {
            var resolver = new ALHitResolver();
            var attacker = new FakeExtraData() { HitHistoryMode = ALHitHistoryMode.PerActivation, SerialNumber = 10 };
            var body = new FakeExtraData() { Region = 1, Priority = 1 };
            var weak = new FakeExtraData() { Region = 3, Priority = 5, DamageMultiplier = 2.0f };
            resolver.Add(Raw(), attacker, body);
            resolver.Add(Raw(), attacker, weak);

            var contacts = resolver.Resolve(0.0f, ALFaction.All);

            Assert.AreEqual(1, contacts.Count);
            Assert.AreEqual(3, contacts[0].Region);
            Assert.AreEqual(2.0f, contacts[0].RegionMultiplier);
        }

        [Test]
        public void PerActivationで間隔があれば_出ている間に入り直しても間隔の間は当たらない()
        {
            var resolver = new ALHitResolver();
            var attacker = new FakeExtraData() { HitHistoryMode = ALHitHistoryMode.PerActivation, SerialNumber = 10, RepeatHitInterval = 1.0f };

            resolver.Add(new CollisionContactInfo(CollisionEventType.Trigger2DEnter, null!, null!), attacker, null);
            Assert.AreEqual(1, resolver.Resolve(0.0f, ALFaction.All).Count);

            // 通り抜けて(Exit は当たりにしない)また入った
            resolver.Add(new CollisionContactInfo(CollisionEventType.Trigger2DExit, null!, null!), attacker, null);
            resolver.Add(new CollisionContactInfo(CollisionEventType.Trigger2DEnter, null!, null!), attacker, null);
            Assert.AreEqual(0, resolver.Resolve(0.5f, ALFaction.All).Count);

            // 出直した(番号が変わった)ら、間隔の間でも当たる
            attacker.SerialNumber = 11;
            resolver.Add(new CollisionContactInfo(CollisionEventType.Trigger2DEnter, null!, null!), attacker, null);
            Assert.AreEqual(1, resolver.Resolve(0.6f, ALFaction.All).Count);

            // 出たまま(いつも出ている体当たりなど)でも、間隔がたてばまた当たる
            resolver.Add(new CollisionContactInfo(CollisionEventType.Trigger2DEnter, null!, null!), attacker, null);
            Assert.AreEqual(1, resolver.Resolve(1.6f, ALFaction.All).Count);
        }

        [Test]
        public void PerActivationは同じ番号では一度だけ_番号が変わるとまた当たる()
        {
            var resolver = new ALHitResolver();
            var attacker = new FakeExtraData() { HitHistoryMode = ALHitHistoryMode.PerActivation, SerialNumber = 10 };

            resolver.Add(Raw(), attacker, null);
            Assert.AreEqual(1, resolver.Resolve(0.0f, ALFaction.All).Count);

            resolver.Add(Raw(), attacker, null);
            Assert.AreEqual(0, resolver.Resolve(1.0f, ALFaction.All).Count);

            // HitBox がまた出た(番号が変わった)
            attacker.SerialNumber = 11;
            resolver.Add(Raw(), attacker, null);
            Assert.AreEqual(1, resolver.Resolve(2.0f, ALFaction.All).Count);
        }

        [Test]
        public void PerSourceは間隔をあけて当たり直す()
        {
            var resolver = new ALHitResolver();
            var attacker = new FakeExtraData() { HitHistoryMode = ALHitHistoryMode.PerSource, RepeatHitInterval = 0.5f };

            resolver.Add(Raw(), attacker, null);
            Assert.AreEqual(1, resolver.Resolve(0.0f, ALFaction.All).Count);

            // 粒が何度当たっても、間隔の間は当たらない
            attacker.SerialNumber = 99;
            resolver.Add(Raw(), attacker, null);
            resolver.Add(Raw(), attacker, null);
            Assert.AreEqual(0, resolver.Resolve(0.3f, ALFaction.All).Count);

            resolver.Add(Raw(), attacker, null);
            Assert.AreEqual(1, resolver.Resolve(0.6f, ALFaction.All).Count);
        }

        [Test]
        public void 別の攻撃は別々に当たる()
        {
            var resolver = new ALHitResolver();
            var a = new FakeExtraData() { HitHistoryMode = ALHitHistoryMode.PerSource };
            var b = new FakeExtraData() { HitHistoryMode = ALHitHistoryMode.PerSource };
            resolver.Add(Raw(), a, null);
            resolver.Add(Raw(), b, null);

            Assert.AreEqual(2, resolver.Resolve(0.0f, ALFaction.All).Count);
        }

        [Test]
        public void 部位の倍率が0以下なら1とみなす()
        {
            var contact = new ALHitContact() { HurtBox = new FakeExtraData() { DamageMultiplier = 0.0f } };
            Assert.AreEqual(1.0f, contact.RegionMultiplier);
            Assert.AreEqual(1.0f, new ALHitContact().RegionMultiplier);
        }

        [Test]
        public void ヒット履歴の古い記録を捨てる()
        {
            var history = new ALHitHistory();
            history.Mark(1, 0.0f);
            history.Mark(2, 10.0f);

            history.Prune(now: 15.0f, keepTime: 10.0f);

            Assert.AreEqual(1, history.Count);
            Assert.IsTrue(history.CanHit(1, 0.0f, 15.0f));
            Assert.IsFalse(history.CanHit(2, 0.0f, 15.0f));
        }

        [Test]
        public void 当たりのダメージ情報に攻撃と部位が入る()
        {
            var processor = new FakeProcessor();
            var attacker = new FakeExtraData() { AttackId = 2001, ALProcessor = processor };
            var resolver = new ALHitResolver();
            resolver.Add(Raw(), attacker, new FakeExtraData() { Region = 2, DamageMultiplier = 1.5f });
            var contact = resolver.Resolve(0.0f, ALFaction.All)[0];

            var info = ALDamageInfo.FromHit(contact, 3.0f);

            Assert.AreEqual(ALDamageKind.Hit, info.Kind);
            Assert.AreEqual(3.0f, info.Value);
            Assert.AreEqual(2001, info.AttackId);
            Assert.AreSame(attacker, info.Source);
            Assert.AreSame(processor, info.AttackerProcessor);
            Assert.AreEqual(2, info.Region);
            Assert.AreEqual(1.5f, info.RegionMultiplier);
        }

        [Test]
        public void 攻撃した側の値は当たったときのものを使う()
        {
            var processor = new FakeProcessor();
            var attacker = new FakeExtraData()
            {
                Faction = 1, AttackId = 2001, ALProcessor = processor,
                HitHistoryMode = ALHitHistoryMode.PerActivation, SerialNumber = 10,
            };
            var resolver = new ALHitResolver();
            resolver.Add(Raw(), attacker, null);

            // 確定する前に、攻撃が元に戻った・弾がプールに戻って中身が消えた
            attacker.Faction = 0;
            attacker.AttackId = 0;
            attacker.ALProcessor = null;
            attacker.HitHistoryMode = ALHitHistoryMode.None;
            attacker.SerialNumber = 0;

            var contacts = resolver.Resolve(0.0f, ALFaction.ToBit(1));
            Assert.AreEqual(1, contacts.Count);
            Assert.AreEqual(2001, contacts[0].AttackId);
            Assert.AreSame(processor, contacts[0].AttackerProcessor);

            // 当たりの記録も、当たったときの設定(PerActivation・番号 10)で付いている
            resolver.Add(Raw(), new FakeExtraData() { Faction = 1, HitHistoryMode = ALHitHistoryMode.PerActivation, SerialNumber = 10 }, null);
            Assert.AreEqual(0, resolver.Resolve(1.0f, ALFaction.ToBit(1)).Count);
        }

        [Test]
        public void 当たらないと分かっている候補は足すときに捨てる()
        {
            var resolver = new ALHitResolver() { HostileMask = ALFaction.ToBit(0) };

            // 陣営が当たらない
            Assert.IsFalse(resolver.Add(Raw(), new FakeExtraData() { Faction = 1, ALProcessor = new FakeProcessor() }, null));
            Assert.AreEqual(0, resolver.PendingCount);

            // 当たり直さない攻撃(間隔 0)で、もう当たっている
            var attacker = new FakeExtraData() { HitHistoryMode = ALHitHistoryMode.PerActivation, SerialNumber = 10 };
            Assert.IsTrue(resolver.Add(Raw(), attacker, null));
            Assert.AreEqual(1, resolver.Resolve(0.0f, ALFaction.All).Count);
            Assert.IsFalse(resolver.Add(Raw(), attacker, null));
            Assert.AreEqual(0, resolver.PendingCount);

            // 間隔のある攻撃は、確定するときに決める(足すときは捨てない)
            var repeat = new FakeExtraData() { HitHistoryMode = ALHitHistoryMode.PerSource, RepeatHitInterval = 1.0f };
            Assert.IsTrue(resolver.Add(Raw(), repeat, null));
            Assert.AreEqual(1, resolver.Resolve(0.0f, ALFaction.All).Count);
            Assert.IsTrue(resolver.Add(Raw(), repeat, null));
        }

        [Test]
        public void 確定したあとは候補が残らない()
        {
            var resolver = new ALHitResolver();
            resolver.Add(Raw(), new FakeExtraData(), null);
            resolver.Resolve(0.0f, ALFaction.All);
            Assert.AreEqual(0, resolver.PendingCount);
        }
    }
}
#nullable restore
