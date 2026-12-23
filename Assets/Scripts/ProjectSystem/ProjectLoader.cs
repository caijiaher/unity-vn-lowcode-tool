using System;
using UnityEngine;
using VisualNovelTool.Runtime.Core;
using VisualNovelTool.Runtime.IO;

namespace VisualNovelTool.Runtime.Projects
{
    /// <summary>
    /// 项目加载器，负责加载和卸载项目，并通过事件通知其他系统。
    /// 项目状态统一由 ProjectRuntimeState 管理，避免静态属性直接暴露。
    /// </summary>
    public sealed class ProjectLoader : MonoBehaviour
    {
        /// <summary>
        /// 获取当前加载的项目配置。优先使用运行时状态管理器，保持向后兼容。
        /// </summary>
        public static ProjectConfig CurrentProjectConfig => ProjectRuntimeState.CurrentProjectConfig;

        /// <summary>
        /// 获取当前项目根目录路径。优先使用运行时状态管理器，保持向后兼容。
        /// </summary>
        public static string CurrentProjectRootPath => ProjectRuntimeState.CurrentProjectRootPath;

        /// <summary>
        /// 检查是否已加载有效项目，用于快速判断当前状态。
        /// </summary>
        public static bool HasLoadedProject => ProjectRuntimeState.HasLoadedProject;

        public event Action<ProjectConfig, string> ProjectLoaded;

        public event Action ProjectCleared;

        public bool TryLoadProject(string projectRootPath, out ProjectConfig projectConfig, out string errorMessage)
        {
            projectConfig = null;
            errorMessage = string.Empty;

            string normalizedProjectRootPath = PathManager.NormalizePath(projectRootPath);
            if (!DirectoryManager.Exists(normalizedProjectRootPath))
            {
                errorMessage = $"找不到项目目录: {normalizedProjectRootPath}";
                return false;
            }

            string projectConfigPath = PathManager.GetProjectJsonPathByRoot(normalizedProjectRootPath);
            if (!FileManager.TryReadJson(projectConfigPath, out projectConfig) || projectConfig == null)
            {
                errorMessage = $"找不到项目配置文件: {projectConfigPath}";
                return false;
            }

            if (!projectConfig.IsValid())
            {
                errorMessage = $"项目配置不完整，无法打开: {projectConfigPath}";
                return false;
            }

            // 打开项目时立即回写最后打开时间，保证最近项目排序和工具恢复状态一致。
            projectConfig.MarkOpened();
            FileManager.WriteJson(projectConfigPath, projectConfig);

            ToolsConfig toolsConfig = ToolsConfig.Load();
            toolsConfig.RegisterRecentProject(normalizedProjectRootPath, projectConfig.projectId);
            toolsConfig.Save();

            // 使用显式生命周期管理初始化静态状态，避免场景切换时的状态污染。
            ProjectRuntimeState.Initialize(projectConfig, normalizedProjectRootPath);
            ProjectLoaded?.Invoke(projectConfig, normalizedProjectRootPath);
            return true;
        }

        public void ClearLoadedProject()
        {
            // 显式清除静态状态，确保场景切换后不会保留旧项目数据。
            ProjectRuntimeState.Clear();
            ProjectCleared?.Invoke();
        }

        /// <summary>
        /// 静态方法清除项目状态，用于特殊场景下的强制重置。
        /// 注意：此方法不会触发事件，仅清除数据状态。
        /// </summary>
        public static void ClearLoadedProjectState()
        {
            ProjectRuntimeState.Clear();
        }
    }
}
