using System;
using UnityEngine;
using UnityEngine.UI;
using VisualNovelTool.Runtime.IO;

namespace VisualNovelTool.Runtime.Projects
{
    public sealed class ProjectDeleter : MonoBehaviour
    {
        // 删除确认层直接来自场景固定 UI，运行时只负责填充文本和响应按钮。
        private RectTransform overlayRoot;

        // 确认文本会明确告诉用户将删除哪个项目，避免路径误删。
        private Text messageText;

        private Action deleteSuccessCallback;
        private Action<string> deleteFailedCallback;
        private ProjectConfig pendingProjectConfig;
        private string pendingProjectRootPath;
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

        public void Show(ProjectConfig projectConfig, string projectRootPath, Action onDeleted, Action<string> onDeleteFailed)
        {
            Initialize();

            pendingProjectConfig = projectConfig;
            pendingProjectRootPath = PathManager.NormalizePath(projectRootPath);
            deleteSuccessCallback = onDeleted;
            deleteFailedCallback = onDeleteFailed;

            string projectName = projectConfig != null ? projectConfig.projectName : "未知项目";
            messageText.text = $"确认删除项目 \"{projectName}\"？\n\n该操作会删除整个项目文件夹，无法撤销。";
            overlayRoot.gameObject.SetActive(true);
        }

        public void Hide()
        {
            if (overlayRoot != null)
            {
                overlayRoot.gameObject.SetActive(false);
            }

            pendingProjectConfig = null;
            pendingProjectRootPath = string.Empty;
            deleteSuccessCallback = null;
            deleteFailedCallback = null;
        }

        public bool TryDeleteProject(ProjectConfig projectConfig, string projectRootPath, out string errorMessage)
        {
            errorMessage = string.Empty;
            string normalizedProjectRootPath = PathManager.NormalizePath(projectRootPath);

            if (!DirectoryManager.Exists(normalizedProjectRootPath))
            {
                errorMessage = $"项目目录不存在: {normalizedProjectRootPath}";
                return false;
            }

            bool deleted = DirectoryManager.DeleteDirectory(normalizedProjectRootPath, true);
            if (!deleted)
            {
                errorMessage = $"删除项目失败: {normalizedProjectRootPath}";
                return false;
            }

            ToolsConfig toolsConfig = ToolsConfig.Load();
            toolsConfig.RemoveRecentProject(normalizedProjectRootPath);
            toolsConfig.Save();

            if (string.Equals(ProjectLoader.CurrentProjectRootPath, normalizedProjectRootPath, StringComparison.OrdinalIgnoreCase))
            {
                ProjectLoader.ClearLoadedProjectState();
            }

            return true;
        }

        private void CacheUiReferences()
        {
            overlayRoot = RequireChild<RectTransform>("ProjectModalLayer/DeleteProjectOverlay");
            messageText = RequireChild<Text>("ProjectModalLayer/DeleteProjectOverlay/DeleteProjectDialog/DeleteMessageText");

            Button cancelButton = RequireChild<Button>("ProjectModalLayer/DeleteProjectOverlay/DeleteProjectDialog/DeleteButtons/DeleteCancelButton");
            Button confirmButton = RequireChild<Button>("ProjectModalLayer/DeleteProjectOverlay/DeleteProjectDialog/DeleteButtons/DeleteConfirmButton");

            cancelButton.onClick.RemoveAllListeners();
            cancelButton.onClick.AddListener(Hide);

            confirmButton.onClick.RemoveAllListeners();
            confirmButton.onClick.AddListener(HandleConfirmClicked);
        }

        private void RegisterButtonEvents()
        {
        }

        private void HandleConfirmClicked()
        {
            if (!TryDeleteProject(pendingProjectConfig, pendingProjectRootPath, out string errorMessage))
            {
                deleteFailedCallback?.Invoke(errorMessage);
                return;
            }

            deleteSuccessCallback?.Invoke();
            Hide();
        }

        private T RequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            if (target == null)
            {
                throw new InvalidOperationException($"找不到删除弹窗节点: {path}");
            }

            T component = target.GetComponent<T>();
            if (component == null)
            {
                throw new InvalidOperationException($"节点缺少组件 {typeof(T).Name}: {path}");
            }

            return component;
        }
    }
}
