using System;
using System.IO;
using SFB;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Projects;
using VisualNovelTool.Runtime.ResourceManagement;

namespace VisualNovelTool.Runtime.Scenes.UI
{
    public sealed partial class SceneConfigPanel
    {
        /// <summary>
        /// 用途：选择场景背景图片并回填到当前待保存的场景配置。
        /// 约束：仅在待编辑场景存在时生效，仍沿用原有图片过滤规则。
        /// 影响：创作者通过文件系统选择背景后，会立即刷新预览并写回待保存配置。
        /// </summary>
        private void HandleSelectBackgroundClicked()
        {
            SelectAssetFile("选择背景图片", BackgroundFilters, pendingSceneConfig?.backgroundAssetPath, isBackground: true);
        }

        /// <summary>
        /// 用途：选择场景背景音乐并回填到当前待保存的场景配置。
        /// 约束：仅在待编辑场景存在时生效，仍沿用原有音频过滤规则。
        /// 影响：创作者选择音频后会立即刷新界面，后续保存时继续复用既有 JSON 字段。
        /// </summary>
        private void HandleSelectBgmClicked()
        {
            SelectAssetFile("选择背景音乐音频", BgmFilters, pendingSceneConfig?.bgmAssetPath, isBackground: false);
        }

        /// <summary>
        /// 用途：选择主立绘图片并回填到待保存配置。
        /// 约束：只负责写回 storedPath，不改动其他场景字段。
        /// 影响：立绘预览和详情文案会在刷新后同步更新。
        /// </summary>
        private void HandleSelectPortraitClicked()
        {
            SelectAssetFile(
                "选择立绘图片",
                PortraitFilters,
                pendingSceneConfig?.portraitAssetPath,
                storedPath => pendingSceneConfig.portraitAssetPath = storedPath,
                "立绘");
        }

        /// <summary>
        /// 用途：选择表情图片并回填到待保存配置。
        /// 约束：沿用立绘图片过滤规则，避免配置时选入无关文件。
        /// 影响：表情路径会立即进入待保存配置，后续保存与预览逻辑保持不变。
        /// </summary>
        private void HandleSelectExpressionClicked()
        {
            SelectAssetFile(
                "选择表情图片",
                PortraitFilters,
                pendingSceneConfig?.expressionAssetPath,
                storedPath => pendingSceneConfig.expressionAssetPath = storedPath,
                "表情");
        }

        /// <summary>
        /// 用途：处理背景和背景音乐这类直接挂在场景配置上的资源字段。
        /// 约束：只负责从文件系统取回 storedPath，不处理保存落盘。
        /// 影响：背景或背景音乐选择完成后，会立即刷新配置弹层的展示状态。
        /// </summary>
        private void SelectAssetFile(string dialogTitle, ExtensionFilter[] filters, string currentStoredPath, bool isBackground)
        {
            if (pendingSceneConfig == null)
            {
                return;
            }

            string initialDirectory = GetInitialDirectoryForPicker(currentStoredPath);
            string[] selectedFiles = StandaloneFileBrowser.OpenFilePanel(dialogTitle, initialDirectory, filters, false);
            if (selectedFiles == null || selectedFiles.Length == 0 || string.IsNullOrWhiteSpace(selectedFiles[0]))
            {
                return;
            }

            string storedPath = NormalizeStoredAssetPath(pendingProjectRootPath, selectedFiles[0]);
            if (isBackground)
            {
                pendingSceneConfig.backgroundAssetPath = storedPath;
            }
            else
            {
                pendingSceneConfig.bgmAssetPath = storedPath;
            }

            RefreshView();
            SetStatus(isBackground ? "已选择背景图片" : "已选择背景音乐");
        }

        /// <summary>
        /// 用途：处理立绘、表情这类共享文件选择流程的资源字段。
        /// 约束：调用方必须提供写回动作，避免这里耦合过多具体字段。
        /// 影响：不同资源字段可以复用同一套文件选择逻辑，减少主面板重复代码。
        /// </summary>
        private void SelectAssetFile(
            string dialogTitle,
            ExtensionFilter[] filters,
            string currentStoredPath,
            Action<string> assignStoredPath,
            string assetDisplayName)
        {
            if (pendingSceneConfig == null || assignStoredPath == null)
            {
                return;
            }

            string initialDirectory = GetInitialDirectoryForPicker(currentStoredPath);
            string[] selectedFiles = StandaloneFileBrowser.OpenFilePanel(dialogTitle, initialDirectory, filters, false);
            if (selectedFiles == null || selectedFiles.Length == 0 || string.IsNullOrWhiteSpace(selectedFiles[0]))
            {
                return;
            }

            assignStoredPath(NormalizeStoredAssetPath(pendingProjectRootPath, selectedFiles[0]));
            RefreshView();
            SetStatus($"已选择{assetDisplayName}");
        }

        /// <summary>
        /// 用途：清空背景或背景音乐路径，方便创作者快速撤销素材绑定。
        /// 约束：只清空当前字段，不额外删除磁盘文件或修改其他配置。
        /// 影响：清空后会立即刷新预览区域，避免界面仍显示旧素材。
        /// </summary>
        private void ClearAssetPath(bool isBackground)
        {
            if (pendingSceneConfig == null)
            {
                return;
            }

            if (isBackground)
            {
                pendingSceneConfig.backgroundAssetPath = string.Empty;
            }
            else
            {
                pendingSceneConfig.bgmAssetPath = string.Empty;
            }

            RefreshView();
            SetStatus(isBackground ? "已清空背景图片" : "已清空背景音乐");
        }

        /// <summary>
        /// 用途：清空主立绘路径。
        /// 约束：只影响当前待保存场景，不会改动角色配置或资源库内容。
        /// 影响：界面会立即去掉立绘相关预览与摘要。
        /// </summary>
        private void HandleClearPortraitClicked()
        {
            if (pendingSceneConfig == null)
            {
                return;
            }

            pendingSceneConfig.portraitAssetPath = string.Empty;
            RefreshView();
            SetStatus("已清空立绘");
        }

        /// <summary>
        /// 用途：清空表情路径。
        /// 约束：只清空场景配置上的表情引用，不删除任何资源文件。
        /// 影响：表情字段会回到空状态，保存后不再引用原素材。
        /// </summary>
        private void HandleClearExpressionClicked()
        {
            if (pendingSceneConfig == null)
            {
                return;
            }

            pendingSceneConfig.expressionAssetPath = string.Empty;
            RefreshView();
            SetStatus("已清空表情");
        }

        /// <summary>
        /// 用途：从资源库中选择背景图片。
        /// 约束：锁定为图片类型，避免误选非背景资源。
        /// 影响：资源库返回的 storedPath 会直接写回场景背景字段。
        /// </summary>
        private void HandleSelectBackgroundFromLibraryClicked()
        {
            SelectResourceFromLibrary(
                "从资源库选择背景",
                ResourceType.Image,
                pendingSceneConfig?.backgroundAssetPath,
                storedPath => pendingSceneConfig.backgroundAssetPath = storedPath,
                "背景");
        }

        /// <summary>
        /// 用途：从资源库中选择背景音乐。
        /// 约束：锁定为音频类型，避免资源类型不匹配。
        /// 影响：选中的 storedPath 会继续复用现有背景音乐保存逻辑。
        /// </summary>
        private void HandleSelectBgmFromLibraryClicked()
        {
            SelectResourceFromLibrary(
                "从资源库选择背景音乐",
                ResourceType.Audio,
                pendingSceneConfig?.bgmAssetPath,
                storedPath => pendingSceneConfig.bgmAssetPath = storedPath,
                "背景音乐");
        }

        /// <summary>
        /// 用途：从资源库中选择主立绘图片。
        /// 约束：只允许选择图片资源，避免内联编辑出现无效素材。
        /// 影响：立绘路径回填后会立即刷新场景配置弹层预览。
        /// </summary>
        private void HandleSelectPortraitFromLibraryClicked()
        {
            SelectResourceFromLibrary(
                "从资源库选择立绘",
                ResourceType.Image,
                pendingSceneConfig?.portraitAssetPath,
                storedPath => pendingSceneConfig.portraitAssetPath = storedPath,
                "立绘");
        }

        /// <summary>
        /// 用途：从资源库中选择表情图片。
        /// 约束：仍沿用 storedPath 回填，不改动现有 JSON 数据结构。
        /// 影响：表情资源可以与背景、立绘共用统一的资源库选择体验。
        /// </summary>
        private void HandleSelectExpressionFromLibraryClicked()
        {
            SelectResourceFromLibrary(
                "从资源库选择表情",
                ResourceType.Image,
                pendingSceneConfig?.expressionAssetPath,
                storedPath => pendingSceneConfig.expressionAssetPath = storedPath,
                "表情");
        }

        /// <summary>
        /// 用途：统一处理资源库选择结果回填，避免每个资源字段都直接耦合弹层细节。
        /// 约束：这里只接收 storedPath，不改动既有 JSON 结构和保存流程。
        /// 影响：场景配置面板后续新增资源字段时，可以继续复用这套资源库接入方式。
        /// </summary>
        private void SelectResourceFromLibrary(
            string dialogTitle,
            ResourceType resourceType,
            string currentStoredPath,
            Action<string> assignStoredPath,
            string assetDisplayName)
        {
            if (pendingSceneConfig == null || assignStoredPath == null)
            {
                return;
            }

            if (resourceBrowserOverlayPanel == null)
            {
                SetStatus("资源库选择器未就绪。", true);
                return;
            }

            resourceBrowserOverlayPanel.Show(dialogTitle, resourceType, currentStoredPath, storedPath =>
            {
                assignStoredPath(storedPath ?? string.Empty);
                RefreshView();
                SetStatus($"已从资源库选择{assetDisplayName}");
            });
        }

        /// <summary>
        /// 用途：优先把文件选择器定位到当前素材所在目录，减少创作者反复导航目录的成本。
        /// 约束：当前路径无效时依次回退到项目 Assets、项目根目录和工具根目录。
        /// 影响：场景配置里的资源选择操作会更连续，尤其适合频繁替换素材的编辑流程。
        /// </summary>
        private string GetInitialDirectoryForPicker(string storedPath)
        {
            string resolvedPath = ResolveStoredAssetAbsolutePath(storedPath);
            if (FileManager.Exists(resolvedPath))
            {
                return PathManager.NormalizePath(Path.GetDirectoryName(resolvedPath));
            }

            string projectAssetsDirectory = PathManager.GetProjectAssetsDirectoryByRoot(pendingProjectRootPath);
            if (DirectoryManager.Exists(projectAssetsDirectory))
            {
                return projectAssetsDirectory;
            }

            if (DirectoryManager.Exists(pendingProjectRootPath))
            {
                return pendingProjectRootPath;
            }

            return PathManager.ApplicationRootPath;
        }

        /// <summary>
        /// 用途：把 storedPath 解析成磁盘绝对路径，供文件选择器和预览逻辑复用。
        /// 约束：项目内相对路径按当前项目根目录拼接，绝对路径直接规范化返回。
        /// 影响：项目迁移后只要相对路径有效，资源选择和预览入口仍能找到正确文件。
        /// </summary>
        private string ResolveStoredAssetAbsolutePath(string storedPath)
        {
            if (string.IsNullOrWhiteSpace(storedPath))
            {
                return string.Empty;
            }

            if (Path.IsPathRooted(storedPath))
            {
                return PathManager.NormalizePath(storedPath);
            }

            return PathManager.Combine(pendingProjectRootPath, storedPath);
        }

        /// <summary>
        /// 用途：统一规范资源保存路径，项目内素材转为相对路径，项目外素材保留绝对路径。
        /// 约束：空路径直接返回空串，避免把无效值写入配置。
        /// 影响：项目目录迁移后，项目内资源的引用仍能稳定跟随项目一起移动。
        /// </summary>
        private string NormalizeStoredAssetPath(string projectRootPath, string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            string trimmedPath = path.Trim();
            if (!Path.IsPathRooted(trimmedPath))
            {
                return trimmedPath.Replace('\\', '/');
            }

            string normalizedPath = PathManager.NormalizePath(trimmedPath);
            if (string.IsNullOrWhiteSpace(projectRootPath))
            {
                return normalizedPath;
            }

            return PathManager.IsPathUnderRoot(projectRootPath, normalizedPath)
                ? PathManager.GetRelativePath(projectRootPath, normalizedPath)
                : normalizedPath;
        }

        /// <summary>
        /// 用途：在未显式打开项目时，仍能根据场景文件路径反推出项目根目录。
        /// 约束：优先使用当前已打开项目路径，避免跨项目误解析。
        /// 影响：场景配置面板在独立打开某个场景配置文件时，仍能保持路径解析稳定。
        /// </summary>
        private string ResolveProjectRootPath(string sceneFilePath)
        {
            if (!string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath))
            {
                return ProjectLoader.CurrentProjectRootPath;
            }

            return PathManager.GetProjectRootPathBySceneFilePath(sceneFilePath);
        }
    }
}
