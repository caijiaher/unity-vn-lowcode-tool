using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Projects;

namespace VisualNovelTool.Runtime.Scenes
{
    /// <summary>
    /// 场景创建结果数据传输对象，用于在场景创建器和调用方之间传递新建场景信息。
    /// </summary>
    public sealed class SceneCreationResult
    {
        // 场景配置对象包含场景 ID、名称和功能配置，是后续列表刷新与配置编辑的基础数据。
        public SceneConfig SceneConfig;

        // 场景配置文件完整路径用于后续保存、选中和重新加载。
        public string SceneFilePath;
    }

    public sealed class SceneCreator : MonoBehaviour
    {
        // 新建场景按钮来自固定场景 UI，由创建器统一绑定点击逻辑。
        private Button createSceneButton;

        private bool initialized;

        public event Action<SceneCreationResult> SceneCreated;

        public event Action<string> SceneCreateFailed;

        public void Initialize()
        {
            if (initialized)
            {
                return;
            }

            CacheUiReferences();
            RegisterButtonEvents();
            SetInteractable(!string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath));
            initialized = true;
        }

        public void SetInteractable(bool interactable)
        {
            if (createSceneButton != null)
            {
                createSceneButton.interactable = interactable;
            }
        }

        public void ClearInput()
        {
            // 当前版本已移除场景详情区的新建名称输入框，这里保留空实现，
            // 以兼容外部仍调用 ClearInput 的流程，避免接口层回归。
        }

        public bool TryCreateScene(
            string projectRootPath,
            string sceneName,
            out SceneCreationResult result,
            out string errorMessage)
        {
            result = null;
            errorMessage = string.Empty;

            string normalizedProjectRootPath = PathManager.NormalizePath(projectRootPath);
            if (string.IsNullOrWhiteSpace(normalizedProjectRootPath))
            {
                errorMessage = "当前尚未打开项目，无法创建场景。";
                return false;
            }

            if (!DirectoryManager.Exists(normalizedProjectRootPath))
            {
                errorMessage = $"项目目录不存在: {normalizedProjectRootPath}";
                return false;
            }

            string trimmedSceneName = sceneName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmedSceneName))
            {
                errorMessage = "场景名称不能为空。";
                return false;
            }

            char[] invalidChars = Path.GetInvalidFileNameChars();
            if (trimmedSceneName.IndexOfAny(invalidChars) >= 0)
            {
                errorMessage = $"场景名称包含非法字符: {trimmedSceneName}";
                return false;
            }

            string sceneDirectoryPath = PathManager.GetProjectSceneConfigsDirectoryByRoot(normalizedProjectRootPath);
            string sceneFilePath = PathManager.GetSceneJsonPathByRoot(normalizedProjectRootPath, trimmedSceneName);

            if (FileManager.Exists(sceneFilePath))
            {
                errorMessage = $"已存在同名场景: {trimmedSceneName}";
                return false;
            }

            try
            {
                DirectoryManager.CreateDirectory(sceneDirectoryPath);

                SceneConfig sceneConfig = SceneConfig.CreateNew(trimmedSceneName);
                sceneConfig.sortOrder = GetNextSortOrder(sceneDirectoryPath);
                FileManager.WriteJson(sceneFilePath, sceneConfig);

                result = new SceneCreationResult
                {
                    SceneConfig = sceneConfig,
                    SceneFilePath = sceneFilePath
                };
                return true;
            }
            catch (Exception exception)
            {
                // 创建失败时清理半成品文件，避免场景列表里残留无法读取的 JSON。
                FileManager.DeleteFile(sceneFilePath);
                errorMessage = $"创建场景失败: {exception.Message}";
                return false;
            }
        }

        private void CacheUiReferences()
        {
            // 优先绑定右上角按钮组里的新建按钮，旧路径作为兼容兜底。
            createSceneButton =
                TryRequireChild<Button>("WorkspaceRoot/SceneManagementRoot/SceneDetailSection/CreateSceneButton");
            if (createSceneButton == null)
            {
                createSceneButton =
                    TryRequireChild<Button>(
                        "WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneActionButtonsRoot/CreateSceneButton");
            }

            if (createSceneButton == null)
            {
                throw new InvalidOperationException("找不到新建场景按钮节点：SceneDetailSection/CreateSceneButton");
            }
        }

        private void RegisterButtonEvents()
        {
            createSceneButton.onClick.RemoveAllListeners();
            createSceneButton.onClick.AddListener(HandleCreateClicked);
        }

        private void HandleCreateClicked()
        {
            string targetSceneName = GetTargetSceneName();
            if (!TryCreateScene(ProjectLoader.CurrentProjectRootPath, targetSceneName, out SceneCreationResult result,
                    out string errorMessage))
            {
                SceneCreateFailed?.Invoke(errorMessage);
                return;
            }

            ClearInput();
            SceneCreated?.Invoke(result);
        }

        private string GetTargetSceneName()
        {
            // 当前主界面已移除新建名称输入框，因此统一使用时间戳自动命名；
            // 若需要自定义名称，创作者可在场景配置弹层内修改后保存。
            return $"新建场景_{DateTime.Now:yyyyMMdd_HHmmss_fff}";
        }

        private int GetNextSortOrder(string sceneDirectoryPath)
        {
            string[] sceneFiles = DirectoryManager.GetFiles(sceneDirectoryPath, "*.json", false);
            int maxSortOrder = -1;

            for (int i = 0; i < sceneFiles.Length; i++)
            {
                if (!FileManager.TryReadJson(sceneFiles[i], out SceneConfig sceneConfig) || sceneConfig == null)
                {
                    continue;
                }

                maxSortOrder = Mathf.Max(maxSortOrder, sceneConfig.sortOrder);
            }

            return maxSortOrder + 1;
        }

        private T TryRequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            if (target == null)
            {
                return null;
            }

            return target.GetComponent<T>();
        }
    }
}
