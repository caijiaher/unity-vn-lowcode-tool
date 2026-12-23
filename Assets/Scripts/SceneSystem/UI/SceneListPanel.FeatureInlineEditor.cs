#if false
using System;
using System.Collections.Generic;
using System.IO;
using SFB;
using UnityEngine;
using UnityEngine.UI;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Projects;
using VisualNovelTool.Runtime.ResourceManagement;
using VisualNovelTool.Runtime.ResourceManagement.UI;

namespace VisualNovelTool.Runtime.Scenes.UI
{
    /// <summary>
    /// 场景面板的功能内联编辑分块。
    /// 用途：集中管理“功能项编辑器注册 + 内联UI构建 + 保存落盘”逻辑，避免主面板类继续膨胀。
    /// 约束：仅做功能编辑相关职责，不改动场景列表刷新、拖拽排序等主流程行为。
    /// </summary>
    public sealed partial class SceneListPanel
    {
        // 初始化功能内联编辑器注册表：新增功能时优先在注册器扩展，避免回到主面板写大分支。
        private void InitializeInlineFeatureEditors()
        {
            inlineFeatureEditors.Clear();
            IReadOnlyList<SceneFeatureDefinition> featureDefinitions = SceneFeatureDefinitionRegistry.GetDefinitions();
            for (int i = 0; i < featureDefinitions.Count; i++)
            {
                RegisterInlineFeatureEditor(featureDefinitions[i]);
            }
        }

        // 统一注册入口：先规范化 featureId，再放入映射表，避免大小写和别名导致重复键。
        private void RegisterInlineFeatureEditor(ISceneFeatureInlineEditor inlineEditor)
        {
            if (inlineEditor == null)
            {
                return;
            }

            string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(inlineEditor.FeatureId);
            if (string.IsNullOrWhiteSpace(normalizedFeatureId))
            {
                return;
            }

            inlineFeatureEditors[normalizedFeatureId] = inlineEditor;
        }

        // 功能项在列表内直接展示对应配置控件，降低“先选功能再找配置入口”的操作成本。
        private void BuildInlineFeatureEditor(Button itemButton, SceneFeatureConfig featureConfig, Font editorFont)
        {
            if (itemButton == null || featureConfig == null || selectedSceneEntry == null || selectedSceneEntry.SceneConfig == null)
            {
                return;
            }

            RectTransform editorRoot = EnsureFeatureEditorRoot(itemButton);
            ClearFeatureEditorRoot(editorRoot);

            string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(featureConfig.featureId);
            if (inlineFeatureEditors.TryGetValue(normalizedFeatureId, out ISceneFeatureInlineEditor inlineEditor))
            {
                SceneFeatureInlineEditorContext context = CreateInlineEditorContext(editorRoot, editorFont, featureConfig);
                inlineEditor.Build(context);
                AppendSupplementalResourceLibraryButtons(editorRoot, featureConfig);
            }
            else
            {
                CreateEditorText(editorRoot, editorFont, "该功能暂未提供内联配置。", 14, new Color(0.92f, 0.79f, 0.37f, 1f));
            }

            // ??????????????????????????????
            itemLayoutElement.preferredHeight = Mathf.Max(116f, 78f + preferredEditorHeight);
        }

        // ???????????????????? UI ???????????????
        private SceneFeatureInlineEditorContext CreateInlineEditorContext(RectTransform editorRoot, Font editorFont, SceneFeatureConfig featureConfig)
        {
            return new SceneFeatureInlineEditorContext(
                editorRoot,
                editorFont,
                selectedSceneEntry.SceneConfig,
                featureConfig,
                TryPersistSelectedSceneConfig,
                SelectFeatureAssetFile,
                SelectFeatureResourceFromLibrary,
                CreateEditorText,
                CreateEditorInputField,
                CreateEditorButtonRow,
                CreateEditorButton,
                GetDisplayValue);
        }

        // ????????????????????????????????????
        private void AppendSupplementalResourceLibraryButtons(RectTransform editorRoot, SceneFeatureConfig featureConfig)
        {
            if (editorRoot == null || featureConfig == null)
            {
                return;
            }

            string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(featureConfig.featureId);
            if (!string.Equals(normalizedFeatureId, "CornerPortrait", StringComparison.Ordinal))
            {
                return;
            }

            CornerPortraitParameters parameters = featureConfig.GetParameters<CornerPortraitParameters>();
            RectTransform resourceLibraryRow = CreateEditorButtonRow(editorRoot);
            resourceLibraryRow.SetSiblingIndex(Mathf.Min(2, editorRoot.childCount - 1));
            CreateEditorButton(resourceLibraryRow, editorFont, "Library", new Color(0.2f, 0.47f, 0.66f, 1f), () =>
            {
                SelectFeatureResourceFromLibrary(ResourceType.Image, parameters.portraitAssetPath, storedPath =>
                {
                    CornerPortraitParameters changed = featureConfig.GetParameters<CornerPortraitParameters>();
                    changed.portraitAssetPath = storedPath ?? string.Empty;
                    featureConfig.SetParameters(changed);
                    TryPersistSelectedSceneConfig("Corner portrait library selection updated.", refreshFeatureList: true);
                }, "Select Corner Portrait From Library");
            });
        }

        private void SelectFeatureResourceFromLibrary(
            ResourceType resourceType,
            string currentStoredPath,
            Action<string> assignStoredPath,
            string dialogTitle)
        {
            if (assignStoredPath == null)
            {
                return;
            }

            ResourceBrowserOverlayPanel resourceBrowserOverlayPanel = GetComponent<ResourceBrowserOverlayPanel>();
            if (resourceBrowserOverlayPanel == null)
            {
                SetStatus("Resource browser overlay is missing.", true);
                return;
            }

            resourceBrowserOverlayPanel.Show(dialogTitle, resourceType, currentStoredPath, storedPath =>
            {
                assignStoredPath(storedPath ?? string.Empty);
            });
        }

                SetStatus("鏈壘鍒拌祫婧愬簱閫夋嫨寮瑰眰銆?, true);
                return;
            }

            resourceBrowserOverlayPanel.Show(dialogTitle, resourceType, currentStoredPath, storedPath =>
            {
                assignStoredPath(storedPath ?? string.Empty);
            });
        }

        private RectTransform EnsureFeatureEditorRoot(Button itemButton)
        {
            Transform existingRoot = itemButton.transform.Find("FeatureEditorRoot");
            if (existingRoot != null)
            {
                return (RectTransform)existingRoot;
            }

            GameObject rootObject = new GameObject("FeatureEditorRoot", typeof(RectTransform),
                typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            RectTransform rootRectTransform = rootObject.GetComponent<RectTransform>();
            rootRectTransform.SetParent(itemButton.transform, false);
            rootRectTransform.anchorMin = new Vector2(0f, 1f);
            rootRectTransform.anchorMax = new Vector2(1f, 1f);
            rootRectTransform.pivot = new Vector2(0.5f, 1f);
            rootRectTransform.anchoredPosition = new Vector2(0f, -40f);
            rootRectTransform.sizeDelta = new Vector2(-24f, 0f);

            VerticalLayoutGroup layoutGroup = rootObject.GetComponent<VerticalLayoutGroup>();
            layoutGroup.padding = new RectOffset(0, 0, 0, 0);
            layoutGroup.spacing = 6f;
            layoutGroup.childAlignment = TextAnchor.UpperLeft;
            layoutGroup.childControlWidth = true;
            layoutGroup.childControlHeight = true;
            layoutGroup.childForceExpandWidth = true;
            layoutGroup.childForceExpandHeight = false;

            ContentSizeFitter contentSizeFitter = rootObject.GetComponent<ContentSizeFitter>();
            contentSizeFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            contentSizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return rootRectTransform;
        }

        private void ClearFeatureEditorRoot(RectTransform editorRoot)
        {
            if (editorRoot == null)
            {
                return;
            }

            for (int i = editorRoot.childCount - 1; i >= 0; i--)
            {
                Destroy(editorRoot.GetChild(i).gameObject);
            }
        }

        private Text CreateEditorText(RectTransform parent, Font font, string text, int fontSize, Color color)
        {
            GameObject textObject = new GameObject("EditorText", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(Text), typeof(LayoutElement));
            RectTransform textRectTransform = textObject.GetComponent<RectTransform>();
            textRectTransform.SetParent(parent, false);

            Text uiText = textObject.GetComponent<Text>();
            uiText.font = font;
            uiText.fontSize = fontSize;
            uiText.alignment = TextAnchor.MiddleLeft;
            uiText.color = color;
            uiText.horizontalOverflow = HorizontalWrapMode.Wrap;
            uiText.verticalOverflow = VerticalWrapMode.Overflow;
            uiText.text = text;

            LayoutElement layoutElement = textObject.GetComponent<LayoutElement>();
            layoutElement.preferredHeight = Mathf.Max(20f, fontSize + 8f);
            return uiText;
        }

        private InputField CreateEditorInputField(
            RectTransform parent,
            Font font,
            string placeholder,
            string value,
            bool multiLine,
            Action<string> onEndEdit)
        {
            GameObject inputObject = new GameObject("EditorInputField", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(Image), typeof(InputField), typeof(LayoutElement));
            RectTransform inputRectTransform = inputObject.GetComponent<RectTransform>();
            inputRectTransform.SetParent(parent, false);

            Image inputBackground = inputObject.GetComponent<Image>();
            inputBackground.color = new Color(0.1f, 0.13f, 0.2f, 0.95f);

            LayoutElement layoutElement = inputObject.GetComponent<LayoutElement>();
            layoutElement.preferredHeight = multiLine ? 86f : 34f;

            InputField inputField = inputObject.GetComponent<InputField>();
            inputField.lineType = multiLine ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;

            GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform textRectTransform = textObject.GetComponent<RectTransform>();
            textRectTransform.SetParent(inputRectTransform, false);
            textRectTransform.anchorMin = new Vector2(0f, 0f);
            textRectTransform.anchorMax = new Vector2(1f, 1f);
            textRectTransform.offsetMin = new Vector2(10f, 6f);
            textRectTransform.offsetMax = new Vector2(-10f, -6f);

            Text textComponent = textObject.GetComponent<Text>();
            textComponent.font = font;
            textComponent.fontSize = 14;
            textComponent.alignment = TextAnchor.UpperLeft;
            textComponent.color = new Color(0.93f, 0.95f, 1f, 1f);
            textComponent.supportRichText = false;

            GameObject placeholderObject =
                new GameObject("Placeholder", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform placeholderRectTransform = placeholderObject.GetComponent<RectTransform>();
            placeholderRectTransform.SetParent(inputRectTransform, false);
            placeholderRectTransform.anchorMin = new Vector2(0f, 0f);
            placeholderRectTransform.anchorMax = new Vector2(1f, 1f);
            placeholderRectTransform.offsetMin = new Vector2(10f, 6f);
            placeholderRectTransform.offsetMax = new Vector2(-10f, -6f);

            Text placeholderText = placeholderObject.GetComponent<Text>();
            placeholderText.font = font;
            placeholderText.fontSize = 14;
            placeholderText.alignment = TextAnchor.UpperLeft;
            placeholderText.color = new Color(0.56f, 0.63f, 0.78f, 0.9f);
            placeholderText.text = placeholder;

            inputField.textComponent = textComponent;
            inputField.placeholder = placeholderText;
            inputField.text = value ?? string.Empty;
            inputField.onEndEdit.RemoveAllListeners();
            inputField.onEndEdit.AddListener(changedValue => onEndEdit?.Invoke(changedValue ?? string.Empty));
            return inputField;
        }

        private RectTransform CreateEditorButtonRow(RectTransform parent)
        {
            GameObject rowObject = new GameObject("EditorButtonRow", typeof(RectTransform),
                typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            RectTransform rowRectTransform = rowObject.GetComponent<RectTransform>();
            rowRectTransform.SetParent(parent, false);

            HorizontalLayoutGroup rowLayoutGroup = rowObject.GetComponent<HorizontalLayoutGroup>();
            rowLayoutGroup.spacing = 8f;
            rowLayoutGroup.childAlignment = TextAnchor.MiddleLeft;
            rowLayoutGroup.childControlWidth = false;
            rowLayoutGroup.childControlHeight = true;
            rowLayoutGroup.childForceExpandWidth = false;
            rowLayoutGroup.childForceExpandHeight = false;

            LayoutElement layoutElement = rowObject.GetComponent<LayoutElement>();
            layoutElement.preferredHeight = 34f;
            return rowRectTransform;
        }

        private Button CreateEditorButton(RectTransform parent, Font font, string label, Color backgroundColor,
            Action onClick)
        {
            GameObject buttonObject = new GameObject("EditorButton", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(Image), typeof(Button), typeof(LayoutElement));
            RectTransform buttonRectTransform = buttonObject.GetComponent<RectTransform>();
            buttonRectTransform.SetParent(parent, false);

            Image buttonImage = buttonObject.GetComponent<Image>();
            buttonImage.color = backgroundColor;

            LayoutElement layoutElement = buttonObject.GetComponent<LayoutElement>();
            layoutElement.preferredWidth = 112f;
            layoutElement.preferredHeight = 32f;

            Button button = buttonObject.GetComponent<Button>();
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => onClick?.Invoke());

            GameObject labelObject =
                new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform labelRectTransform = labelObject.GetComponent<RectTransform>();
            labelRectTransform.SetParent(buttonRectTransform, false);
            labelRectTransform.anchorMin = Vector2.zero;
            labelRectTransform.anchorMax = Vector2.one;
            labelRectTransform.offsetMin = Vector2.zero;
            labelRectTransform.offsetMax = Vector2.zero;

            Text labelText = labelObject.GetComponent<Text>();
            labelText.font = font;
            labelText.fontSize = 13;
            labelText.alignment = TextAnchor.MiddleCenter;
            labelText.color = Color.white;
            labelText.text = label;
            return button;
        }

        private void SelectFeatureAssetFile(
            ExtensionFilter[] filters,
            string currentStoredPath,
            Action<string> assignStoredPath,
            string dialogTitle)
        {
            if (assignStoredPath == null)
            {
                return;
            }

            string initialDirectory = GetInitialDirectoryForFeaturePicker(currentStoredPath);
            string[] selectedFiles = StandaloneFileBrowser.OpenFilePanel(dialogTitle, initialDirectory, filters, false);
            if (selectedFiles == null || selectedFiles.Length == 0 || string.IsNullOrWhiteSpace(selectedFiles[0]))
            {
                return;
            }

            assignStoredPath(NormalizeFeatureStoredAssetPath(ProjectLoader.CurrentProjectRootPath, selectedFiles[0]));
        }

        // 文件选择默认目录优先级：已配置文件目录 > 项目Assets目录 > 项目根目录 > 程序根目录。
        private string GetInitialDirectoryForFeaturePicker(string storedPath)
        {
            string projectRootPath = ProjectLoader.CurrentProjectRootPath;
            string resolvedPath = ResolveStoredAssetAbsolutePath(projectRootPath, storedPath);
            if (FileManager.Exists(resolvedPath))
            {
                return PathManager.NormalizePath(Path.GetDirectoryName(resolvedPath));
            }

            string projectAssetsDirectory = PathManager.GetProjectAssetsDirectoryByRoot(projectRootPath);
            if (DirectoryManager.Exists(projectAssetsDirectory))
            {
                return projectAssetsDirectory;
            }

            if (DirectoryManager.Exists(projectRootPath))
            {
                return projectRootPath;
            }

            return PathManager.ApplicationRootPath;
        }

        // 相对路径按项目根目录解析，绝对路径直接标准化后返回，保证跨项目迁移时可读性与一致性。
        private string ResolveStoredAssetAbsolutePath(string projectRootPath, string storedPath)
        {
            if (string.IsNullOrWhiteSpace(storedPath))
            {
                return string.Empty;
            }

            if (Path.IsPathRooted(storedPath))
            {
                return PathManager.NormalizePath(storedPath);
            }

            if (string.IsNullOrWhiteSpace(projectRootPath))
            {
                return PathManager.NormalizePath(storedPath);
            }

            return PathManager.Combine(projectRootPath, storedPath);
        }

        /// <summary>
        /// 功能项内联选择资源时统一做路径规范化。
        /// 用途：项目内资源优先写相对路径，项目外资源保留绝对路径，避免项目迁移后引用失效。
        /// </summary>
        private string NormalizeFeatureStoredAssetPath(string projectRootPath, string path)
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

        // 功能项内联配置修改后统一走同一保存入口，保证路径规范化与时间戳更新逻辑一致。
        private bool TryPersistSelectedSceneConfig(string successMessage, bool refreshFeatureList)
        {
            if (selectedSceneEntry == null || selectedSceneEntry.SceneConfig == null)
            {
                return false;
            }

            if (!sceneConfigPanel.TrySaveSceneConfig(
                    selectedSceneEntry.SceneFilePath,
                    selectedSceneEntry.SceneConfig,
                    out SceneConfig savedSceneConfig,
                    out string errorMessage))
            {
                ShowStatus(errorMessage, true);
                return false;
            }

            selectedSceneEntry.SceneConfig = savedSceneConfig;
            if (refreshFeatureList)
            {
                RefreshSceneFeatureList();
            }

            UpdateDetailState();
            ShowStatus(successMessage, logToConsole: false);
            return true;
        }
    }
}
#endif
