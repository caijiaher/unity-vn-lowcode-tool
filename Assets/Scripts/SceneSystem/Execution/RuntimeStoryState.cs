using System;
using System.Collections.Generic;

namespace VisualNovelTool.Runtime.Scenes.Execution
{
    /// <summary>
    /// 运行时剧情状态容器。
    /// 用途：统一承载布尔、整数、字符串变量，并记录当前预览过程中的场景访问状态。
    /// 约束：当前仅在单次预览会话内生效，不会自动持久化回项目配置。
    /// </summary>
    [Serializable]
    public sealed class RuntimeStoryState
    {
        /// <summary>
        /// 布尔变量表。
        /// 用途：承载路线开关、是否访问过等 true/false 状态。
        /// </summary>
        private readonly Dictionary<string, bool> boolVariables =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 整数变量表。
        /// 用途：承载访问次数、计数器、数值条件等整型状态。
        /// </summary>
        private readonly Dictionary<string, int> intVariables =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 字符串变量表。
        /// 用途：承载当前场景、上一场景、角色标识等字符串状态。
        /// </summary>
        private readonly Dictionary<string, string> stringVariables =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 当前场景 ID。
        /// 影响：每次进入新场景都会刷新，并同步写入字符串变量表。
        /// </summary>
        public string CurrentSceneId { get; private set; } = string.Empty;

        /// <summary>
        /// 上一个场景 ID。
        /// 用途：为条件表达式提供“从哪个场景进入当前场景”的判断依据。
        /// </summary>
        public string PreviousSceneId { get; private set; } = string.Empty;

        /// <summary>
        /// 当前调用深度。
        /// 用途：区分顶层场景执行与子场景调用链。
        /// </summary>
        public int CurrentCallDepth { get; private set; }

        /// <summary>
        /// 进入场景时刷新内建变量。
        /// 用途：把当前场景、上个场景、调用深度和访问次数同步进统一变量表。
        /// </summary>
        public void EnterScene(string sceneId, int callDepth)
        {
            string normalizedSceneId = string.IsNullOrWhiteSpace(sceneId) ? string.Empty : sceneId.Trim();

            PreviousSceneId = CurrentSceneId;
            CurrentSceneId = normalizedSceneId;
            CurrentCallDepth = Math.Max(0, callDepth);

            SetString("scene.previousId", PreviousSceneId);
            SetString("scene.currentId", CurrentSceneId);
            SetInt("scene.callDepth", CurrentCallDepth);

            if (!string.IsNullOrWhiteSpace(CurrentSceneId))
            {
                string visitedKey = $"scene.visited.{CurrentSceneId}";
                string visitCountKey = $"scene.visitCount.{CurrentSceneId}";

                SetBool(visitedKey, true);
                SetInt(visitCountKey, GetInt(visitCountKey) + 1);
            }
        }

        /// <summary>
        /// 设置布尔变量。
        /// 用途：供后续功能执行器写入剧情标志位。
        /// </summary>
        public void SetBool(string key, bool value)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            boolVariables[NormalizeKey(key)] = value;
        }

        /// <summary>
        /// 读取布尔变量。
        /// 约束：变量不存在时返回 false，避免条件求值阶段抛异常。
        /// </summary>
        public bool GetBool(string key)
        {
            return !string.IsNullOrWhiteSpace(key)
                   && boolVariables.TryGetValue(NormalizeKey(key), out bool value)
                   && value;
        }

        /// <summary>
        /// 设置整数变量。
        /// 用途：供后续功能执行器写入计数、数值进度等状态。
        /// </summary>
        public void SetInt(string key, int value)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            intVariables[NormalizeKey(key)] = value;
        }

        /// <summary>
        /// 读取整数变量。
        /// 约束：变量不存在时返回 0，便于条件表达式直接比较。
        /// </summary>
        public int GetInt(string key)
        {
            return !string.IsNullOrWhiteSpace(key)
                   && intVariables.TryGetValue(NormalizeKey(key), out int value)
                ? value
                : 0;
        }

        /// <summary>
        /// 设置字符串变量。
        /// 用途：供执行器记录当前角色、当前分支标识等文本状态。
        /// </summary>
        public void SetString(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            stringVariables[NormalizeKey(key)] = value?.Trim() ?? string.Empty;
        }

        /// <summary>
        /// 读取字符串变量。
        /// 约束：变量不存在时返回空字符串，避免条件求值空引用。
        /// </summary>
        public string GetString(string key)
        {
            return !string.IsNullOrWhiteSpace(key)
                   && stringVariables.TryGetValue(NormalizeKey(key), out string value)
                ? value ?? string.Empty
                : string.Empty;
        }

        /// <summary>
        /// 规范化变量键名。
        /// 用途：统一去掉首尾空白，避免同名变量因为输入格式不同而被视为两个键。
        /// </summary>
        /// <summary>
        /// 创建运行时状态快照。
        /// 用途：把当前会话内的布尔、整数、字符串变量整理成可序列化结构，供“读取游戏”写入项目级自动存档。
        /// 约束：输出结果会按键名排序，便于创作者直接阅读 JSON 并降低重复保存时的无意义 diff。
        /// </summary>
        public RuntimeStoryStateSnapshot CreateSnapshot()
        {
            return new RuntimeStoryStateSnapshot
            {
                currentSceneId = CurrentSceneId,
                previousSceneId = PreviousSceneId,
                currentCallDepth = CurrentCallDepth,
                boolVariables = CreateBoolVariableEntries(),
                intVariables = CreateIntVariableEntries(),
                stringVariables = CreateStringVariableEntries()
            };
        }

        /// <summary>
        /// 恢复运行时状态快照。
        /// 用途：在“读取游戏”开始执行前先恢复变量，再由场景执行链进入目标场景补齐本次继续所需的内建状态。
        /// 约束：P0 只用于恢复顶层场景入口，不负责恢复 CallScene 的完整调用栈。
        /// </summary>
        public void RestoreSnapshot(RuntimeStoryStateSnapshot snapshot)
        {
            ResetState();

            if (snapshot == null)
            {
                return;
            }

            CurrentSceneId = snapshot.currentSceneId?.Trim() ?? string.Empty;
            PreviousSceneId = snapshot.previousSceneId?.Trim() ?? string.Empty;
            CurrentCallDepth = Math.Max(0, snapshot.currentCallDepth);

            if (snapshot.boolVariables != null)
            {
                for (int i = 0; i < snapshot.boolVariables.Count; i++)
                {
                    RuntimeBoolVariableEntry entry = snapshot.boolVariables[i];
                    if (entry == null || string.IsNullOrWhiteSpace(entry.key))
                    {
                        continue;
                    }

                    boolVariables[NormalizeKey(entry.key)] = entry.value;
                }
            }

            if (snapshot.intVariables != null)
            {
                for (int i = 0; i < snapshot.intVariables.Count; i++)
                {
                    RuntimeIntVariableEntry entry = snapshot.intVariables[i];
                    if (entry == null || string.IsNullOrWhiteSpace(entry.key))
                    {
                        continue;
                    }

                    intVariables[NormalizeKey(entry.key)] = entry.value;
                }
            }

            if (snapshot.stringVariables != null)
            {
                for (int i = 0; i < snapshot.stringVariables.Count; i++)
                {
                    RuntimeStringVariableEntry entry = snapshot.stringVariables[i];
                    if (entry == null || string.IsNullOrWhiteSpace(entry.key))
                    {
                        continue;
                    }

                    stringVariables[NormalizeKey(entry.key)] = entry.value?.Trim() ?? string.Empty;
                }
            }

            // 恢复完成后重新写回场景内建变量，确保后续条件表达式读取到的是一致状态。
            SetString("scene.previousId", PreviousSceneId);
            SetString("scene.currentId", CurrentSceneId);
            SetInt("scene.callDepth", CurrentCallDepth);
        }

        /// <summary>
        /// 用途：在导入快照前清空上一轮会话状态，避免旧变量残留到新的读档结果里。
        /// </summary>
        private void ResetState()
        {
            boolVariables.Clear();
            intVariables.Clear();
            stringVariables.Clear();
            CurrentSceneId = string.Empty;
            PreviousSceneId = string.Empty;
            CurrentCallDepth = 0;
        }

        /// <summary>
        /// 用途：把布尔变量稳定转换为已排序列表，保证自动存档内容更可读且结果可预测。
        /// </summary>
        private List<RuntimeBoolVariableEntry> CreateBoolVariableEntries()
        {
            List<RuntimeBoolVariableEntry> entries = new List<RuntimeBoolVariableEntry>();
            List<string> keys = new List<string>(boolVariables.Keys);
            keys.Sort(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                entries.Add(new RuntimeBoolVariableEntry
                {
                    key = key,
                    value = boolVariables[key]
                });
            }

            return entries;
        }

        /// <summary>
        /// 用途：把整数变量稳定转换为已排序列表，避免同一状态多次保存时字段顺序抖动。
        /// </summary>
        private List<RuntimeIntVariableEntry> CreateIntVariableEntries()
        {
            List<RuntimeIntVariableEntry> entries = new List<RuntimeIntVariableEntry>();
            List<string> keys = new List<string>(intVariables.Keys);
            keys.Sort(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                entries.Add(new RuntimeIntVariableEntry
                {
                    key = key,
                    value = intVariables[key]
                });
            }

            return entries;
        }

        /// <summary>
        /// 用途：把字符串变量稳定转换为已排序列表，方便人工检查存档里的场景与文本状态。
        /// </summary>
        private List<RuntimeStringVariableEntry> CreateStringVariableEntries()
        {
            List<RuntimeStringVariableEntry> entries = new List<RuntimeStringVariableEntry>();
            List<string> keys = new List<string>(stringVariables.Keys);
            keys.Sort(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                entries.Add(new RuntimeStringVariableEntry
                {
                    key = key,
                    value = stringVariables[key]
                });
            }

            return entries;
        }

        private static string NormalizeKey(string key)
        {
            return key.Trim();
        }
    }
}
