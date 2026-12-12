using System.Collections.Generic;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using UnityEngine;

namespace SurvivalLog.RedAlertTowers;

/// <summary>
/// 全场单位与光棱塔的共享帧/时间缓存：每 0.15~0.25 秒（且同一帧内至多一次）遍历一次
/// BattleLogicWorld._AgentManager.GetAllAgent()，把活丧尸与在场光棱塔及其逻辑位置提取到纯托管列表，
/// 供 TeslaCoilFx / PrismTowerFx 待机警戒扫描与 PrismForward 索敌/支援选网共同消费，避免每塔每帧重复全表扫与跨 IL2CPP 封送。
/// </summary>
internal static class TowerWorldCache
{
    internal static readonly List<Zombie> LiveZombies = new();
    internal static readonly List<Vector3> ZombiePos = new();
    internal static readonly List<Furniture> PrismTowers = new();
    internal static readonly List<Vector3> PrismPos = new();

    private static string _worldKey;
    private static int _lastFrame = -1;
    private static float _lastTime = -999f;

    internal static void EnsureFresh(float maxAge = 0.25f)
    {
        if (!BaseSingleton<BattleLogicWorld>.IsInstanceCreated)
        {
            Clear();
            return;
        }
        var wk = WorldGeneration.Key;
        if (wk != _worldKey)
        {
            _worldKey = wk;
            _lastFrame = -1;
            _lastTime = -999f;
            Clear();
        }
        var frame = Time.frameCount;
        var now = Time.unscaledTime;
        if (frame == _lastFrame || now - _lastTime < maxAge) return;
        _lastFrame = frame;
        _lastTime = now;
        Clear();

        var all = BaseSingleton<BattleLogicWorld>.Instance?._AgentManager?.GetAllAgent();
        if (all == null) return;
        for (var i = 0; i < all.Count; i++)
        {
            try
            {
                var a = all[i];
                if (a == null || a.IsDead) continue;
                var z = a.TryCast<Zombie>();
                if (z != null)
                {
                    var tc = TeslaCoilFx.GetComp<TransformComponent>(z);
                    if (tc != null)
                    {
                        LiveZombies.Add(z);
                        ZombiePos.Add(tc.Position);
                    }
                    continue;
                }
                var f = a.TryCast<Furniture>();
                if (f != null && f.AgentConfigId == PrismTower.Id)
                {
                    var tc = TeslaCoilFx.GetComp<TransformComponent>(f);
                    if (tc != null)
                    {
                        PrismTowers.Add(f);
                        PrismPos.Add(tc.Position);
                    }
                }
            }
            catch { }
        }
    }

    internal static bool HasZombieInRange(Vector3 origin, float range, float maxAge = 0.25f)
    {
        EnsureFresh(maxAge);
        var r2 = range * range;
        var ox = origin.x;
        var oz = origin.z;
        for (var i = 0; i < ZombiePos.Count; i++)
        {
            var p = ZombiePos[i];
            var dx = p.x - ox;
            var dz = p.z - oz;
            if (dx * dx + dz * dz <= r2) return true;
        }
        return false;
    }

    private static void Clear()
    {
        LiveZombies.Clear();
        ZombiePos.Clear();
        PrismTowers.Clear();
        PrismPos.Clear();
    }
}
