using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Fusion;
using UnityEngine;

namespace KTS
{
    // 개발용 로컬 프로필. 실제 서비스에서는 인증 서버 ID와 서버 저장소로 교체한다.
    internal static class ExperienceStore
    {
        internal static byte[] LocalToken()
        {
            const string key = "HauntedMovers.TestProfile";
            if (!Guid.TryParse(PlayerPrefs.GetString(key, ""), out var id))
            {
                id = Guid.NewGuid();
                PlayerPrefs.SetString(key, id.ToString("N"));
                PlayerPrefs.Save();
            }
            return id.ToByteArray();
        }

        internal sealed class Account
        {
            internal string id;
            internal int total, team, personal;
            internal PlayerStatus player;
            internal bool temporary;
        }

        private static readonly ConditionalWeakTable<NetworkRunner, Dictionary<string, Account>> sessions = new();
        private static string Key(string id) => "HauntedMovers.TestXP." + id;

        internal static Account Join(PlayerStatus player)
        {
            var runner = player.Runner;
            var token = player.HasInputAuthority ? LocalToken() : runner.GetPlayerConnectionToken(player.Object.InputAuthority);
            bool temporary = token == null || token.Length != 16;
            if (temporary) token = Guid.NewGuid().ToByteArray();
            using var sha = SHA256.Create();
            string id = BitConverter.ToString(sha.ComputeHash(token)).Replace("-", "");
            var accounts = sessions.GetOrCreateValue(runner);
            if (accounts.TryGetValue(id, out var previous) && previous.player != null &&
                previous.player.Object != null && previous.player.Object.IsValid)
            {
                // 같은 PC에서 여러 창을 연 경우 다른 플레이어의 기록을 공유하지 않는다.
                temporary = true;
                id = Guid.NewGuid().ToString("N");
                Debug.LogWarning("[XP] 프로필 중복 접속. 두 번째 연결에는 임시 프로필을 사용합니다.");
            }
            if (!accounts.TryGetValue(id, out var account))
            {
                account = new Account { id = id, temporary = temporary, total = Mathf.Max(0, PlayerPrefs.GetInt(Key(id), 0)) };
                accounts.Add(id, account);
            }
            account.player = player;
            return account;
        }

        internal static Account Credit(NetworkRunner runner, string id, int team, int personal)
        {
            var a = sessions.GetOrCreateValue(runner)[id];
            a.team += team;
            a.personal += personal;
            a.total = (int)Math.Min(int.MaxValue, (long)a.total + team + personal);
            if (!a.temporary) PlayerPrefs.SetInt(Key(id), a.total);
            if (a.player != null && a.player.Object != null && a.player.Object.IsValid && a.player.ExperienceId == id)
                a.player.SyncExperience(a);
            return a;
        }
    }
}
