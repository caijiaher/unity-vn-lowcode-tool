using System;
using System.Collections.Generic;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Projects;
using VisualNovelTool.Runtime.Scenes;

namespace VisualNovelTool.Runtime.Scenes.Execution
{
    /// <summary>
    /// 布尔变量存档项。
    /// 用途：把运行时布尔变量转成稳定的可序列化列表，避免直接落盘 Dictionary 带来兼容性波动。
    /// </summary>
    [Serializable]
    public sealed class RuntimeBoolVariableEntry
    {
        // 变量键名必须与 RuntimeStoryState 中的规范化结果保持一致，才能在读档时正确写回。
        public string key;

        // 变量值用于恢复 true/false 状态。
        public bool value;
    }

    /// <summary>
    /// 整数变量存档项。
    /// 用途：持久化访问计数、数值状态和流程计数器。
    /// </summary>
    [Serializable]
    public sealed class RuntimeIntVariableEntry
    {
        // 变量键名用于恢复整数状态。
        public string key;

        // 变量值用于恢复数值状态。
        public int value;
    }

    /// <summary>
    /// 字符串变量存档项。
    /// 用途：持久化当前场景、上一个场景和其他文本型运行时状态。
    /// </summary>
    [Serializable]
    public sealed class RuntimeStringVariableEntry
    {
        // 变量键名用于恢复字符串状态。
        public string key;

        // 变量值允许为空字符串，但不应为 null。
        public string value;
    }

    /// <summary>
    /// 场景执行检查点帧。
    /// 用途：描述当前恢复链上每一层场景应从哪个功能索引继续，以及父场景是否正等待子场景返回。
    /// </summary>
    [Serializable]
    public sealed class RuntimeSceneCheckpointFrame
    {
        // 场景 ID 用于恢复时按 sceneId 精确定位目标场景配置。
        public string sceneId;

        // 场景名称只用于提高存档文件可读性。
        public string sceneName;

        // 调用深度用于重建 CallScene 链。
        public int callDepth;

        // 功能索引表示该层场景应从哪个排序后功能继续执行。
        public int featureIndex;

        // 功能 ID 仅用于可读性和排查问题，不作为恢复的唯一依据。
        public string featureId;

        // 恢复令牌用于描述功能内部的细粒度恢复点，例如“分支选项已展开但尚未选择”。
        public string resumeToken;

        // 待调用子场景 ID 用于恢复被 CallScene 挂起的父场景。
        public string pendingCalledSceneId;

        /// <summary>
        /// 用途：创建当前检查点帧的深拷贝，避免执行态临时修改直接污染已落盘数据。
        /// </summary>
        public RuntimeSceneCheckpointFrame Clone()
        {
            return new RuntimeSceneCheckpointFrame
            {
                sceneId = sceneId?.Trim() ?? string.Empty,
                sceneName = sceneName?.Trim() ?? string.Empty,
                callDepth = Math.Max(0, callDepth),
                featureIndex = Math.Max(0, featureIndex),
                featureId = featureId?.Trim() ?? string.Empty,
                resumeToken = resumeToken?.Trim() ?? string.Empty,
                pendingCalledSceneId = pendingCalledSceneId?.Trim() ?? string.Empty
            };
        }

        /// <summary>
        /// 用途：校验检查点帧是否具备最小恢复信息，避免坏档让恢复链进入不确定状态。
        /// </summary>
        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(sceneId) && callDepth >= 0 && featureIndex >= 0;
        }
    }

    /// <summary>
    /// 运行时剧情状态快照。
    /// 用途：保存会话内变量状态，供“读取游戏”恢复到对应检查点继续执行。
    /// </summary>
    [Serializable]
    public sealed class RuntimeStoryStateSnapshot
    {
        // 当前场景 ID 反映保存时的运行时当前场景。
        public string currentSceneId;

        // 上一个场景 ID 用于恢复条件表达式可读到的来源场景信息。
        public string previousSceneId;

        // 当前调用深度用于恢复内建变量。
        public int currentCallDepth;

        // 布尔变量列表用于落盘全部 true/false 状态。
        public List<RuntimeBoolVariableEntry> boolVariables = new List<RuntimeBoolVariableEntry>();

        // 整数变量列表用于落盘全部数值状态。
        public List<RuntimeIntVariableEntry> intVariables = new List<RuntimeIntVariableEntry>();

        // 字符串变量列表用于落盘全部文本状态。
        public List<RuntimeStringVariableEntry> stringVariables = new List<RuntimeStringVariableEntry>();
    }

    /// <summary>
    /// 最近自动存档数据。
    /// 用途：统一记录项目、检查点链和剧情状态快照，当前阶段仍只维护 latest_save.json。
    /// </summary>
    [Serializable]
    public sealed class RuntimeGameSaveData
    {
        // 存档版本用于未来扩展兼容处理。
        public string saveVersion = "1.1.0";

        // 项目 ID 用于防止跨项目误读存档。
        public string projectId;

        // 项目名称只用于提高存档可读性。
        public string projectName;

        // 根场景 ID 作为恢复入口；为兼容旧存档继续沿用 sceneId 字段名。
        public string sceneId;

        // 根场景名称只用于提高存档可读性。
        public string sceneName;

        // 保存时的当前场景 ID，用于让创作者知道实际停留在哪一层场景。
        public string currentSceneId;

        // 保存时的当前场景名称，只用于可读性。
        public string currentSceneName;

        // 上一个场景 ID 用于排查跳转链问题。
        public string previousSceneId;

        // 保存时间用于判断最近一次自动存档的新旧。
        public string savedAt;

        // 剧情状态快照用于恢复变量状态。
        public RuntimeStoryStateSnapshot storyStateSnapshot = new RuntimeStoryStateSnapshot();

        // 检查点帧列表用于恢复场景内步骤和 CallScene 调用链。
        public List<RuntimeSceneCheckpointFrame> checkpointFrames = new List<RuntimeSceneCheckpointFrame>();

        /// <summary>
        /// 用途：校验存档文件是否具备继续游戏所需的最小字段。
        /// </summary>
        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(projectId)
                   && !string.IsNullOrWhiteSpace(GetResumeEntrySceneId())
                   && storyStateSnapshot != null;
        }

        /// <summary>
        /// 用途：统一返回读档应从哪个入口场景开始重建执行链，兼容旧版 P0 存档。
        /// </summary>
        public string GetResumeEntrySceneId()
        {
            if (checkpointFrames != null)
            {
                for (int i = 0; i < checkpointFrames.Count; i++)
                {
                    RuntimeSceneCheckpointFrame frame = checkpointFrames[i];
                    if (frame != null && frame.IsValid())
                    {
                        return frame.sceneId?.Trim() ?? string.Empty;
                    }
                }
            }

            return sceneId?.Trim() ?? string.Empty;
        }

        /// <summary>
        /// 用途：统一返回保存时停留的当前场景名称，供状态提示与日志使用。
        /// </summary>
        public string GetResumeCurrentSceneName()
        {
            if (!string.IsNullOrWhiteSpace(currentSceneName))
            {
                return currentSceneName.Trim();
            }

            if (!string.IsNullOrWhiteSpace(sceneName))
            {
                return sceneName.Trim();
            }

            return GetResumeEntrySceneId();
        }
    }

    /// <summary>
    /// 运行时退出目标。
    /// 用途：统一描述 Esc 退出开始菜单或预览时，应返回项目工作区还是首页浏览器。
    /// </summary>
    public enum RuntimeExitDestination
    {
        ProjectWorkspace = 0,
        BrowserHome = 1
    }

    /// <summary>
    /// 场景执行会话选项。
    /// 用途：把普通预览与正式开始游戏/读取游戏的附加执行参数统一收敛到同一个入口。
    /// </summary>
    [Serializable]
    public sealed class SceneExecutionSessionOptions
    {
        // 自动存档开关只应在正式游玩入口开启，避免普通预览覆盖继续游戏进度。
        public bool enableAutoSave;

        // 初始剧情快照用于“读取游戏”先恢复变量，再重建场景执行链。
        public RuntimeStoryStateSnapshot initialStoryStateSnapshot;

        // 初始检查点链用于“读取游戏”恢复场景内步骤和 CallScene 挂起状态。
        public List<RuntimeSceneCheckpointFrame> initialCheckpointFrames = new List<RuntimeSceneCheckpointFrame>();

        // 项目配置用于写入项目级存档元信息，减少执行层对全局静态状态的依赖。
        public ProjectConfig projectConfig;

        // 退出目标用于决定 Esc 退出当前预览时返回首页还是项目工作区。
        public RuntimeExitDestination exitDestination = RuntimeExitDestination.ProjectWorkspace;
    }

    /// <summary>
    /// 运行时存档服务。
    /// 用途：统一管理 latest_save.json 的读写和基础校验，避免 UI 与执行器各自拼路径与落盘逻辑。
    /// </summary>
    public sealed class RuntimeSaveService
    {
        /// <summary>
        /// 用途：写入当前项目最近一次自动存档。
        /// 约束：当前仍只维护单个 latest_save.json，每次写入都会覆盖旧内容。
        /// </summary>
        public bool TryWriteLatestSave(
            string projectRootPath,
            ProjectConfig projectConfig,
            SceneConfig currentSceneConfig,
            RuntimeStoryStateSnapshot storyStateSnapshot,
            IReadOnlyList<RuntimeSceneCheckpointFrame> checkpointFrames,
            out string errorMessage)
        {
            errorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(projectRootPath))
            {
                errorMessage = "当前项目路径无效，无法写入自动存档。";
                return false;
            }

            if (projectConfig == null || !projectConfig.IsValid())
            {
                errorMessage = "当前项目配置无效，无法写入自动存档。";
                return false;
            }

            if (currentSceneConfig == null || !currentSceneConfig.IsValid())
            {
                errorMessage = "当前场景配置无效，无法写入自动存档。";
                return false;
            }

            RuntimeStoryStateSnapshot normalizedSnapshot = storyStateSnapshot ?? new RuntimeStoryStateSnapshot();
            List<RuntimeSceneCheckpointFrame> normalizedFrames = CloneCheckpointFrames(checkpointFrames);
            RuntimeSceneCheckpointFrame rootFrame = normalizedFrames.Count > 0 ? normalizedFrames[0] : null;
            RuntimeSceneCheckpointFrame currentFrame = normalizedFrames.Count > 0 ? normalizedFrames[normalizedFrames.Count - 1] : null;

            RuntimeGameSaveData saveData = new RuntimeGameSaveData
            {
                projectId = projectConfig.projectId?.Trim() ?? string.Empty,
                projectName = projectConfig.projectName?.Trim() ?? string.Empty,
                sceneId = rootFrame != null ? rootFrame.sceneId : currentSceneConfig.sceneId?.Trim() ?? string.Empty,
                sceneName = rootFrame != null
                    ? rootFrame.sceneName
                    : (string.IsNullOrWhiteSpace(currentSceneConfig.sceneName) ? currentSceneConfig.sceneId : currentSceneConfig.sceneName.Trim()),
                currentSceneId = currentFrame != null ? currentFrame.sceneId : currentSceneConfig.sceneId?.Trim() ?? string.Empty,
                currentSceneName = currentFrame != null
                    ? currentFrame.sceneName
                    : (string.IsNullOrWhiteSpace(currentSceneConfig.sceneName) ? currentSceneConfig.sceneId : currentSceneConfig.sceneName.Trim()),
                previousSceneId = normalizedSnapshot.currentSceneId?.Trim() ?? string.Empty,
                savedAt = DateTime.UtcNow.ToString("O"),
                storyStateSnapshot = normalizedSnapshot,
                checkpointFrames = normalizedFrames
            };

            try
            {
                string savePath = PathManager.GetProjectLatestSaveJsonPathByRoot(projectRootPath);
                FileManager.WriteJson(savePath, saveData);
                return true;
            }
            catch (Exception exception)
            {
                errorMessage = $"写入自动存档失败：{exception.Message}";
                return false;
            }
        }

        /// <summary>
        /// 用途：读取当前项目最近一次自动存档。
        /// 约束：若项目 ID 不匹配，则视为不可继续，避免串档。
        /// </summary>
        public bool TryReadLatestSave(
            string projectRootPath,
            string expectedProjectId,
            out RuntimeGameSaveData saveData,
            out string errorMessage)
        {
            saveData = null;
            errorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(projectRootPath))
            {
                errorMessage = "当前项目路径无效，无法读取自动存档。";
                return false;
            }

            string savePath = PathManager.GetProjectLatestSaveJsonPathByRoot(projectRootPath);
            if (!FileManager.Exists(savePath))
            {
                errorMessage = "当前项目还没有可继续的自动存档。";
                return false;
            }

            try
            {
                if (!FileManager.TryReadJson(savePath, out saveData) || saveData == null || !saveData.IsValid())
                {
                    saveData = null;
                    errorMessage = "自动存档文件无效，无法继续游戏。";
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(expectedProjectId)
                    && !string.Equals(saveData.projectId, expectedProjectId.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    saveData = null;
                    errorMessage = "自动存档不属于当前项目，已阻止读取。";
                    return false;
                }

                return true;
            }
            catch (Exception exception)
            {
                saveData = null;
                errorMessage = $"读取自动存档失败：{exception.Message}";
                return false;
            }
        }

        /// <summary>
        /// 用途：把执行态检查点链转成可安全落盘的深拷贝列表，避免后续运行时继续修改同一对象。
        /// </summary>
        private static List<RuntimeSceneCheckpointFrame> CloneCheckpointFrames(IReadOnlyList<RuntimeSceneCheckpointFrame> checkpointFrames)
        {
            List<RuntimeSceneCheckpointFrame> clonedFrames = new List<RuntimeSceneCheckpointFrame>();
            if (checkpointFrames == null)
            {
                return clonedFrames;
            }

            for (int i = 0; i < checkpointFrames.Count; i++)
            {
                RuntimeSceneCheckpointFrame frame = checkpointFrames[i];
                if (frame == null || !frame.IsValid())
                {
                    continue;
                }

                clonedFrames.Add(frame.Clone());
            }

            clonedFrames.Sort((left, right) => left.callDepth.CompareTo(right.callDepth));
            return clonedFrames;
        }
    }
}
