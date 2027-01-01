using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;

namespace JumpJumpJumpJump.Networking
{
    // 각 플레이어의 프로필에 클리어한 스테이지 ID만 저장합니다.
    internal sealed class StageProgressStore
    {
        [Serializable]
        private sealed class SaveData
        {
            public int version = 1;
            public string[] clearedStageIds = Array.Empty<string>();
        }

        private readonly string path;
        private readonly string legacyPath;
        private readonly string mutexName;
        private HashSet<string> clearedStages = new(StringComparer.Ordinal);

        internal StageProgressStore(string savePath, string previousSavePath = null)
        {
            path = savePath;
            legacyPath = previousSavePath;
            using var hash = SHA256.Create();
            mutexName = "JumpX4.StageProgress." + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(path)));
            try
            {
                clearedStages = ReadProgress();
                if (!File.Exists(path) && File.Exists(legacyPath))
                {
                    // 기존 기록은 처음 한 번만 옮기고 이전 파일은 보관합니다.
                    WithWriteLock(() =>
                    {
                        clearedStages = ReadProgress();
                        if (!File.Exists(path)) WriteProgress(clearedStages);
                    });
                }
            }
            catch (Exception exception) when (IsSaveError(exception)) { Warn(exception); }
        }

        internal bool HasCleared(string stageId) => clearedStages.Contains(stageId);

        // 같은 프로필의 여러 테스트 인스턴스가 저장해도 직전에 쓴 진행도를 덮어쓰지 않습니다.
        internal bool TryRecordClear(string stageId)
        {
            try
            {
                WithWriteLock(() =>
                {
                    var updated = ReadProgress();
                    if (updated.Add(stageId) || !File.Exists(path)) WriteProgress(updated);
                    clearedStages = updated;
                });

                return true;
            }
            catch (Exception exception) when (IsSaveError(exception))
            {
                Warn(exception);
                return false;
            }
        }

        // 이전 파일을 옮기는 작업과 새 클리어 저장이 동시에 같은 파일을 쓰지 않게 합니다.
        private void WithWriteLock(Action write)
        {
            using var mutex = new Mutex(false, mutexName);
            try
            {
                if (!mutex.WaitOne(500)) throw new IOException("클리어 기록 쓰기 대기 시간이 초과되었습니다.");
            }
            catch (AbandonedMutexException)
            {
                // 이전 프로세스가 닫혔으면 마지막으로 교체에 성공한 파일을 사용합니다.
            }

            try { write(); }
            finally { mutex.ReleaseMutex(); }
        }

        private HashSet<string> ReadProgress()
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            string sourcePath = File.Exists(path) ? path : legacyPath;
            if (!File.Exists(sourcePath)) return result;
            var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(sourcePath));
            if (data == null || data.version != 1 || data.clearedStageIds == null)
                throw new IOException("클리어 기록의 형식이나 버전을 읽을 수 없습니다.");
            foreach (string id in data.clearedStageIds)
            {
                if (string.IsNullOrWhiteSpace(id)) continue;
                // B-5에서 D-4로 이동한 브레인 테스트의 기존 클리어 기록을 유지한다.
                result.Add(id == "CB_S05_BrainTest" ? "CD_S04_BrainTest" : id);
            }
            return result;
        }

        // 임시 파일을 다 쓴 뒤 바꿔서 중간에 종료되어도 이전 기록을 읽을 수 있게 합니다.
        private void WriteProgress(HashSet<string> stages)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var ids = new string[stages.Count];
            stages.CopyTo(ids);
            Array.Sort(ids, StringComparer.Ordinal);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonUtility.ToJson(new SaveData { clearedStageIds = ids }, true));
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }

        private static bool IsSaveError(Exception exception) => exception is IOException
            || exception is UnauthorizedAccessException || exception is ArgumentException;

        private void Warn(Exception exception)
            => Debug.LogWarning($"스테이지 클리어 기록 처리 실패 ({path}): {exception.Message}");
    }
}
