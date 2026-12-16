#nullable enable
using System.Collections.Generic;
using ActorWorkspace.EventCommand;
using NUnit.Framework;

namespace ActorWorkspace.ArcaneLedger.Tests
{
    // AWEventCommandId の値が変わっていないかのテスト
    // 値はシーン・プレハブ(EventCommandStep.CommandId など)に数値で保存されるので、変わると保存済みのコマンドが別のコマンドを指してしまう(2026-12-16 にすべての値を明記した)
    // コマンドを足したら、下の表にも足す(既存の行の値は変えない。消したコマンドの値は使い回さない。区分の印 _ImmediateBegin・_ImmediateEnd・_End は保存されないので、動かしたら表も直してよい)
    [TestFixture]
    public class AWEventCommandIdTests
    {
        static readonly Dictionary<string, int> ExpectedValues = new()
        {
            { "_Begin", -2000 },
            { "AddToActorPool", -1999 },
            { "SpawnActor", -1998 },
            { "SpawnActorAsync", -1997 },
            { "DespawnActor", -1996 },
            { "_ImmediateBegin", -1100 },
            { "_ImmediateEnd", -1099 },
            { "_End", -1000 },
        };

        [Test]
        public void 値が表と同じ()
        {
            foreach (var pair in ExpectedValues)
            {
                Assert.That(System.Enum.TryParse(pair.Key, out AWEventCommandId value), Is.True, $"{pair.Key} がありません(コマンドを消したときは、この表の行も消し、値は使い回さない)");
                Assert.That((int)value, Is.EqualTo(pair.Value), $"{pair.Key} の値が変わっています");
            }
        }

        [Test]
        public void 表に無いメンバーが無い()
        {
            foreach (var name in System.Enum.GetNames(typeof(AWEventCommandId)))
            {
                Assert.That(ExpectedValues.ContainsKey(name), Is.True, $"{name} が表にありません。値を明記して、この表にも足してください");
            }
        }

        // MEMO: 値を明記するようにしたので、同じ値を 2 つのメンバーに書けてしまう(コンパイルは通る)。表にも同じ値を書くと上の 2 つでは見つからない
        [Test]
        public void 値が重ならず_コマンドは担当範囲に入っている()
        {
            var names = new Dictionary<int, string>();
            foreach (var name in System.Enum.GetNames(typeof(AWEventCommandId)))
            {
                var value = (int)System.Enum.Parse(typeof(AWEventCommandId), name);
                Assert.That(names.TryGetValue(value, out var other), Is.False, $"{name} と {other} が同じ値({value})です");
                names.Add(value, name);

                // 区分の印(_ で始まる)はコマンドではない
                if (name.StartsWith("_")) continue;
                Assert.That(value, Is.GreaterThan((int)AWEventCommandId._Begin).And.LessThan((int)AWEventCommandId._End), $"{name} がファクトリーの担当範囲(_Begin〜_End)の外です");
            }

            // AWEventCommandFactory(_Begin〜_End の手前まで)と CoreEventCommandFactory(CoreEventCommandId._Begin から)の担当範囲が重ならない
            Assert.That((int)AWEventCommandId._End, Is.LessThanOrEqualTo((int)afl.EventDirector.CoreEventCommandId._Begin), "_End が CoreEventCommandId._Begin を越えています");
        }
    }
}
#nullable restore
