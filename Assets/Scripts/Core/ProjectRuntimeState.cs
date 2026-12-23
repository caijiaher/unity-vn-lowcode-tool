using System;
using VisualNovelTool.Runtime.Projects;

namespace VisualNovelTool.Runtime.Core
{
    /// <summary>
    /// 项目运行时状态管理器，集中管理当前加载的项目配置和路径信息。
    /// 采用显式生命周期管理，避免静态状态在场景切换时产生污染。
    /// </summary>
    public static class ProjectRuntimeState
    {
        // 当前加载的项目配置，只有在成功加载项目后才有效。
        private static ProjectConfig currentProjectConfig;

        // 当前项目根目录路径，已规范化为统一格式。
        private static string currentProjectRootPath;

        // 状态是否已初始化，用于确保单线程安全。
        private static bool isInitialized;

        /// <summary>
        /// 获取当前加载的项目配置数据。
        /// 注意：在未加载项目时返回 null，调用方需要做判空处理。
        /// </summary>
        public static ProjectConfig CurrentProjectConfig
        {
            get
            {
                EnsureInitialized();
                return currentProjectConfig;
            }
        }

        /// <summary>
        /// 获取当前项目根目录的完整路径。
        /// 注意：在未加载项目时返回空字符串，调用方需要做判空处理。
        /// </summary>
        public static string CurrentProjectRootPath
        {
            get
            {
                EnsureInitialized();
                return currentProjectRootPath ?? string.Empty;
            }
        }

        /// <summary>
        /// 检查当前是否已加载有效的项目。
        /// </summary>
        public static bool HasLoadedProject => !string.IsNullOrEmpty(currentProjectRootPath);

        /// <summary>
        /// 初始化项目状态，在项目加载成功后调用。
        /// 此方法会同时设置配置数据和路径信息。
        /// </summary>
        /// <param name="projectConfig">项目配置数据，不能为 null</param>
        /// <param name="projectRootPath">项目根目录路径，已规范化</param>
        /// <exception cref="ArgumentNullException">当 projectConfig 为 null 时抛出</exception>
        public static void Initialize(ProjectConfig projectConfig, string projectRootPath)
        {
            if (projectConfig == null)
            {
                throw new ArgumentNullException(nameof(projectConfig), "项目配置不能为空。");
            }

            if (string.IsNullOrWhiteSpace(projectRootPath))
            {
                throw new ArgumentException("项目根目录路径不能为空。", nameof(projectRootPath));
            }

            currentProjectConfig = projectConfig;
            currentProjectRootPath = projectRootPath;
            isInitialized = true;
        }

        /// <summary>
        /// 清除当前加载的项目状态，在关闭项目或切换场景时调用。
        /// 清除后所有静态属性将返回默认值。
        /// </summary>
        public static void Clear()
        {
            currentProjectConfig = null;
            currentProjectRootPath = string.Empty;
            isInitialized = false;
        }

        /// <summary>
        /// 确保状态已初始化，未初始化时会先执行清除操作以保证状态一致。
        /// </summary>
        private static void EnsureInitialized()
        {
            if (!isInitialized)
            {
                Clear();
            }
        }
    }
}
