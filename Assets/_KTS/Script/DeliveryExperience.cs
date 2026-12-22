using System;
using System.Collections.Generic;
using System.Linq;
using Fusion;
using UnityEngine;

namespace KTS
{
    [Serializable]
    public sealed class DeliveryExperience
    {
        [Min(0)] public int smallXP = 30, mediumXP = 60, largeXP = 120;
        [Min(0)] public int teamWeight = 40, personalWeight = 60;
        [Min(0)] public int insideWeight = 80, outsideWeight = 20;
        public bool debugExperience;

        internal sealed class Shipment
        {
            internal readonly List<Entry> entries = new();
            internal readonly HashSet<string> team = new();
            internal bool paid;
            internal readonly Dictionary<string, (int team, int personal)> awards = new();
        }

        internal sealed class Entry
        {
            internal string name;
            internal int budget;
            internal bool[] exists;
            internal Dictionary<string, double>[] meters;
        }

        internal Shipment Capture(NetworkRunner runner, IEnumerable<CarryableItem> items)
        {
            var shipment = new Shipment();
            foreach (var player in runner.ActivePlayers)
                if (runner.TryGetPlayerObject(player, out var obj) && obj != null &&
                    obj.TryGetComponent(out PlayerStatus status) && status.ExperienceId != null)
                    shipment.team.Add(status.ExperienceId);

            foreach (var item in items)
            {
                if (item == null || !item.HasStateAuthority || item.Progress.delivered) continue;
                if (item.Container)
                {
                    foreach (var entry in item.Container.contents)
                        AddItem(entry.name, smallXP, entry.progress);
                    continue;
                }
                int xp = item.Size == ItemSize.Large ? largeXP : item.Size == ItemSize.Medium ? mediumXP : smallXP;
                AddItem(item.ItemName, xp, item.Progress);
            }

            void AddItem(string name, int xp, CarryProgress p)
            {
                if (p.delivered) return;
                p.delivered = true;
                shipment.entries.Add(new Entry {
                    name = name, budget = Math.Max(0, xp),
                    exists = p.valid ? (bool[])p.exists.Clone() : new bool[2],
                    meters = p.meters.Select(m => new Dictionary<string, double>(m)).ToArray()
                });
            }
            return shipment;
        }

        // 배송 단위로 소수 몫을 합산한 뒤 남은 정수만 최대 잔여 방식으로 배분한다.
        internal static Dictionary<string, int> Allocate(Dictionary<string, double> shares, int limit)
        {
            var result = shares.ToDictionary(x => x.Key, x => (int)Math.Floor(x.Value));
            int count = Math.Min(limit, (int)Math.Floor(shares.Values.Sum() + 1e-7)) - result.Values.Sum();
            foreach (var id in shares.Keys.OrderByDescending(k => shares[k] - result[k]).ThenBy(k => k, StringComparer.Ordinal).Take(count))
                result[id]++;
            return result;
        }

        internal void Commit(NetworkRunner runner, Shipment shipment)
        {
            if (!runner.IsServer || shipment.paid || shipment.entries.Count == 0) return;
            shipment.paid = true;
            var common = shipment.team.ToDictionary(id => id, _ => 0d);
            var personal = new Dictionary<string, double>();
            int total = 0;
            double weights = Math.Max(0, teamWeight) + (double)Math.Max(0, personalWeight);
            if (weights <= 0) { Debug.LogError("[XP] 팀과 개인 가중치가 모두 0입니다."); return; }
            foreach (var item in shipment.entries)
            {
                total += item.budget;
                double team = item.budget * (double)Math.Max(0, teamWeight) / weights;
                foreach (var id in shipment.team) common[id] += team / shipment.team.Count;
                double inside = item.exists[0] ? Math.Max(0, insideWeight) : 0;
                double outside = item.exists[1] ? Math.Max(0, outsideWeight) : 0;
                if (debugExperience) MonoBehaviour.print($"[XP] {item.name} 기본 {item.budget} XP");
                if (inside + outside <= 0)
                    Debug.LogWarning($"[XP] {item.name} 사용 가능한 경로 또는 구간 가중치가 없어 팀 XP만 지급합니다.");
                for (int j = 0; j < 2; j++)
                {
                    var scores = item.meters[j];
                    double distance = scores.Values.Sum();
                    double weight = j == 0 ? inside : outside;
                    if (distance <= 0 || weight <= 0) continue;
                    double pool = (item.budget - team) * weight / (inside + outside);
                    foreach (var pair in scores)
                    {
                        personal.TryGetValue(pair.Key, out double before);
                        personal[pair.Key] = before + pool * pair.Value / distance;
                    }
                }
                if (debugExperience)
                {
                    foreach (string id in shipment.team.Union(item.meters[0].Keys).Union(item.meters[1].Keys))
                    {
                        item.meters[0].TryGetValue(id, out double x);
                        item.meters[1].TryGetValue(id, out double y);
                        MonoBehaviour.print($"[XP] {item.name} {id.Substring(0,8)} 내부 {x:F3}m 외부 {y:F3}m");
                    }
                }
            }
            var teamXP = Allocate(common, total);
            var personalXP = Allocate(personal, total - teamXP.Values.Sum());
            foreach (string id in teamXP.Keys.Union(personalXP.Keys))
            {
                teamXP.TryGetValue(id, out int t);
                personalXP.TryGetValue(id, out int p);
                var account = ExperienceStore.Credit(runner, id, t, p);
                shipment.awards[id] = (t, p);
                string player = account.player != null && account.player.Object != null && account.player.Object.IsValid
                    ? account.player.Object.InputAuthority.ToString() : "접속 종료";
                if (debugExperience) MonoBehaviour.print($"[XP] {player} ({id.Substring(0,8)}) 팀 {t} 개인 {p} 최종 {t+p} 누적 {account.total}");
            }
            PlayerPrefs.Save();
        }
    }
}
