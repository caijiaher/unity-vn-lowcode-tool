using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using VisualNovelTool.Runtime.Core.UI;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Projects;

namespace VisualNovelTool.Runtime.Scenes
{
    public sealed class SceneDeleter : MonoBehaviour
    {
        // 删除确认层直接来自场景固定 UI，运行时只负责填充删除说明和按钮状态。
        private RectTransform overlayRoot;

        // 标题文本用于区分“正常确认删除”和“检测到引用阻止删除”两种状态。
        private Text titleText;

        // 提示文本用于明确删除影响范围，并显示检测到的引用文件列表。
        private Text messageText;

        // 取消按钮在无引用时代表“取消”，有引用时代表“关闭”。
        private Button cancelButton;

        // 确认按钮只有在未发现剧本引用时才允许点击执行删除。
        private Button confirmButton;

        private Action<SceneConfig> deleteSuccessCallback;
        private Action<string> deleteFailedCallback;
        private SceneConfig pendingSceneConfig;
        private string pendingSceneFilePath;
        private bool initialized;

        public void Initialize()
        {
            if (initialized)
            {
                return;
            }

            CacheUiReferences();
            RegisterButtonEvents();
            Hide();
            initialized = true;
        }

        public void Show(SceneConfig sceneConfig, string sceneFilePath, Action<SceneConfig> onDeleted, Action<string> onDeleteFailed)
        {
            Initialize();

            pendingSceneConfig = sceneConfig;
            pendingSceneFilePath = PathManager.NormalizePath(sceneFilePath);
            deleteSuccessCallback = onDeleted;
            deleteFailedCallback = onDeleteFailed;

            SceneDeleteCheckResult deleteCheckResult = AnalyzeSceneDeletion(sceneConfig, pendingSceneFilePath);
            if (deleteCheckResult.HasReferences)
            {
                titleText.text = "无法删除场景";
                messageText.color = UIStyles.DangerTitle;
                messageText.text = BuildReferenceBlockedMessage(sceneConfig, pendingSceneFilePath, deleteCheckResult);
                SetButtonText(cancelButton, "关闭");
                SetButtonText(confirmButton, "先处理引用");
                confirmButton.interactable = false;
            }
            else
            {
                titleText.text = "删除场景";
                messageText.color = UIStyles.TextPrimary;
                messageText.text =
                    $"确认删除场景 \"{GetSceneDisplayName(sceneConfig)}\"？\n\n" +
                    "该操作会删除对应的场景 JSON 文件，且无法撤销。";
                SetButtonText(cancelButton, "取消");
                SetButtonText(confirmButton, "确认删除");
                confirmButton.interactable = true;
            }

            overlayRoot.gameObject.SetActive(true);
        }

        public void Hide()
        {
            if (overlayRoot != null)
            {
                overlayRoot.gameObject.SetActive(false);
            }

            pendingSceneConfig = null;
            pendingSceneFilePath = string.Empty;
            deleteSuccessCallback = null;
            deleteFailedCallback = null;
        }

        public bool TryDeleteScene(SceneConfig sceneConfig, string sceneFilePath, out string errorMessage)
        {
            errorMessage = string.Empty;

            string normalizedSceneFilePath = PathManager.NormalizePath(sceneFilePath);
            if (sceneConfig == null)
            {
                errorMessage = "未找到要删除的场景配置。";
                return false;
            }

            if (!FileManager.Exists(normalizedSceneFilePath))
            {
                errorMessage = $"场景文件不存在: {normalizedSceneFilePath}";
                return false;
            }

            SceneDeleteCheckResult deleteCheckResult = AnalyzeSceneDeletion(sceneConfig, normalizedSceneFilePath);
            if (deleteCheckResult.HasReferences)
            {
                errorMessage = BuildReferenceBlockedMessage(sceneConfig, normalizedSceneFilePath, deleteCheckResult);
                return false;
            }

            bool deleted = FileManager.DeleteFile(normalizedSceneFilePath);
            if (!deleted)
            {
                errorMessage = $"删除场景失败: {normalizedSceneFilePath}";
                return false;
            }

            return true;
        }

        private void CacheUiReferences()
        {
            overlayRoot = RequireChild<RectTransform>("ProjectModalLayer/DeleteSceneOverlay");
            titleText = RequireChild<Text>("ProjectModalLayer/DeleteSceneOverlay/DeleteSceneDialog/DeleteTitleText");
            messageText = RequireChild<Text>("ProjectModalLayer/DeleteSceneOverlay/DeleteSceneDialog/DeleteMessageText");
            cancelButton = RequireChild<Button>("ProjectModalLayer/DeleteSceneOverlay/DeleteSceneDialog/DeleteButtons/DeleteCancelButton");
            confirmButton = RequireChild<Button>("ProjectModalLayer/DeleteSceneOverlay/DeleteSceneDialog/DeleteButtons/DeleteConfirmButton");
        }

        private void RegisterButtonEvents()
        {
            cancelButton.onClick.RemoveAllListeners();
            cancelButton.onClick.AddListener(Hide);

            confirmButton.onClick.RemoveAllListeners();
            confirmButton.onClick.AddListener(HandleConfirmClicked);
        }

        private void HandleConfirmClicked()
        {
            if (!TryDeleteScene(pendingSceneConfig, pendingSceneFilePath, out string errorMessage))
            {
                deleteFailedCallback?.Invoke(errorMessage);
                return;
            }

            SceneConfig deletedSceneConfig = pendingSceneConfig;
            deleteSuccessCallback?.Invoke(deletedSceneConfig);
            Hide();
        }

        private SceneDeleteCheckResult AnalyzeSceneDeletion(SceneConfig sceneConfig, string sceneFilePath)
        {
            SceneDeleteCheckResult result = new SceneDeleteCheckResult();

            if (sceneConfig == null || string.IsNullOrWhiteSpace(sceneFilePath))
            {
                return result;
            }

            string projectRootPath = ResolveProjectRootPath(sceneFilePath);
            string scenarioRootPath = PathManager.GetProjectScenarioDirectoryByRoot(projectRootPath);
            string sceneConfigsRootPath = PathManager.GetProjectSceneConfigsDirectoryByRoot(projectRootPath);
            if (!DirectoryManager.Exists(scenarioRootPath))
            {
                return result;
            }

            ScanFilesForReferences(result, DirectoryManager.GetFiles(scenarioRootPath, "*.json", true), sceneConfig, sceneFilePath, sceneConfigsRootPath);
            ScanFilesForReferences(result, DirectoryManager.GetFiles(scenarioRootPath, "*.txt", true), sceneConfig, sceneFilePath, sceneConfigsRootPath);
            return result;
        }

        private void ScanFilesForReferences(
            SceneDeleteCheckResult result,
            string[] candidateFiles,
            SceneConfig sceneConfig,
            string sceneFilePath,
            string sceneConfigsRootPath)
        {
            for (int i = 0; i < candidateFiles.Length; i++)
            {
                string candidateFilePath = PathManager.NormalizePath(candidateFiles[i]);
                if (PathsEqual(candidateFilePath, sceneFilePath))
                {
                    continue;
                }

                if (PathManager.IsPathUnderRoot(sceneConfigsRootPath, candidateFilePath))
                {
                    continue;
                }

                if (!FileManager.TryReadAllText(candidateFilePath, out string fileContent))
                {
                    continue;
                }

                // 当前项目还没有完整剧本结构，这里先扫描 Scenario 下的 json/txt 内容，保守阻止误删被引用场景。
                if (!ContainsSceneReference(fileContent, sceneConfig))
                {
                    continue;
                }

                result.ReferencedFilePaths.Add(candidateFilePath);
            }
        }

        private bool ContainsSceneReference(string fileContent, SceneConfig sceneConfig)
        {
            if (string.IsNullOrWhiteSpace(fileContent) || sceneConfig == null)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(sceneConfig.sceneId) &&
                fileContent.IndexOf(sceneConfig.sceneId, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return !string.IsNullOrWhiteSpace(sceneConfig.sceneName) &&
                   fileContent.IndexOf(sceneConfig.sceneName, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private string BuildReferenceBlockedMessage(SceneConfig sceneConfig, string sceneFilePath, SceneDeleteCheckResult deleteCheckResult)
        {
            string projectRootPath = ResolveProjectRootPath(sceneFilePath);
            List<string> displayPaths = new List<string>();
            int maxDisplayCount = Mathf.Min(deleteCheckResult.ReferencedFilePaths.Count, 6);

            for (int i = 0; i < maxDisplayCount; i++)
            {
                displayPaths.Add(PathManager.GetRelativePath(projectRootPath, deleteCheckResult.ReferencedFilePaths[i]));
            }

            string suffix = deleteCheckResult.ReferencedFilePaths.Count > maxDisplayCount
                ? $"\n等 {deleteCheckResult.ReferencedFilePaths.Count} 个文件。"
                : string.Empty;

            return
                $"场景 \"{GetSceneDisplayName(sceneConfig)}\" 仍被剧本文件引用，暂时不能删除。\n\n" +
                "请先清理以下引用后再删除：\n" +
                $"{string.Join("\n", displayPaths)}" +
                suffix;
        }

        private string ResolveProjectRootPath(string sceneFilePath)
        {
            if (!string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath))
            {
                return ProjectLoader.CurrentProjectRootPath;
            }

            return PathManager.GetProjectRootPathBySceneFilePath(sceneFilePath);
        }

        private string GetSceneDisplayName(SceneConfig sceneConfig)
        {
            return sceneConfig != null && !string.IsNullOrWhiteSpace(sceneConfig.sceneName)
                ? sceneConfig.sceneName
                : "未命名场景";
        }

        private bool PathsEqual(string left, string right)
        {
            return string.Equals(
                PathManager.NormalizePath(left),
                PathManager.NormalizePath(right),
                StringComparison.OrdinalIgnoreCase);
        }

        private void SetButtonText(Button button, string text)
        {
            Text label = button != null ? button.GetComponentInChildren<Text>(true) : null;
            if (label != null)
            {
                label.text = text;
            }
        }

        private T RequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            if (target == null)
            {
                throw new InvalidOperationException($"找不到删除场景节点: {path}");
            }

            T component = target.GetComponent<T>();
            if (component == null)
            {
                throw new InvalidOperationException($"节点缺少组件 {typeof(T).Name}: {path}");
            }

            return component;
        }

        private sealed class SceneDeleteCheckResult
        {
            public readonly List<string> ReferencedFilePaths = new List<string>();

            public bool HasReferences => ReferencedFilePaths.Count > 0;
        }
    }
}
