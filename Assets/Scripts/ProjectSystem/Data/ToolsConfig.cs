using System;
using System.Collections.Generic;
using System.IO;
using VisualNovelTool.Runtime.IO;

namespace VisualNovelTool.Runtime.Projects
{
    [Serializable]
    public sealed class ToolsConfig
    {
        // 最近项目路径按最近使用优先排序，供项目列表排序和快速恢复入口使用。
        public List<string> recentProjectPaths = new List<string>();

        // 最后一次打开的项目路径用于启动时优先选中目标项目。
        public string lastOpenedProjectPath;

        // 最后一次打开的项目标识用于后续扩展跨路径恢复能力。
        public string lastOpenedProjectId;

        // 自定义项目根目录用于把项目存到默认工作区之外，为空时表示使用工具默认目录。
        public string customProjectsRootPath;

        // 对白显示速度按“每秒字符数”持久化，供开始菜单里的设置页和后续系统设置面板复用。
        public float dialogueCharactersPerSecond = 32f;

        // 全局音量使用 0 到 1 的线性值持久化，统一影响运行时播放和资源预览。
        public float masterVolume = 1f;

        // 对白主文本字号用于控制阅读密度，当前主要影响运行时对白框内容显示。
        public int dialogueFontSize = 28;

        private const int MaxRecentProjectCount = 12;

        public static ToolsConfig Load()
        {
            if (!FileManager.TryReadJson(PathManager.ToolsConfigPath, out ToolsConfig config) || config == null)
            {
                config = new ToolsConfig();
            }

            config.EnsureInitialized();
            return config;
        }

        public void Save()
        {
            EnsureInitialized();
            DirectoryManager.CreateDirectory(PathManager.WorkspaceConfigPath);
            FileManager.WriteJson(PathManager.ToolsConfigPath, this);
        }

        public string GetProjectsRootPath()
        {
            EnsureInitialized();
            return PathManager.GetProjectsRootPath(customProjectsRootPath);
        }

        public void SetProjectsRootPath(string projectsRootPath)
        {
            EnsureInitialized();
            customProjectsRootPath = SanitizeProjectsRootPath(projectsRootPath);
        }

        public void RegisterRecentProject(string projectRootPath, string projectId)
        {
            EnsureInitialized();

            string normalizedPath = PathManager.NormalizePath(projectRootPath);
            string normalizedProjectsRootPath = PathManager.NormalizePath(Path.GetDirectoryName(normalizedPath));
            recentProjectPaths.RemoveAll(path => PathsEqual(path, normalizedPath));
            recentProjectPaths.Insert(0, normalizedPath);

            if (recentProjectPaths.Count > MaxRecentProjectCount)
            {
                recentProjectPaths.RemoveRange(MaxRecentProjectCount, recentProjectPaths.Count - MaxRecentProjectCount);
            }

            lastOpenedProjectPath = normalizedPath;
            lastOpenedProjectId = projectId;
            customProjectsRootPath = SanitizeProjectsRootPath(normalizedProjectsRootPath);
        }

        public void RemoveRecentProject(string projectRootPath)
        {
            EnsureInitialized();

            string normalizedPath = PathManager.NormalizePath(projectRootPath);
            recentProjectPaths.RemoveAll(path => PathsEqual(path, normalizedPath));

            if (PathsEqual(lastOpenedProjectPath, normalizedPath))
            {
                lastOpenedProjectPath = string.Empty;
                lastOpenedProjectId = string.Empty;
            }
        }

        public int GetRecentIndex(string projectRootPath)
        {
            EnsureInitialized();

            string normalizedPath = PathManager.NormalizePath(projectRootPath);
            for (int i = 0; i < recentProjectPaths.Count; i++)
            {
                if (PathsEqual(recentProjectPaths[i], normalizedPath))
                {
                    return i;
                }
            }

            return int.MaxValue;
        }

        /// <summary>
        /// 获取对白打字机速度。
        /// 用途：为运行时设置页和后续阅读设置提供统一读取入口。
        /// </summary>
        public float GetDialogueCharactersPerSecond()
        {
            EnsureInitialized();
            return dialogueCharactersPerSecond;
        }

        /// <summary>
        /// 设置对白打字机速度。
        /// 约束：速度会被限制在可读范围内，避免异常值写入工具配置。
        /// </summary>
        public void SetDialogueCharactersPerSecond(float value)
        {
            EnsureInitialized();
            dialogueCharactersPerSecond = ClampFloat(value, 1f, 120f, 32f);
        }

        /// <summary>
        /// 获取全局音量。
        /// 用途：供运行时播放器和资源预览统一读取当前音量设置。
        /// </summary>
        public float GetMasterVolume()
        {
            EnsureInitialized();
            return masterVolume;
        }

        /// <summary>
        /// 设置全局音量。
        /// 约束：音量始终限制在 0 到 1 之间。
        /// </summary>
        public void SetMasterVolume(float value)
        {
            EnsureInitialized();
            masterVolume = ClampFloat(value, 0f, 1f, 1f);
        }

        /// <summary>
        /// 获取对白字号。
        /// 用途：供设置页回显和运行时对白框应用字号配置。
        /// </summary>
        public int GetDialogueFontSize()
        {
            EnsureInitialized();
            return dialogueFontSize;
        }

        /// <summary>
        /// 设置对白字号。
        /// 约束：字号限制在当前运行时对白框可稳定显示的范围内。
        /// </summary>
        public void SetDialogueFontSize(int value)
        {
            EnsureInitialized();
            dialogueFontSize = ClampInt(value, 20, 40, 28);
        }

        private void EnsureInitialized()
        {
            recentProjectPaths ??= new List<string>();
            recentProjectPaths.RemoveAll(path => string.IsNullOrWhiteSpace(path));
            lastOpenedProjectPath ??= string.Empty;
            lastOpenedProjectId ??= string.Empty;
            customProjectsRootPath = SanitizeProjectsRootPath(customProjectsRootPath);
            dialogueCharactersPerSecond = ClampFloat(dialogueCharactersPerSecond, 1f, 120f, 32f);
            masterVolume = ClampFloat(masterVolume, 0f, 1f, 1f);
            dialogueFontSize = ClampInt(dialogueFontSize, 20, 40, 28);
        }

        private string SanitizeProjectsRootPath(string projectsRootPath)
        {
            string normalizedProjectsRootPath = PathManager.NormalizePath(projectsRootPath);
            if (string.IsNullOrWhiteSpace(normalizedProjectsRootPath))
            {
                return string.Empty;
            }

            return PathManager.IsDefaultProjectsRootPath(normalizedProjectsRootPath)
                ? string.Empty
                : normalizedProjectsRootPath;
        }

        private static bool PathsEqual(string left, string right)
        {
            return string.Equals(
                PathManager.NormalizePath(left),
                PathManager.NormalizePath(right),
                StringComparison.OrdinalIgnoreCase);
        }

        private static float ClampFloat(float value, float minValue, float maxValue, float fallbackValue)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallbackValue;
            }

            if (value < minValue)
            {
                return minValue;
            }

            return value > maxValue ? maxValue : value;
        }

        private static int ClampInt(int value, int minValue, int maxValue, int fallbackValue)
        {
            if (value == 0)
            {
                return fallbackValue;
            }

            if (value < minValue)
            {
                return minValue;
            }

            return value > maxValue ? maxValue : value;
        }
    }
}
