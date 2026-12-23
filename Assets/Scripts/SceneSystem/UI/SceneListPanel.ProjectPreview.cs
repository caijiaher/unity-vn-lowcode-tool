using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using VisualNovelTool.Runtime.Projects;
using VisualNovelTool.Runtime.Scenes.Execution;

namespace VisualNovelTool.Runtime.Scenes.UI
{
    public sealed partial class SceneListPanel
    {
        /// <summary>
        /// 项目预览按钮复用现有配置按钮样式。
        /// 用途：从场景列表的首个场景直接进入整条剧情预览，而不是只预览单个场景。
        /// </summary>
        private void EnsurePreviewProjectButton()
        {
            if (previewProjectButton != null || openSceneConfigButton == null || sceneActionButtonsRoot == null)
            {
                return;
            }

            previewProjectButton = Instantiate(openSceneConfigButton, sceneActionButtonsRoot);
            previewProjectButton.gameObject.name = "PreviewProjectButton";
            previewProjectButton.gameObject.SetActive(true);
            previewProjectButton.onClick.RemoveAllListeners();
            previewProjectButton.onClick.AddListener(HandlePreviewProjectClicked);

            Text label = previewProjectButton.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.text = "预览项目";
                label.fontSize = 15;
            }
        }

        /// <summary>
        /// 从场景列表的第一个场景进入整条剧情预览。
        /// 用途：以当前列表顺序的首场景作为项目默认入口，减少额外配置步骤。
        /// </summary>
        private void HandlePreviewProjectClicked()
        {
            if (!TryResolveProjectPreviewEntry(out SceneEntry startSceneEntry, out string errorMessage))
            {
                ShowStatus(errorMessage, true, logToConsole: false);
                return;
            }

            SceneRuntimeExecutor runtimeExecutor = GetComponent<SceneRuntimeExecutor>() ?? gameObject.AddComponent<SceneRuntimeExecutor>();
            runtimeExecutor.ExecuteScene(startSceneEntry.SceneConfig.Clone(), ProjectLoader.CurrentProjectRootPath);
            ShowStatus($"已从项目首场景进入预览：{startSceneEntry.SceneConfig.sceneName}", logToConsole: false);
        }

        /// <summary>
        /// 解析项目预览入口场景。
        /// 用途：统一校验“当前已打开项目且场景列表不为空”，并返回列表中的第一个场景。
        /// </summary>
        private bool TryResolveProjectPreviewEntry(out SceneEntry startSceneEntry, out string errorMessage)
        {
            startSceneEntry = null;
            errorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath))
            {
                errorMessage = "当前未打开项目，无法进入项目预览。";
                return false;
            }

            List<SceneEntry> entries = LoadSceneEntries(ProjectLoader.CurrentProjectRootPath);
            if (entries.Count == 0)
            {
                errorMessage = "当前项目还没有场景，无法进入项目预览。";
                return false;
            }

            startSceneEntry = entries[0];
            return startSceneEntry != null && startSceneEntry.SceneConfig != null;
        }
    }
}
