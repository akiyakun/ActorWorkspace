#nullable enable
using System.Collections.Generic;
using UnityEngine;
using afl;

namespace ActorWorkspace.ArcaneLedger
{
    // 当たり判定の通知が位置を持たない(トリガーなど)ときの、当たった位置の計算(ALHurtBoxBehaviour が使う)
    public static class ALHitPosition
    {
        // 通知が当たった位置(CollisionContactInfo.Position)を持っているか
        // MEMO: 位置が 0 かどうかでは見分けない(原点で当たることもあるため)
        public static bool HasPosition(CollisionEventType eventType) => (eventType & CollisionEventType.ShurikenAtPosition) != 0;

        // 攻撃と HurtBox の範囲が重なるところの真ん中(XY)。HurtBox が複数なら、重なりがいちばん大きいもの
        // 重ならないとき・攻撃の範囲が分からないときは最初の HurtBox の中心、HurtBox が無いときは攻撃の中心、どちらも無ければ fallback
        public static Vector3 Calc(Bounds? attack, List<Bounds> hurtBoxes, Vector3 fallback)
        {
            int count = hurtBoxes.Count;
            if (count == 0) return attack?.center ?? fallback;

            var position = hurtBoxes[0].center;
            if (attack == null) return position;

            var attackMin = attack.Value.min;
            var attackMax = attack.Value.max;
            float maxArea = -1.0f;
            for (int i = 0; i < count; i++)
            {
                var hurtBox = hurtBoxes[i];
                var min = Vector2.Max(attackMin, hurtBox.min);
                var max = Vector2.Min(attackMax, hurtBox.max);
                if (min.x > max.x || min.y > max.y) continue;

                float area = (max.x - min.x) * (max.y - min.y);
                if (area <= maxArea) continue;
                maxArea = area;
                position = new Vector3((min.x + max.x) * 0.5f, (min.y + max.y) * 0.5f, hurtBox.center.z);
            }
            return position;
        }
    }
}
#nullable restore
