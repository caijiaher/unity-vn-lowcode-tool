using System;
using System.IO;
using UnityEngine;

namespace VisualNovelTool.Runtime.IO
{
    public static class PathManager
    {
        // 创作者工程目录统一收口到这里，后续项目浏览、导入、导出都可基于该根目录扩展。
        private const string ProjectsFolderName = "Projects";

        // 运行时导入后的共享资源统一放在该目录，避免和内置只读资源混用。
        private const string SharedResourcesFolderName = "Resources";

        // 临时导入、导出缓存统一放在该目录，便于后续集中清理。
        private const string TempFolderName = "Temp";

        // 工具自身配置目录固定为 Config，便于集中保存最近项目、窗口状态等工具级数据。
        private const string WorkspaceConfigFolderName = "Config";

        // 每个项目的配置文件目录固定为 Config，后续保存工程元数据时不需要重复拼接路径。
        private const string ConfigFolderName = "Config";

        // 每个项目的素材目录固定为 Assets，便于和导出目录、配置目录解耦。
        private const string ProjectAssetsFolderName = "Assets";
        private const string ProjectImageAssetsFolderName = "Images";
        private const string ProjectAudioAssetsFolderName = "Audio";
        private const string ProjectOtherAssetsFolderName = "Others";

        // 每个项目的导出目录固定为 Export，方便后续生成可发布数据。
        private const string ExportFolderName = "Export";

        // 每个项目的运行时存档目录固定为 Saves，便于“开始游戏”与“读取游戏”共享同一套落盘位置。
        private const string SavesFolderName = "Saves";

        // 当前阶段只保留一份最近自动存档，后续若扩展多存档位再基于该文件名规则展开。
        private const string LatestSaveFileName = "latest_save";

        // 项目剧情目录统一放在 Scenario 下，后续章节、场景和分支数据都从这里展开。
        private const string ScenarioFolderName = "Scenario";

        // 场景配置目录与章节脚本分开存放，避免不同 JSON 结构混在同一层级。
        private const string SceneConfigsFolderName = "Scenes";

        // 角色配置目录用于持久化 ID、名称、立绘和表情列表，与场景配置分开保持结构清晰。
        private const string CharacterConfigsFolderName = "Characters";

        // 项目模板统一放在 StreamingAssets/Templates 下，便于编辑器和 EXE 使用相同读取逻辑。
        private const string TemplatesFolderName = "Templates";

        // 模板清单文件用于描述模板名称、说明和默认分辨率。
        private const string TemplateManifestFileName = "template.json";

        // 工具配置文件用于保存最近项目列表等工具级状态。
        private const string ToolsConfigFileName = "tools_config.json";

        // 编辑器下返回项目根目录，打包为 EXE 后返回程序所在目录，适合作为程序级只读根路径。
        public static string ApplicationRootPath => NormalizePath(Path.Combine(Application.dataPath, ".."));

        // StreamingAssets 适合放内置模板、默认配置等只读资源，打包后也能保持统一访问入口。
        public static string BuiltInResourcesPath => NormalizePath(Application.streamingAssetsPath);

        // persistentDataPath 是跨编辑器和 EXE 都可写的稳定目录，适合作为创作者工作区根路径。
        public static string PersistentRootPath => NormalizePath(Application.persistentDataPath);

        // persistentDataPath 本身已经按公司名和产品名隔离，因此直接作为工具工作区根目录即可。
        public static string WorkspaceRootPath => PersistentRootPath;

        // 默认项目根目录固定放在工具工作区下，未配置自定义目录时统一回退到这里。
        public static string DefaultProjectsRootPath => Combine(WorkspaceRootPath, ProjectsFolderName);

        // 为兼容现有调用保留该属性，它始终代表默认项目根目录而不是用户自定义目录。
        public static string ProjectsRootPath => DefaultProjectsRootPath;

        // 所有项目共享导入资源的根目录。
        public static string SharedResourcesRootPath => Combine(WorkspaceRootPath, SharedResourcesFolderName);

        // 所有临时缓存的根目录。
        public static string TempRootPath => Combine(WorkspaceRootPath, TempFolderName);

        // 工具级配置目录。
        public static string WorkspaceConfigPath => Combine(WorkspaceRootPath, WorkspaceConfigFolderName);

        // 工具配置文件完整路径。
        public static string ToolsConfigPath => Combine(WorkspaceConfigPath, ToolsConfigFileName);

        // 内置模板根目录，编辑器和 EXE 都从这里读取模板文件。
        public static string TemplatesRootPath => Combine(BuiltInResourcesPath, TemplatesFolderName);

        public static string GetProjectsRootPath(string customProjectsRootPath = null)
        {
            string normalizedCustomPath = NormalizePath(customProjectsRootPath);
            return string.IsNullOrWhiteSpace(normalizedCustomPath)
                ? DefaultProjectsRootPath
                : normalizedCustomPath;
        }

        public static bool IsDefaultProjectsRootPath(string path)
        {
            return string.Equals(
                NormalizePath(path),
                DefaultProjectsRootPath,
                StringComparison.OrdinalIgnoreCase);
        }

        public static string GetProjectRootPath(string projectName, string projectsRootPath = null)
        {
            ValidateProjectName(projectName);
            return Combine(GetProjectsRootPath(projectsRootPath), projectName);
        }

        public static string GetProjectConfigDirectory(string projectName, string projectsRootPath = null)
        {
            return Combine(GetProjectRootPath(projectName, projectsRootPath), ConfigFolderName);
        }

        public static string GetProjectConfigDirectoryByRoot(string projectRootPath)
        {
            return Combine(projectRootPath, ConfigFolderName);
        }

        public static string GetProjectAssetsDirectory(string projectName, string projectsRootPath = null)
        {
            return Combine(GetProjectRootPath(projectName, projectsRootPath), ProjectAssetsFolderName);
        }

        public static string GetProjectAssetsDirectoryByRoot(string projectRootPath)
        {
            return Combine(projectRootPath, ProjectAssetsFolderName);
        }

        public static string GetProjectImageAssetsDirectory(string projectName, string projectsRootPath = null)
        {
            return Combine(GetProjectAssetsDirectory(projectName, projectsRootPath), ProjectImageAssetsFolderName);
        }

        public static string GetProjectImageAssetsDirectoryByRoot(string projectRootPath)
        {
            return Combine(GetProjectAssetsDirectoryByRoot(projectRootPath), ProjectImageAssetsFolderName);
        }

        public static string GetProjectAudioAssetsDirectory(string projectName, string projectsRootPath = null)
        {
            return Combine(GetProjectAssetsDirectory(projectName, projectsRootPath), ProjectAudioAssetsFolderName);
        }

        public static string GetProjectAudioAssetsDirectoryByRoot(string projectRootPath)
        {
            return Combine(GetProjectAssetsDirectoryByRoot(projectRootPath), ProjectAudioAssetsFolderName);
        }

        public static string GetProjectOtherAssetsDirectory(string projectName, string projectsRootPath = null)
        {
            return Combine(GetProjectAssetsDirectory(projectName, projectsRootPath), ProjectOtherAssetsFolderName);
        }

        public static string GetProjectOtherAssetsDirectoryByRoot(string projectRootPath)
        {
            return Combine(GetProjectAssetsDirectoryByRoot(projectRootPath), ProjectOtherAssetsFolderName);
        }

        public static string GetProjectExportDirectory(string projectName, string projectsRootPath = null)
        {
            return Combine(GetProjectRootPath(projectName, projectsRootPath), ExportFolderName);
        }

        public static string GetProjectExportDirectoryByRoot(string projectRootPath)
        {
            return Combine(projectRootPath, ExportFolderName);
        }

        public static string GetProjectSavesDirectory(string projectName, string projectsRootPath = null)
        {
            return Combine(GetProjectRootPath(projectName, projectsRootPath), SavesFolderName);
        }

        public static string GetProjectSavesDirectoryByRoot(string projectRootPath)
        {
            return Combine(projectRootPath, SavesFolderName);
        }

        public static string GetProjectLatestSaveJsonPath(string projectName, string projectsRootPath = null)
        {
            return Combine(GetProjectSavesDirectory(projectName, projectsRootPath), EnsureJsonExtension(LatestSaveFileName));
        }

        public static string GetProjectLatestSaveJsonPathByRoot(string projectRootPath)
        {
            return Combine(GetProjectSavesDirectoryByRoot(projectRootPath), EnsureJsonExtension(LatestSaveFileName));
        }

        public static string GetProjectScenarioDirectory(string projectName, string projectsRootPath = null)
        {
            return Combine(GetProjectRootPath(projectName, projectsRootPath), ScenarioFolderName);
        }

        public static string GetProjectScenarioDirectoryByRoot(string projectRootPath)
        {
            return Combine(projectRootPath, ScenarioFolderName);
        }

        public static string GetProjectSceneConfigsDirectory(string projectName, string projectsRootPath = null)
        {
            return Combine(GetProjectScenarioDirectory(projectName, projectsRootPath), SceneConfigsFolderName);
        }

        public static string GetProjectSceneConfigsDirectoryByRoot(string projectRootPath)
        {
            return Combine(GetProjectScenarioDirectoryByRoot(projectRootPath), SceneConfigsFolderName);
        }

        public static string GetSceneJsonPath(string projectName, string sceneName, string projectsRootPath = null)
        {
            return Combine(GetProjectSceneConfigsDirectory(projectName, projectsRootPath), EnsureJsonExtension(sceneName));
        }

        public static string GetSceneJsonPathByRoot(string projectRootPath, string sceneName)
        {
            return Combine(GetProjectSceneConfigsDirectoryByRoot(projectRootPath), EnsureJsonExtension(sceneName));
        }

        public static string GetProjectCharacterConfigsDirectory(string projectName, string projectsRootPath = null)
        {
            return Combine(GetProjectScenarioDirectory(projectName, projectsRootPath), CharacterConfigsFolderName);
        }

        public static string GetProjectCharacterConfigsDirectoryByRoot(string projectRootPath)
        {
            return Combine(GetProjectScenarioDirectoryByRoot(projectRootPath), CharacterConfigsFolderName);
        }

        public static string GetCharacterJsonPath(string projectName, string characterId, string projectsRootPath = null)
        {
            return Combine(GetProjectCharacterConfigsDirectory(projectName, projectsRootPath), EnsureJsonExtension(characterId));
        }

        public static string GetCharacterJsonPathByRoot(string projectRootPath, string characterId)
        {
            return Combine(GetProjectCharacterConfigsDirectoryByRoot(projectRootPath), EnsureJsonExtension(characterId));
        }

        public static string GetProjectRootPathBySceneFilePath(string sceneFilePath)
        {
            if (string.IsNullOrWhiteSpace(sceneFilePath))
            {
                return string.Empty;
            }

            string sceneDirectoryPath = Path.GetDirectoryName(NormalizePath(sceneFilePath));
            return Combine(sceneDirectoryPath, "..", "..");
        }

        public static bool IsPathUnderRoot(string rootPath, string targetPath)
        {
            string normalizedRootPath = NormalizePath(rootPath);
            string normalizedTargetPath = NormalizePath(targetPath);
            if (string.IsNullOrWhiteSpace(normalizedRootPath) || string.IsNullOrWhiteSpace(normalizedTargetPath))
            {
                return false;
            }

            string rootPrefix = normalizedRootPath.EndsWith("/", StringComparison.Ordinal)
                ? normalizedRootPath
                : $"{normalizedRootPath}/";

            return normalizedTargetPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)
                   || string.Equals(normalizedTargetPath, normalizedRootPath, StringComparison.OrdinalIgnoreCase);
        }

        public static string GetRelativePath(string rootPath, string targetPath)
        {
            string normalizedRootPath = NormalizePath(rootPath);
            string normalizedTargetPath = NormalizePath(targetPath);
            if (!IsPathUnderRoot(normalizedRootPath, normalizedTargetPath))
            {
                return normalizedTargetPath;
            }

            return Path.GetRelativePath(normalizedRootPath, normalizedTargetPath).Replace('\\', '/');
        }

        public static string GetProjectJsonPath(string projectName, string fileName = "project.json", string projectsRootPath = null)
        {
            return Combine(GetProjectConfigDirectory(projectName, projectsRootPath), EnsureJsonExtension(fileName));
        }

        public static string GetProjectJsonPathByRoot(string projectRootPath, string fileName = "project.json")
        {
            return Combine(GetProjectConfigDirectoryByRoot(projectRootPath), EnsureJsonExtension(fileName));
        }

        public static string GetTemplateRootPath(string templateId)
        {
            ValidateTemplateId(templateId);
            return Combine(TemplatesRootPath, templateId);
        }

        public static string GetTemplateManifestPath(string templateId)
        {
            return Combine(GetTemplateRootPath(templateId), TemplateManifestFileName);
        }

        public static string Combine(params string[] pathSegments)
        {
            if (pathSegments == null || pathSegments.Length == 0)
            {
                return string.Empty;
            }

            string combinedPath = string.Empty;

            // 统一过滤空片段，避免调用方传入可选目录时拼出重复分隔符或无效路径。
            for (int i = 0; i < pathSegments.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(pathSegments[i]))
                {
                    continue;
                }

                combinedPath = string.IsNullOrEmpty(combinedPath)
                    ? pathSegments[i]
                    : Path.Combine(combinedPath, pathSegments[i]);
            }

            return NormalizePath(combinedPath);
        }

        public static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            return Path.GetFullPath(path).Replace('\\', '/');
        }

        private static string EnsureJsonExtension(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return "project.json";
            }

            return Path.GetExtension(fileName).Equals(".json", StringComparison.OrdinalIgnoreCase)
                ? fileName
                : $"{fileName}.json";
        }

        private static void ValidateProjectName(string projectName)
        {
            if (string.IsNullOrWhiteSpace(projectName))
            {
                throw new ArgumentException("项目名称不能为空。", nameof(projectName));
            }

            char[] invalidChars = Path.GetInvalidFileNameChars();
            if (projectName.IndexOfAny(invalidChars) >= 0)
            {
                throw new ArgumentException($"项目名称包含非法字符: {projectName}", nameof(projectName));
            }
        }

        private static void ValidateTemplateId(string templateId)
        {
            if (string.IsNullOrWhiteSpace(templateId))
            {
                throw new ArgumentException("模板标识不能为空。", nameof(templateId));
            }
        }
    }
}
